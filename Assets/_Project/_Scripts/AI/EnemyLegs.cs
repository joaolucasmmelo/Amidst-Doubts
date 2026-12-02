using UnityEngine;
using UnityEngine.Animations.Rigging;

// Procedural legs: the enemy walks by placing its feet, not by playing a walk clip.
// Each foot stays planted on the ground (world space, so it never slides) until the body has moved or
// turned too far from it; then it steps in an arc to a spot ahead of the body, predicted from its
// velocity. Only one foot is in the air at a time, so faster walking means quicker steps, and turning
// in place makes small shuffling steps. After stopping, the feet settle back under the body.
// Feet roll heel to toe: the heel lifts on push off, the toes come up for the heel strike.
// How it walks comes from a GaitProfile: step sizes and timing plus traits (a dragged foot, a limp,
// uneven steps, stumbles), varied per step by this enemy's own System.Random.
// Ground found by raycast (ramps, stairs); when a foot needs to reach lower than the body the whole
// model drops. The leg rig (Two Bone IK per leg) moves the legs to the targets written here.
// Built by Tools > Amidst Doubts > Setup Hollow Legs
[DefaultExecutionOrder(100)]
public class EnemyLegs : MonoBehaviour
{
    const int MaxHits = 8;
    // A jump bigger than this in one frame is a teleport (Warp, door push): the feet snap
    const float TeleportDistance = 1f;
    // Below this speed (m/s) the body counts as stopped
    const float StoppedSpeed = 0.05f;
    // At this speed (m/s) and up the feet roll heel to toe fully
    const float FullRollSpeed = 0.5f;
    // Below this speed (m/s) there are no stumbles
    const float StumbleMinSpeed = 0.2f;
    // Seconds a stumble takes to fade
    const float StumbleTime = 0.6f;
    // Degrees the toes of a fully dragged foot point down while it scrapes forward
    const float DragToeAngle = 20f;

    [Header("Rig (filled by the setup menu)")]
    [Tooltip("Rig holding both leg IKs")]
    [SerializeField] Rig legRig;
    [Tooltip("The model (Animator object). Moved down when a foot needs to reach lower")]
    [SerializeField] Transform model;
    [SerializeField] Transform leftTarget;
    [SerializeField] Transform rightTarget;
    [Tooltip("Ankle position in the model's space in the bind pose (y = ankle height above the sole)")]
    [SerializeField] Vector3 leftRest;
    [SerializeField] Vector3 rightRest;

    [Header("Gait")]
    [Tooltip("How this enemy walks. Empty = plain human walk (GaitProfile defaults)")]
    [SerializeField] GaitProfile profile;
    [Tooltip("Seed of this individual (its own variation of the profile and of its steps). "
        + "0 = taken from where it spawns, so the same scene always has the same enemies")]
    [SerializeField] int seed = 0;
    [Tooltip("Ignore the seed and draw a new individual every run (to look at many variations)")]
    [SerializeField] bool newIndividualEachRun = false;
    [Tooltip("Tuning: walks with the profile asset itself (no individual variation), so editing it in Play " +
             "changes the walk on the spot, and the edits stay after Play. Turn off when done")]
    [SerializeField] bool liveTuning = false;
    [Tooltip("Ankle to ball of the foot, in meters. The heel lifts around that point on push off")]
    [SerializeField] float footLength = 0.12f;
    [Tooltip("A planted foot farther than this (m) from the body snaps back (the body was moved some other way)")]
    [SerializeField] float maxReach = 1f;
    [Header("Ground")]
    [SerializeField] LayerMask groundMask = ~0;
    [Tooltip("How far above the body's floor the ground is searched (step up)")]
    [SerializeField] float stepUp = 0.5f;
    [Tooltip("How far below the body's floor the ground is searched (step down)")]
    [SerializeField] float stepDown = 0.5f;
    [Tooltip("Max meters the model drops so a foot can reach lower ground")]
    [SerializeField] float maxHipDrop = 0.4f;
    [Tooltip("How fast the model drops and rises")]
    [SerializeField] float hipSmoothing = 8f;
    [Tooltip("How fast the measured velocity follows the real one")]
    [SerializeField] float velocitySmoothing = 10f;

