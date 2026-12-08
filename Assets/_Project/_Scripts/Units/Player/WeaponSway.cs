using UnityEngine;

// Weapon sway and movement inertia: the arms and gun lag behind when the view turns and when the body moves, and
// ease back into place with a little spring (the arms and gun animations do the walking bob).
// Turning right, they drag to the left, tilt into the turn and catch up when the view stops. Goes on the arms model
// (SK_FP_Arms_Pistol; the gun is its child), whose parent turns with the view. Not on the ViewmodelHolder: the camera
// is in there too. Works on top of the arms and gun animations (they move the bones, this the model's root).
// The gun also turns with the aim shake (AimNoise), so it points where the crosshair drifted
public class WeaponSway : MonoBehaviour
{
    [Header("Lag (rotation)")]
    [Tooltip("Degrees the weapon lags per degree-per-second the view turns")]
    [SerializeField] float swayAmount = 0.02f;
    [Tooltip("Most degrees it can lag behind")]
    [SerializeField] float maxSway = 6f;
    [Tooltip("Degrees it tilts (rolls) into a sideways turn, per degree-per-second")]
    [SerializeField] float tiltAmount = 0.015f;

    [Header("Lag (position)")]
    [Tooltip("Meters it slides opposite to the turn, per degree-per-second")]
    [SerializeField] float shiftAmount = 0.00015f;
    [Tooltip("Most meters it can slide")]
    [SerializeField] float maxShift = 0.03f;

    [Header("Movement inertia")]
    [Tooltip("Meters the weapon trails behind per m/s of movement (moving right, it sits to the left)")]
    [SerializeField] float moveShift = 0.006f;
    [Tooltip("Meters it trails back per m/s walking forward (and forward walking back)")]
    [SerializeField] float moveShiftForward = 0.004f;
    [Tooltip("Most meters it can trail")]
    [SerializeField] float maxMoveShift = 0.035f;
    [Tooltip("Degrees it tilts toward a sideways move, per m/s")]
    [SerializeField] float moveTilt = 0.8f;
    [Tooltip("Swings per second of the movement spring. Lower = slower, heavier: it takes longer to drift away and to come back")]
    [SerializeField] float moveFrequency = 2.2f;
    [Tooltip("0 = swings forever, 1 = no overshoot. Below 1 it passes the middle a little when stopping, then settles")]
    [Range(0.05f, 1f)]
    [SerializeField] float moveDamping = 0.7f;
    [Tooltip("Seconds the inertia takes to build up and to let go. The body stops dead, so without it the way back " +
             "starts with a jolt; higher = softer start of the return")]
    [SerializeField] float moveEaseTime = 0.25f;

    [Header("Spring (looking around)")]
    [Tooltip("Swings per second as it settles. Lower = lazier, heavier weapon")]
    [SerializeField] float frequency = 6f;
    [Tooltip("0 = swings forever, 1 = no swing, just eases back")]
    [Range(0.05f, 1f)]
    [SerializeField] float damping = 0.55f;
    [Tooltip("Seconds the look lag takes to build up and let go (softens the way back when the mouse stops)")]
    [SerializeField] float lookEaseTime = 0.08f;

    // Longest step the springs take at once (they become unstable on long frames)
    const float MaxSpringStep = 1f / 120f;

    Vector3 baseLocalPosition;
    Quaternion baseLocalRotation;
    Quaternion lastViewRotation;
    bool hasLastView;

    // Spring state: x = pitch lag, y = yaw lag, z = roll tilt (degrees); shift = sideways/vertical slide (meters)
    Vector3 angles, angleVelocity;
    Vector2 shift, shiftVelocity;
    // Eased goals: the springs chase these, not the raw ones, so a sudden stop doesn't yank them back
    Vector3 angleGoal, angleGoalVelocity;
    Vector2 shiftGoal, shiftGoalVelocity;
    Vector3 trailGoal, trailGoalVelocity;

    Transform body;
    Vector3 lastBodyPosition;
    bool hasBodyPosition;
    // Movement inertia spring: x = sideways, y = forward/back (meters), z = tilt (degrees)
    Vector3 trail, trailVelocity;

    [Header("Aim shake")]
    [Tooltip("How much of the aim shake (AimNoise) the gun follows (1 = points exactly where the shot goes)")]
    [SerializeField] float aimShakeFollow = 1f;
    AimNoise aimNoise;

    void Awake()
    {
        baseLocalPosition = transform.localPosition;
        baseLocalRotation = transform.localRotation;
        // The player's root: its real movement drives the inertia (the CharacterController's own velocity only
        // reports the last of the moves it makes each frame, the gravity one)
        CharacterController controller = GetComponentInParent<CharacterController>();
        body = controller != null ? controller.transform : null;
    }

