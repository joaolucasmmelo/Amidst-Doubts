using UnityEngine;
using UnityEngine.Animations.Rigging;

// Moves the upper body with the procedural steps from EnemyLegs, on top of the base pose:
// the hips bob (lowest with both feet down, highest as a foot passes under the body), shift toward
// the planted foot, drop on the side of the lifted leg and turn with the leg going forward; the spine
// twists against the hips and leans with speed and acceleration; the arms swing against the legs and
// lag behind like pendulums. On top of that, from the GaitProfile: posture (bent back, hanging arms),
// a dip when standing on a limping leg, the lurch of a stumble and a tremor.
// Each bone gets an Override Transform in Pivot space, which adds the offset written here to the
// animated pose. Numbers come from EnemyLegs.Gait. Built by Tools > Amidst Doubts > Setup Hollow Body
[DefaultExecutionOrder(110)]
[RequireComponent(typeof(EnemyLegs))]
public class EnemyBody : MonoBehaviour
{
    [Header("Rig (filled by the setup menu)")]
    [SerializeField] OverrideTransform hips;
    [SerializeField] OverrideTransform spine;
    [SerializeField] OverrideTransform chest;
    [SerializeField] OverrideTransform leftUpperArm;
    [SerializeField] OverrideTransform rightUpperArm;
    [SerializeField] OverrideTransform leftLowerArm;
    [SerializeField] OverrideTransform rightLowerArm;

    // Dead arm: seconds to go limp, how far it trails behind the body's motion (per m/s) and its lag
    const float DeadArmBlendTime = 0.25f;
    const float DeadArmTrail = 0.3f;
    const float DeadArmSmoothTime = 0.3f;

    EnemyLegs legs;
    EnemyHealth health;
    Transform leftHand, rightHand;
    // 0 = working arm, 1 = hanging dead
    float leftDead, rightDead;
    Vector3 hang = Vector3.down;
    Vector3 hangVelocity;
    Vector3 lastVelocity;
    float sway, swayVelocity;
    float lean, leanVelocity;
    float dip, dipVelocity;
    float leftArm, leftArmVelocity;
    float rightArm, rightArmVelocity;
    // Which leg is forward: +1 left fully forward, -1 right fully forward. Held while both feet are down
    float legPhase;

    void Awake()
    {
        legs = GetComponent<EnemyLegs>();
        health = GetComponent<EnemyHealth>();
        Animator animator = GetComponentInChildren<Animator>();
        if (animator != null && animator.isHuman)
        {
            leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        }
    }