    [SerializeField] bool showDebug;

    class Foot
    {
        public Transform target;
        public Vector3 rest;
        public float side;
        // Thigh bone (the IK's root) and thigh + shin length, for the extension limit
        public Transform hip;
        public float length;

        // Planted: where the ankle is. Swinging: where it is now in the arc
        public Vector3 ankle;
        public Vector3 normal = Vector3.up;
        public Quaternion yaw = Quaternion.identity;
        // Ground point under the foot (for the hip drop), without the arc
        public Vector3 ground;

        public bool swinging;
        public float swingTime;
        public float swingDuration;
        public Vector3 fromAnkle;
        public Vector3 fromGround;
        public Vector3 fromNormal;
        public Quaternion fromYaw;
        // Seconds since the heel struck (foot going flat)
        public float landedTime = float.MaxValue;
        // Toes down (+) or up (-), degrees
        public float pitch;
        // How much this step rolls the foot (small shuffles barely do)
        public float rollScale;

        // This step's own variation
        public float heightScale = 1f;
        public float leadScale = 1f;
        // Landing spot moved in the body's frame (x outward, z forward) and turned, degrees
        public Vector3 placement;
        public float yawOffset;
        // Distance the body has to move before this foot's next step (varies per step)
        public float strideScale = 1f;
    }

    readonly RaycastHit[] hits = new RaycastHit[MaxHits];
    GaitProfile gait;
    System.Random random;
    Foot left, right;
    Vector3 modelBaseLocal;
    Transform leftHint, rightHint;
    Vector3 leftHintBase, rightHintBase;
    Vector3 lastPosition;
    // A step that starts from the back limit is this much shorter (quicker), to catch up with the body
    const float CatchUpStepScale = 0.6f;
    // Treadmill (EnemyTreadmill): walks in place at this speed, the ground sliding back under the feet. 0 = off
    float treadmill;
    Vector3 velocity;
    float lastYaw;
    float turnRate;
    float stoppedTime;
    float hipDrop;
    float stumble;

    // This individual's own copy of the profile. Built on first use, so other components can read it
    // in their Awake (EnemyBrain takes the speed from it)
    public GaitProfile Gait
    {
        get
        {
            if (gait == null)
            {
                CreateIndividual();
            }
            return gait;
        }
    }
    public Vector3 Velocity => velocity;
    // 1 right as a stumble starts, fading to 0
    public float Stumble => stumble;
    // Per-enemy offset for noise (tremor), so two enemies don't shake in sync
    public float NoiseOffset { get; private set; }

    // Is this foot in the air, and how far through the step (0 lift off, 1 landing)
    public bool IsSwinging(bool leftFoot, out float progress)
    {
        Foot foot = leftFoot ? left : right;
        if (foot == null || !foot.swinging)
        {
            progress = 0f;
            return false;
        }
        progress = Mathf.Clamp01(foot.swingTime / foot.swingDuration);
        return true;
    }

    void Awake()
    {
        if (gait == null)
        {
            CreateIndividual();
        }

        if (model != null)
        {
            modelBaseLocal = model.localPosition;
        }
        left = new Foot { target = leftTarget, rest = leftRest, side = -1f };
        right = new Foot { target = rightTarget, rest = rightRest, side = 1f };
        lastPosition = transform.position;
        lastYaw = transform.eulerAngles.y;
        FindKneeHints();
    }

    // The knee hints of the leg IKs (which way each knee points), found by their foot target
    void FindKneeHints()
    {
        if (legRig == null)
        {
            return;
        }
        foreach (TwoBoneIKConstraint ik in legRig.GetComponentsInChildren<TwoBoneIKConstraint>(true))
        {
            // Leg length from the bind pose, for the extension limit
            Foot foot = ik.data.target == leftTarget ? left : ik.data.target == rightTarget ? right : null;
            if (foot != null && ik.data.root != null && ik.data.mid != null && ik.data.tip != null)
            {
                foot.hip = ik.data.root;
                foot.length = Vector3.Distance(ik.data.root.position, ik.data.mid.position)
                    + Vector3.Distance(ik.data.mid.position, ik.data.tip.position);
            }

            Transform hint = ik.data.hint;
            if (hint == null)
            {
                continue;
            }
            if (ik.data.target == leftTarget)
            {
                leftHint = hint;
                leftHintBase = hint.localPosition;
            }
            else if (ik.data.target == rightTarget)
            {
                rightHint = hint;
                rightHintBase = hint.localPosition;
            }
        }
    }