    // The aim shake lives on the shooting object, added in its Awake: looked up once every Awake has run
    void Start()
    {
        Transform root = body != null ? body : transform.root;
        aimNoise = root.GetComponentInChildren<AimNoise>(true);
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        Transform view = transform.parent;
        if (dt <= 0f || view == null)
        {
            return;
        }

        // How fast the view turned this frame, in its own frame (degrees per second)
        Quaternion viewRotation = view.rotation;
        Vector3 turn = Vector3.zero;
        if (hasLastView)
        {
            Vector3 delta = (Quaternion.Inverse(lastViewRotation) * viewRotation).eulerAngles;
            turn = new Vector3(Mathf.DeltaAngle(0f, delta.x), Mathf.DeltaAngle(0f, delta.y), 0f) / dt;
        }
        lastViewRotation = viewRotation;
        hasLastView = true;

        // Where the weapon wants to be: dragged against the turn
        Vector3 rawAngle = new Vector3(
            Mathf.Clamp(-turn.x * swayAmount, -maxSway, maxSway),
            Mathf.Clamp(-turn.y * swayAmount, -maxSway, maxSway),
            Mathf.Clamp(-turn.y * tiltAmount, -maxSway, maxSway));
        Vector2 rawShift = new Vector2(
            Mathf.Clamp(-turn.y * shiftAmount, -maxShift, maxShift),
            Mathf.Clamp(turn.x * shiftAmount, -maxShift, maxShift));
        angleGoal = Vector3.SmoothDamp(angleGoal, rawAngle, ref angleGoalVelocity, lookEaseTime, Mathf.Infinity, dt);
        shiftGoal = Vector2.SmoothDamp(shiftGoal, rawShift, ref shiftGoalVelocity, lookEaseTime, Mathf.Infinity, dt);

        // Damped spring toward it (springy catch-up rather than a plain ease). Small fixed steps: one long
        // frame (a hitch, the frame after a menu) made the spring blow up to infinity and the arms vanish
        float omega = 2f * Mathf.PI * frequency;
        int steps = Mathf.CeilToInt(dt / MaxSpringStep);
        float h = dt / steps;
        for (int i = 0; i < steps; i++)
        {
            angleVelocity += (omega * omega * (angleGoal - angles) - 2f * damping * omega * angleVelocity) * h;
            angles += angleVelocity * h;
            shiftVelocity += (omega * omega * (shiftGoal - shift) - 2f * damping * omega * shiftVelocity) * h;
            shift += shiftVelocity * h;
        }

        UpdateTrail(dt, view);
        // Never hand a broken value to the transform: start over from rest instead
        if (!IsFinite(angles) || !IsFinite(trail) || !float.IsFinite(shift.x) || !float.IsFinite(shift.y))
        {
            ResetMotion();
        }
        // Aim shake, turned in the view's own axes (up is a negative pitch), whatever the model's own rotation
        Vector2 shake = aimNoise != null ? aimNoise.Offset * aimShakeFollow : Vector2.zero;
        transform.localRotation = Quaternion.Euler(-shake.y, shake.x, 0f) * baseLocalRotation * Quaternion.Euler(angles.x, angles.y, angles.z + trail.z);
        transform.localPosition = baseLocalPosition + new Vector3(shift.x + trail.x, shift.y, trail.y);
    }

    // Movement inertia: the weapon trails behind the way the body moves (right -> sits left, forward -> sits back),
    // tilting toward a sideways move, on its own slow spring: it eases away, and when the player stops it comes back
    // with a soft acceleration and a slight overshoot. Uses the real movement, so pushing into a wall doesn't count
    void UpdateTrail(float dt, Transform view)
    {
        Vector3 velocity = Vector3.zero;
        if (body != null)
        {
            if (hasBodyPosition)
            {
                velocity = (body.position - lastBodyPosition) / dt;
            }
            lastBodyPosition = body.position;
            hasBodyPosition = true;
        }
        velocity.y = 0f;
        // A teleport isn't walking
        if (velocity.sqrMagnitude > 400f)
        {
            velocity = Vector3.zero;
        }
        Vector3 local = view.InverseTransformDirection(velocity);

        Vector3 goal = new Vector3(
            Mathf.Clamp(-local.x * moveShift, -maxMoveShift, maxMoveShift),
            Mathf.Clamp(-local.z * moveShiftForward, -maxMoveShift, maxMoveShift),
            Mathf.Clamp(-local.x * moveTilt, -maxSway, maxSway));
        // The goal glides instead of jumping when the body stops dead, so the way back starts softly
        trailGoal = Vector3.SmoothDamp(trailGoal, goal, ref trailGoalVelocity, moveEaseTime, Mathf.Infinity, dt);

        float omega = 2f * Mathf.PI * moveFrequency;
        int steps = Mathf.CeilToInt(dt / MaxSpringStep);
        float h = dt / steps;
        for (int i = 0; i < steps; i++)
        {
            trailVelocity += (omega * omega * (trailGoal - trail) - 2f * moveDamping * omega * trailVelocity) * h;
            trail += trailVelocity * h;
        }
    }

    static bool IsFinite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

    // Back to the rest pose with every spring still
    void ResetMotion()
    {
        angles = angleVelocity = angleGoal = angleGoalVelocity = Vector3.zero;
        shift = shiftVelocity = shiftGoal = shiftGoalVelocity = Vector2.zero;
        trail = trailVelocity = trailGoal = trailGoalVelocity = Vector3.zero;
        hasLastView = false;
        hasBodyPosition = false;
    }

    void OnEnable()
    {
        ResetMotion();
    }
}