    // Hands the body back to the animation for good (fallen and crawling): body rig off
    public void Release()
    {
        Rig rig = hips != null ? hips.GetComponentInParent<Rig>() : null;
        if (rig != null)
        {
            rig.weight = 0f;
        }
        enabled = false;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        GaitProfile gait = legs.Gait;
        if (dt <= 0f || gait == null)
        {
            return;
        }

        Vector3 velocity = legs.Velocity;
        float speed = velocity.magnitude;
        float motion = gait.fullMotionSpeed > 0f ? Mathf.Clamp01(speed / gait.fullMotionSpeed) : 1f;

        bool leftSwing = legs.IsSwinging(true, out float leftT);
        bool rightSwing = legs.IsSwinging(false, out float rightT);
        // The swinging leg goes from behind to ahead
        if (leftSwing)
        {
            legPhase = -Mathf.Cos(leftT * Mathf.PI);
        }
        else if (rightSwing)
        {
            legPhase = Mathf.Cos(rightT * Mathf.PI);
        }

        // Single support peaks mid-swing; both feet down is the low point
        float swingSide = leftSwing ? -1f : rightSwing ? 1f : 0f;
        float lift = leftSwing ? Mathf.Sin(leftT * Mathf.PI) : rightSwing ? Mathf.Sin(rightT * Mathf.PI) : 0f;

        Vector3 up = Vector3.up;
        Vector3 right = transform.right;
        Vector3 forward = transform.forward;

        // ==== HIPS ====
        // Standing on the bad leg (the other one in the air): the body sinks onto it
        bool onBadLeg = swingSide != 0f && GaitProfile.IsSide(gait.limpSide, -swingSide);
        float dipGoal = onBadLeg ? gait.limpDip * gait.limpAmount * lift * motion : 0f;
        dip = Mathf.SmoothDamp(dip, dipGoal, ref dipVelocity, 0.08f);

        float bob = -gait.bobHeight * (1f - lift) * motion - dip;
        // Weight goes over the planted foot (the side opposite the swinging one)
        sway = Mathf.SmoothDamp(sway, -swingSide * gait.swayWidth * motion, ref swayVelocity, gait.swaySmoothTime);
        float twist = legPhase * gait.hipTwist * motion;
        float hipDrop = gait.hipDrop * (1f + (onBadLeg ? gait.limpAmount : 0f));
        float roll = -swingSide * hipDrop * lift * motion;

        Quaternion hipRotation = Quaternion.AngleAxis(twist, up) * Quaternion.AngleAxis(roll, forward);
        Apply(hips, hipRotation, right * sway + up * bob);

        // ==== SPINE ====
        Vector3 flatVelocity = new Vector3(velocity.x, 0f, velocity.z);
        float forwardAcceleration = Vector3.Dot(flatVelocity - lastVelocity, forward) / dt;
        lastVelocity = flatVelocity;
        float accelerationLean = Mathf.Clamp(forwardAcceleration * gait.leanPerAcceleration, -gait.maxAccelerationLean, gait.maxAccelerationLean);
        float leanGoal = Vector3.Dot(flatVelocity, forward) * gait.leanPerSpeed + accelerationLean;
        lean = Mathf.SmoothDamp(lean, leanGoal, ref leanVelocity, gait.leanSmoothTime);

        float stumble = legs.Stumble;
        // Fast in, slow out: the body pitches forward right away and recovers
        float stumbleLean = gait.stumbleLean * Mathf.Sin(stumble * Mathf.PI * 0.5f);
        float pitch = gait.hunch + lean + stumbleLean;

        Vector2 shake = Tremor(gait, 0f);
        // Split between the two spine bones so it bends instead of kinking
        Quaternion spineRotation = Quaternion.AngleAxis(-twist * gait.counterTwist * 0.5f + shake.x, up)
            * Quaternion.AngleAxis(pitch * 0.5f + shake.y, right)
            * Quaternion.AngleAxis(-roll * 0.5f, forward);
        Apply(spine, spineRotation, Vector3.zero);
        Apply(chest, spineRotation, Vector3.zero);

        // ==== ARMS ====
        // Each arm swings against the leg on its side (left leg forward = left arm back); a stumble
        // throws both arms forward to catch the fall
        float armsForward = gait.armHang + stumble * gait.stumbleLean;
        float leftGoal = -legPhase * gait.armSwing * gait.leftArmSwing * motion + armsForward;
        float rightGoal = legPhase * gait.armSwing * gait.rightArmSwing * motion + armsForward;
        leftArm = Mathf.SmoothDamp(leftArm, leftGoal, ref leftArmVelocity, gait.armSmoothTime);
        rightArm = Mathf.SmoothDamp(rightArm, rightGoal, ref rightArmVelocity, gait.armSmoothTime);

        // A crippled arm goes limp and hangs straight down, trailing a bit behind the body's motion
        bool leftCrippled = health != null && health.IsCrippled(BodyPart.LeftArm);
        bool rightCrippled = health != null && health.IsCrippled(BodyPart.RightArm);
        leftDead = Mathf.MoveTowards(leftDead, leftCrippled ? 1f : 0f, dt / DeadArmBlendTime);
        rightDead = Mathf.MoveTowards(rightDead, rightCrippled ? 1f : 0f, dt / DeadArmBlendTime);
        Vector3 hangGoal = (Vector3.down - flatVelocity * DeadArmTrail).normalized;
        hang = Vector3.SmoothDamp(hang, hangGoal, ref hangVelocity, DeadArmSmoothTime);

        Vector2 leftShake = Tremor(gait, 10f);
        Vector2 rightShake = Tremor(gait, 20f);
        ApplyArm(leftUpperArm, leftLowerArm, leftHand, leftArm + leftShake.x, -gait.armSpread + leftShake.y, leftDead, gait, right, forward);
        ApplyArm(rightUpperArm, rightLowerArm, rightHand, rightArm + rightShake.x, gait.armSpread + rightShake.y, rightDead, gait, right, forward);
    }