    // Pushes each knee this many meters to the body's right (negative = left) from where it normally
    // points; the IK swings the knee sideways while hip and foot stay put
    public void SetKneeShake(float leftMeters, float rightMeters)
    {
        ShiftHint(leftHint, leftHintBase, leftMeters);
        ShiftHint(rightHint, rightHintBase, rightMeters);
    }

    void ShiftHint(Transform hint, Vector3 baseLocal, float meters)
    {
        if (hint == null)
        {
            return;
        }
        Vector3 offset = transform.right * meters;
        hint.localPosition = baseLocal + (hint.parent != null ? hint.parent.InverseTransformVector(offset) : offset);
    }

    void Start()
    {
        if (IsReady())
        {
            SnapFeet();
        }
    }

    void OnDestroy()
    {
        // The individual copy is not an asset: it would leak
        if (gait != null && gait != profile)
        {
            Destroy(gait);
        }
    }

    // ==== INDIVIDUAL ====

    // Draws this enemy's own gait from its seed. The steps get their own random, seeded from the same
    // number, so the individual stays the same whatever happens while it walks
    void CreateIndividual()
    {
        int individualSeed = newIndividualEachRun ? System.Environment.TickCount ^ GetInstanceID()
            : seed != 0 ? seed : PositionSeed(transform.position);

        System.Random individual = new System.Random(individualSeed);
        if (liveTuning && profile != null)
        {
            // The asset itself: every field read each frame follows the Inspector
            gait = profile;
            Debug.Log($"{name}: live tuning on {profile.name} (no individual variation; edits to the asset apply now and stay)", this);
        }
        else
        {
            GaitProfile source = profile != null ? profile : ScriptableObject.CreateInstance<GaitProfile>();
            gait = source.CreateIndividual(individual);
            if (source != profile)
            {
                Destroy(source);
            }
        }
        NoiseOffset = (float)individual.NextDouble() * 100f;
        random = new System.Random(unchecked(individualSeed * 31 + 7));

        if (showDebug)
        {
            Debug.Log($"{name} gait (seed {individualSeed}): {gait.Describe()}", this);
        }
    }

    // Same spot (to the centimeter) = same seed
    static int PositionSeed(Vector3 position)
    {
        unchecked
        {
            int hash = 17;
            hash = hash * 31 + Mathf.RoundToInt(position.x * 100f);
            hash = hash * 31 + Mathf.RoundToInt(position.y * 100f);
            hash = hash * 31 + Mathf.RoundToInt(position.z * 100f);
            return hash;
        }
    }

    // Hands the legs back to the animation for good (fallen and crawling): rig off, model back in place
    public void Release()
    {
        if (legRig != null)
        {
            legRig.weight = 0f;
        }
        if (model != null)
        {
            model.localPosition = modelBaseLocal;
        }
        enabled = false;
    }

    void Update()
    {
        if (!IsReady() || Time.deltaTime <= 0f)
        {
            return;
        }

        if (!UpdateVelocity())
        {
            SnapFeet();
        }
        stumble = Mathf.MoveTowards(stumble, 0f, Time.deltaTime / StumbleTime);
        MoveBelt();

        UpdateSwing(left);
        UpdateSwing(right);
        TryStep();
        DragTrailingFoot(left);
        DragTrailingFoot(right);
        UpdateRoll(left);
        UpdateRoll(right);

        if (OutOfReach(left) || OutOfReach(right))
        {
            SnapFeet();
        }

        UpdateHips();

        // Targets are written every frame; the rig reads them when the Animator evaluates (after Update)
        SetTarget(left);
        SetTarget(right);
    }

    // Feet are built in Awake: after a script reload in Play mode they're gone until the next Play
    bool IsReady()
    {
        return legRig != null && model != null && leftTarget != null && rightTarget != null && left != null && right != null;
    }

    // -1..1
    float Spread()
    {
        return (float)random.NextDouble() * 2f - 1f;
    }

    // -1..1 from this individual's own random (other components draw from it too, so a seed replays
    // the same enemy)
    public float RandomSpread()
    {
        if (gait == null)
        {
            CreateIndividual();
        }
        return Spread();
    }

    // ==== BODY ====

    // Walk in place at this speed (m/s) as if on a treadmill, to look at the walk without the body going anywhere.
    // 0 turns it off. Used by EnemyTreadmill
    public void SetTreadmill(float speed)
    {
        treadmill = Mathf.Max(0f, speed);
    }

    // On the treadmill the ground runs back under the feet: planted feet (and where a swinging foot left from)
    // slide back with it, so they fall behind the body and it steps like it was walking forward
    void MoveBelt()
    {
        if (treadmill <= 0f)
        {
            return;
        }
        Vector3 belt = -velocity * Time.deltaTime;
        foreach (Foot foot in new[] { left, right })
        {
            if (foot.swinging)
            {
                foot.fromAnkle += belt;
                foot.fromGround += belt;
            }
            else
            {
                foot.ankle += belt;
                foot.ground += belt;
            }
        }
    }