    // Two angles of shaking (degrees), each part with its own noise channel
    Vector2 Tremor(GaitProfile gait, float channel)
    {
        if (gait.tremor <= 0f)
        {
            return Vector2.zero;
        }
        float time = Time.time * gait.tremorSpeed;
        float offset = legs.NoiseOffset + channel;
        float x = Mathf.PerlinNoise(time, offset) * 2f - 1f;
        float y = Mathf.PerlinNoise(offset, time) * 2f - 1f;
        return new Vector2(x, y) * gait.tremor;
    }

    // swing > 0 = arm forward; spread > 0 = arm toward the body's right. Rotating a hanging arm around
    // the body's right axis by a negative angle brings the hand forward; around the forward axis by a
    // positive angle moves it to the right
    // dead: 0 = swings normally, 1 = both bones aimed along the hang direction
    void ApplyArm(OverrideTransform upper, OverrideTransform lower, Transform hand, float swing, float spread, float dead, GaitProfile gait, Vector3 right, Vector3 forward)
    {
        Quaternion upperRotation = Quaternion.AngleAxis(spread, forward) * Quaternion.AngleAxis(-swing, right);
        Quaternion lowerRotation = Quaternion.AngleAxis(-Mathf.Max(0f, swing) * gait.elbowBend, right);
        if (dead > 0f)
        {
            Transform elbow = lower != null ? lower.data.constrainedObject : null;
            upperRotation = Quaternion.Slerp(upperRotation, HangRotation(upper, elbow), dead);
            lowerRotation = Quaternion.Slerp(lowerRotation, HangRotation(lower, hand), dead);
        }
        Apply(upper, upperRotation, Vector3.zero);
        Apply(lower, lowerRotation, Vector3.zero);
    }

    // World rotation that points the bone (toward its child bone) along the hang direction
    Quaternion HangRotation(OverrideTransform constraint, Transform child)
    {
        if (constraint == null || child == null || constraint.data.constrainedObject == null)
        {
            return Quaternion.identity;
        }
        Vector3 direction = AnimatedRotation(constraint) * child.localPosition;
        return direction.sqrMagnitude > 0f ? Quaternion.FromToRotation(direction, hang) : Quaternion.identity;
    }

    // The bone's local rotation before this offset: the transform holds last frame's final pose,
    // which is the animated pose with the offset on top
    static Quaternion AnimatedLocalRotation(OverrideTransform constraint)
    {
        Transform bone = constraint.data.constrainedObject;
        return bone.localRotation * Quaternion.Inverse(Quaternion.Euler(constraint.data.rotation));
    }

    static Quaternion AnimatedRotation(OverrideTransform constraint)
    {
        Transform bone = constraint.data.constrainedObject;
        Quaternion local = AnimatedLocalRotation(constraint);
        return bone.parent != null ? bone.parent.rotation * local : local;
    }

    // Pivot space adds the offset in the bone's own animated frame: turn a world rotation and a world
    // displacement into that frame (from last frame's pose, close enough)
    static void Apply(OverrideTransform constraint, Quaternion worldRotation, Vector3 worldOffset)
    {
        if (constraint == null)
        {
            return;
        }
        Transform bone = constraint.data.constrainedObject;
        if (bone == null)
        {
            return;
        }

        Quaternion animated = AnimatedRotation(constraint);
        Quaternion local = Quaternion.Inverse(animated) * worldRotation * animated;
        Vector3 position = Vector3.zero;
        if (worldOffset != Vector3.zero && bone.parent != null)
        {
            position = Quaternion.Inverse(AnimatedLocalRotation(constraint)) * bone.parent.InverseTransformVector(worldOffset);
        }

        ref OverrideTransformData data = ref constraint.data;
        data.rotation = local.eulerAngles;
        data.position = position;
    }
}