    // false when the body teleported this frame
    bool UpdateVelocity()
    {
        if (treadmill > 0f)
        {
            float blend = 1f - Mathf.Exp(-velocitySmoothing * Time.deltaTime);
            velocity = Vector3.Lerp(velocity, BodyYaw() * Vector3.forward * treadmill, blend);
            turnRate = 0f;
            stoppedTime = 0f;
            lastPosition = transform.position;
            lastYaw = transform.eulerAngles.y;
            return true;
        }

        Vector3 delta = transform.position - lastPosition;
        delta.y = 0f;
        lastPosition = transform.position;

        float yaw = transform.eulerAngles.y;
        float yawDelta = Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw));
        lastYaw = yaw;
        float follow = 1f - Mathf.Exp(-velocitySmoothing * Time.deltaTime);
        turnRate = Mathf.Lerp(turnRate, yawDelta / Time.deltaTime, follow);

        if (delta.magnitude > TeleportDistance)
        {
            velocity = Vector3.zero;
            return false;
        }

        velocity = Vector3.Lerp(velocity, delta / Time.deltaTime, follow);
        stoppedTime = velocity.magnitude < StoppedSpeed ? stoppedTime + Time.deltaTime : 0f;
        return true;
    }

    // The lower foot decides how much the body drops (a raised foot just bends the knee)
    void UpdateHips()
    {
        float floorY = FloorPoint().y;
        float lowest = Mathf.Min(left.ground.y, right.ground.y) - floorY;
        float neededDrop = Mathf.Clamp(-lowest, 0f, maxHipDrop);
        hipDrop = Mathf.Lerp(hipDrop, neededDrop, 1f - Mathf.Exp(-hipSmoothing * Time.deltaTime));
        // Crouch: the hips sit lower and the leg IK bends the knees to keep the feet on the ground
        model.localPosition = modelBaseLocal + Vector3.down * (hipDrop + gait.crouch);
    }

    // The body's floor: where the model's feet are when nothing drops it
    Vector3 FloorPoint()
    {
        return model.parent != null ? model.parent.TransformPoint(modelBaseLocal) : modelBaseLocal;
    }

    Quaternion BodyYaw()
    {
        Vector3 forward = transform.forward;
        forward.y = 0f;
        return forward.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(forward) : Quaternion.identity;
    }

    // ==== STEPPING ====

    void TryStep()
    {
        // One foot in the air at a time
        if (left.swinging || right.swinging)
        {
            return;
        }

        float leftNeed = StepNeed(left, right);
        float rightNeed = StepNeed(right, left);
        if (leftNeed <= 0f && rightNeed <= 0f)
        {
            return;
        }

        StartStep(leftNeed >= rightNeed ? left : right);
    }

    // > 0 when the foot should step; bigger = more urgent
    float StepNeed(Foot foot, Foot other)
    {
        // Compared with where it would land now: right after landing this is ~0 and it grows as the body moves on
        Home(foot, gait.stepLead, Vector3.zero, out Vector3 home, out _, out _);
        Vector3 offset = home - foot.ankle;
        offset.y = 0f;
        float distance = offset.magnitude;
        float turn = Quaternion.Angle(foot.yaw, BodyYaw());

        float stride = gait.stepDistance * foot.strideScale;
        // Standing on the bad leg: the good foot hurries to take the weight back
        if (GaitProfile.IsSide(gait.limpSide, other.side))
        {
            stride *= 1f - 0.4f * gait.limpAmount;
        }
        stride = Mathf.Max(0.01f, stride);

        float need = Mathf.Max(distance / stride, turn / Mathf.Max(1f, gait.stepAngle));
        if (PastLimit(foot))
        {
            need = Mathf.Max(need, 2f);
        }
        if (need >= 1f)
        {
            return need;
        }
        // Stopped: square up the feet once
        if (stoppedTime >= gait.settleDelay && distance > gait.settleDistance)
        {
            return distance / stride;
        }
        return 0f;
    }

    void StartStep(Foot foot)
    {
        float speed = velocity.magnitude;
        float irregular = gait.irregularity;
        bool walking = speed > StoppedSpeed;

        // Walking fast: the step has to end about when the other foot needs to go
        float duration = walking ? Mathf.Min(gait.stepDuration, gait.stepDistance / speed * 0.8f) : gait.stepDuration;
        duration *= 1f + 0.25f * irregular * Spread();
        foot.heightScale = 1f + 0.4f * irregular * Spread();
        foot.leadScale = 1f;

        // Left behind at the back limit (the body got ahead, e.g. a lunge): a quick step to catch up
        if (AlongBody(foot, foot.ankle) < -gait.maxFootBack * 0.85f)
        {
            duration *= CatchUpStepScale;
        }

        float drag = DragOf(foot);
        duration *= 1f + 0.4f * drag;
        foot.heightScale *= 1f - 0.9f * drag;

        if (gait.limpSide != GaitSide.None)
        {
            // Bad leg swings slow and careful, good leg quick to get under the body
            duration *= GaitProfile.IsSide(gait.limpSide, foot.side) ? 1f + 0.3f * gait.limpAmount : 1f - 0.35f * gait.limpAmount;
        }

        float stumbleChance = gait.stumbleChance * (turnRate > gait.stumbleTurnRate ? 3f : 1f);
        if (speed > StumbleMinSpeed && random.NextDouble() < stumbleChance)
        {
            // Lurch: a quick, long step to catch the fall
            stumble = 1f;
            duration *= 0.6f;
            foot.leadScale = 1.6f;
            foot.heightScale *= 1.3f;
        }

        foot.placement = walking ? new Vector3(0.03f * irregular * Spread(), 0f, 0.04f * irregular * Spread()) : Vector3.zero;
        foot.yawOffset = walking ? 8f * irregular * Spread() : 0f;

        foot.swinging = true;
        foot.swingTime = 0f;
        foot.swingDuration = Mathf.Max(0.05f, duration);
        foot.fromAnkle = foot.ankle;
        foot.fromGround = foot.ground;
        foot.fromNormal = foot.normal;
        foot.fromYaw = foot.yaw;
        foot.rollScale = Mathf.Clamp01(speed / FullRollSpeed);
    }

    void UpdateSwing(Foot foot)
    {
        if (!foot.swinging)
        {
            return;
        }

        foot.swingTime += Time.deltaTime;
        float t = Mathf.Clamp01(foot.swingTime / foot.swingDuration);

        // Landing spot follows the body while the foot is in the air (it keeps walking or turning)
        float lead = (foot.swingDuration - foot.swingTime + gait.stepLead) * foot.leadScale;
        Home(foot, lead, foot.placement, out Vector3 toAnkle, out Vector3 toNormal, out Vector3 toGround);
        Quaternion toYaw = BodyYaw() * Quaternion.AngleAxis(foot.yawOffset, Vector3.up);

        float eased = Smooth(t);
        float lift = Mathf.Sin(t * Mathf.PI) * gait.stepHeight * foot.heightScale;
        foot.ground = Vector3.Lerp(foot.fromGround, toGround, eased);
        foot.ankle = Vector3.Lerp(foot.fromAnkle, toAnkle, eased) + Vector3.up * lift;
        foot.normal = Vector3.Slerp(foot.fromNormal, toNormal, eased);
        foot.yaw = Quaternion.Slerp(foot.fromYaw, toYaw, eased);

        if (t >= 1f)
        {
            foot.swinging = false;
            foot.ankle = toAnkle;
            foot.ground = toGround;
            foot.normal = toNormal;
            foot.yaw = toYaw;
            foot.landedTime = 0f;
            foot.strideScale = 1f + 0.25f * gait.irregularity * Spread();
            // Louder walking than shuffling in place
            SoundBank.PlayNext(Sounds.HollowStep, foot.ground, Mathf.Lerp(0.15f, 0.45f, velocity.magnitude / 1.2f));
        }
    }

    // Heel to toe: the heel lifts as the foot pushes off, the toes come up for the heel strike,
    // then the foot goes flat. A dragged foot barely rolls and scrapes with the toes down
    void UpdateRoll(Foot foot)
    {
        float drag = DragOf(foot);
        float rollAmount = foot.rollScale * (1f - drag);

        if (foot.swinging)
        {
            float t = Mathf.Clamp01(foot.swingTime / foot.swingDuration);
            float pitch = t < 0.5f
                ? gait.toeOffAngle * Mathf.Sin(t / 0.5f * Mathf.PI)
                : -gait.heelStrikeAngle * Smooth((t - 0.5f) / 0.5f);
            float scrape = DragToeAngle * drag * foot.rollScale * Mathf.Sin(t * Mathf.PI);
            foot.pitch = pitch * rollAmount + scrape;
            return;
        }

        foot.landedTime += Time.deltaTime;
        float flat = gait.landTime > 0f ? Mathf.Clamp01(foot.landedTime / gait.landTime) : 1f;
        foot.pitch = -gait.heelStrikeAngle * rollAmount * (1f - Smooth(flat));
    }

    float DragOf(Foot foot)
    {
        return GaitProfile.IsSide(gait.dragSide, foot.side) ? gait.dragAmount : 0f;
    }

    static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    bool OutOfReach(Foot foot)
    {
        Vector3 offset = foot.ankle - transform.position;
        offset.y = 0f;
        return offset.magnitude > maxReach;
    }

    // Both feet straight to where they should be (spawn, teleport, pushed away)
    void SnapFeet()
    {
        foreach (Foot foot in new[] { left, right })
        {
            Home(foot, 0f, Vector3.zero, out foot.ankle, out foot.normal, out foot.ground);
            foot.yaw = BodyYaw();
            foot.swinging = false;
            foot.pitch = 0f;
            foot.landedTime = float.MaxValue;
        }
    }

    // ==== GROUND ====

    // Where the ankle should be: the rest spot in the body's frame (plus this step's placement),
    // moved ahead by velocity * lead and dropped onto the ground
    void Home(Foot foot, float lead, Vector3 placement, out Vector3 ankle, out Vector3 normal, out Vector3 ground)
    {
        Vector3 floor = FloorPoint();
        Vector3 flat = new Vector3(foot.rest.x + (gait.stanceWidth + placement.x) * foot.side, 0f, foot.rest.z + gait.stanceForward + placement.z);
        Vector3 spot = floor + BodyYaw() * flat + velocity * lead;

        if (CastGround(spot + Vector3.up * stepUp, stepUp + stepDown, out RaycastHit hit))
        {
            normal = hit.normal;
            ground = hit.point;
        }
        else
        {
            normal = Vector3.up;
            ground = spot;
        }
        ankle = ground + normal * foot.rest.y;
    }

    // Nearest ground below the point, skipping this enemy and other enemies' bodies
    bool CastGround(Vector3 origin, float distance, out RaycastHit ground)
    {
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, distance, groundMask, QueryTriggerInteraction.Ignore);
        ground = default;
        float nearest = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            Collider hitCollider = hits[i].collider;
            if (hitCollider.transform.IsChildOf(transform) || hitCollider.GetComponentInParent<EnemyBrain>() != null)
            {
                continue;
            }
            if (hits[i].distance < nearest)
            {
                nearest = hits[i].distance;
                ground = hits[i];
            }
        }

        if (showDebug)
        {
            Debug.DrawRay(origin, Vector3.down * distance, nearest < float.MaxValue ? Color.green : Color.red);
        }
        return nearest < float.MaxValue;
    }

    // Foot faces its own planted direction, tilted to the ground and rolled heel to toe
    // (the rig keeps the foot's own bind offset). Toes down lifts the ankle around the ball of the foot
    void SetTarget(Foot foot)
    {
        Quaternion rotation = Quaternion.FromToRotation(Vector3.up, foot.normal) * foot.yaw * Quaternion.AngleAxis(foot.pitch, Vector3.right);
        float heelLift = foot.pitch > 0f ? footLength * Mathf.Sin(foot.pitch * Mathf.Deg2Rad) : 0f;
        foot.target.SetPositionAndRotation(LimitTarget(foot, foot.ankle + foot.normal * heelLift), rotation);
    }

    // ==== LEG LIMITS ====

    // Where the foot rests under the hip (its home without the walking lead or the step's own variation)
    Vector3 RestSpot(Foot foot)
    {
        Vector3 flat = new Vector3(foot.rest.x + gait.stanceWidth * foot.side, 0f, foot.rest.z + gait.stanceForward);
        return FloorPoint() + BodyYaw() * flat;
    }

    // How far the ankle is in front of (+) or behind (-) its rest spot, along the body
    float AlongBody(Foot foot, Vector3 point)
    {
        return Vector3.Dot(point - RestSpot(foot), BodyYaw() * Vector3.forward);
    }

    // Keeps the IK target within the forward/back limits and short of a fully straight leg
    // (the foot itself keeps its spot: only where the IK reaches for is held in)
    Vector3 LimitTarget(Foot foot, Vector3 point)
    {
        float along = AlongBody(foot, point);
        float limited = Mathf.Clamp(along, -gait.maxFootBack, gait.maxFootForward);
        point += BodyYaw() * Vector3.forward * (limited - along);

        if (foot.hip != null && foot.length > 0f)
        {
            Vector3 fromHip = point - foot.hip.position;
            float reach = foot.length * gait.maxExtension;
            if (fromHip.magnitude > reach)
            {
                point = foot.hip.position + fromHip.normalized * reach;
            }
        }
        return point;
    }

    // A planted foot never trails farther than maxFootBack: it slides along behind the body instead, so the legs
    // stay under it (no leaning like a plank over feet left behind) until the foot gets to step
    void DragTrailingFoot(Foot foot)
    {
        if (foot.swinging)
        {
            return;
        }
        float along = AlongBody(foot, foot.ankle);
        if (along >= -gait.maxFootBack)
        {
            return;
        }
        Vector3 shift = BodyYaw() * Vector3.forward * (-gait.maxFootBack - along);
        foot.ankle += shift;
        foot.ground += shift;
    }

    // A planted foot left behind at the back limit: it has to step now instead of stretching on.
    // (Not the front one: a foot that just landed far ahead would keep stepping again and again)
    bool PastLimit(Foot foot)
    {
        return AlongBody(foot, foot.ankle) < -gait.maxFootBack * 0.9f;
    }

    void OnDrawGizmosSelected()
    {
        if (!showDebug || left == null || !Application.isPlaying)
        {
            return;
        }
        foreach (Foot foot in new[] { left, right })
        {
            Gizmos.color = foot.swinging ? Color.yellow : Color.cyan;
            Gizmos.DrawWireSphere(foot.ankle, 0.06f);
        }
    }
}
