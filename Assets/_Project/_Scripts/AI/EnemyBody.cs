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

    // Hit reaction: fastest spring step (stays stable at low frame rates), shiver speed, how far a body
    // shot pushes the hips, knee shiver in meters per degree, and how sideways a shot must come to pick
    // the side the knee/elbow is thrown to (else it goes outward)
    const float SpringStep = 0.01f;
    const float ShiverSpeed = 35f;
    const float HipPush = 0.02f;
    const float KneeShiverMeters = 0.01f;
    const float SideShotThreshold = 0.2f;
    // Head shot: how far the gaze is thrown, per meter of look distance (back along the shot, up)
    // Seconds the spine takes to bend back on a head shot (fast: it's the hit)
    const float RecoilInTime = 0.06f;
    const float HeadJoltBack = 0.5f;
    const float HeadJoltUp = 0.4f;

    // A damped spring on a vector (degrees around its axis, or meters) plus a fading shiver.
    // A kick snaps it out; it wobbles back to rest, smaller each time
    class Wobble
    {
        public Vector3 value;
        Vector3 velocity;
        float shiver;
        float shiverLeft;
        readonly float channel;

        public Wobble(float noiseChannel)
        {
            channel = noiseChannel;
        }

        // Peaks close to `kick` (the spring is started with the speed that gets there)
        public void Kick(Vector3 kick, float frequency, float shiverDegrees, float shiverTime)
        {
            velocity += kick * (2f * Mathf.PI * frequency);
            shiver = Mathf.Max(shiver * (shiverTime > 0f ? shiverLeft / shiverTime : 0f), shiverDegrees);
            shiverLeft = shiverTime;
        }

        public void Update(float dt, float frequency, float damping)
        {
            float omega = 2f * Mathf.PI * frequency;
            int steps = Mathf.CeilToInt(dt / SpringStep);
            float step = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                velocity += (-omega * omega * value - 2f * damping * omega * velocity) * step;
                value += velocity * step;
            }
            shiverLeft = Mathf.Max(0f, shiverLeft - dt);
        }

        // Single-number springs (elbow, knee) use only x
        public float Amount => value.x;

        // Fading fast shake, degrees on three axes
        public Vector3 Shiver(float shiverTime, float noiseOffset)
        {
            if (shiverLeft <= 0f || shiverTime <= 0f)
            {
                return Vector3.zero;
            }
            float time = Time.time * ShiverSpeed;
            float offset = noiseOffset + channel;
            Vector3 noise = new Vector3(Mathf.PerlinNoise(time, offset), Mathf.PerlinNoise(offset, time), Mathf.PerlinNoise(time, offset + 5f)) * 2f - Vector3.one;
            return noise * (shiver * shiverLeft / shiverTime);
        }

        public Quaternion Rotation(float shiverTime, float noiseOffset)
        {
            Quaternion rotation = Quaternion.identity;
            float angle = value.magnitude;
            if (angle > 0.001f)
            {
                rotation = Quaternion.AngleAxis(angle, value / angle);
            }
            return Quaternion.Euler(Shiver(shiverTime, noiseOffset)) * rotation;
        }
    }

    readonly Wobble hipMove = new Wobble(31f);
    readonly Wobble torso = new Wobble(32f);
    // Degrees around the shoulder-hand line
    readonly Wobble leftElbow = new Wobble(33f);
    readonly Wobble rightElbow = new Wobble(34f);
    // Meters to the body's right
    readonly Wobble leftKnee = new Wobble(35f);
    readonly Wobble rightKnee = new Wobble(36f);

    EnemyLegs legs;
    EnemyHealth health;
    EnemyLook look;
    EnemyAnimator enemyAnimator;
    Transform leftHand, rightHand;
    // 0 = working arm, 1 = hanging dead
    float leftDead, rightDead;
    Vector3 hang = Vector3.down;
    Vector3 hangVelocity;
    Vector3 lastVelocity;
    float sway, swayVelocity;
    float lean, leanVelocity;
    // Head shot: the spine bends back fast, then comes back slowly (degrees)
    float recoil, recoilVelocity;
    float recoilGoal, recoilGoalVelocity;
    float dip, dipVelocity;
    float leftArm, leftArmVelocity;
    float rightArm, rightArmVelocity;
    // Which leg is forward: +1 left fully forward, -1 right fully forward. Held while both feet are down
    float legPhase;

    void Awake()
    {
        legs = GetComponent<EnemyLegs>();
        health = GetComponent<EnemyHealth>();
        if (health != null)
        {
            health.Damaged += OnDamaged;
        }
        look = GetComponent<EnemyLook>();
        enemyAnimator = GetComponent<EnemyAnimator>();
        Animator animator = GetComponentInChildren<Animator>();
        if (animator != null && animator.isHuman)
        {
            leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        }
    }

    // Crippled arms hang dead right away instead of blending in (enemy restored from a save)
    public void SnapDeadArms()
    {
        if (health == null)
        {
            return;
        }
        leftDead = health.IsCrippled(BodyPart.LeftArm) ? 1f : 0f;
        rightDead = health.IsCrippled(BodyPart.RightArm) ? 1f : 0f;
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

        hipMove.Update(dt, gait.torsoHitFrequency, gait.torsoHitDamping);
        torso.Update(dt, gait.torsoHitFrequency, gait.torsoHitDamping);
        leftElbow.Update(dt, gait.armHitFrequency, gait.armHitDamping);
        rightElbow.Update(dt, gait.armHitFrequency, gait.armHitDamping);
        leftKnee.Update(dt, gait.hitFrequency, gait.hitDamping);
        rightKnee.Update(dt, gait.hitFrequency, gait.hitDamping);
        // Shot knees swing sideways through the leg IK hints
        legs.SetKneeShake(
            leftKnee.Amount + leftKnee.Shiver(gait.hitShiverTime, legs.NoiseOffset).x * KneeShiverMeters,
            rightKnee.Amount + rightKnee.Shiver(gait.hitShiverTime, legs.NoiseOffset).x * KneeShiverMeters);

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
        Apply(hips, hipRotation, right * sway + up * bob + hipMove.value);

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
        // Head shot recoil: the goal fades out over headRecoilTime, the bend follows it quickly
        recoilGoal = Mathf.SmoothDamp(recoilGoal, 0f, ref recoilGoalVelocity, gait.headRecoilTime * 0.5f);
        recoil = Mathf.SmoothDamp(recoil, recoilGoal, ref recoilVelocity, RecoilInTime);
        float pitch = gait.hunch + lean + stumbleLean - recoil;

        Vector2 shake = Tremor(gait, 0f);
        // Split between the two spine bones so it bends instead of kinking
        // The attack clip owns the arms and spine while it plays: the walk's swing, lean and posture fade
        // out under it (tremor, dead arm and hit reactions stay on top)
        float procedural = 1f - (enemyAnimator != null ? enemyAnimator.AttackWeight : 0f);
        Quaternion spineRotation = Quaternion.AngleAxis(-twist * gait.counterTwist * 0.5f * procedural + shake.x, up)
            // The hunched posture stays (fading it out made the body straighten up, looking like it leaned back)
            * Quaternion.AngleAxis((gait.hunch + (pitch + recoil - gait.hunch) * procedural - recoil) * 0.5f + shake.y, right)
            // Body rock 0: the spine takes back the hips' roll (upright chest); 1: the torso tilts with the hips;
            // 2: twice as much (half per spine bone)
            * Quaternion.AngleAxis(roll * (gait.bodyRock - 1f) * 0.5f * procedural, forward);
        // A hit on the torso or head bends both spine bones half each
        Quaternion torsoHit = Quaternion.Slerp(Quaternion.identity, torso.Rotation(gait.hitShiverTime, legs.NoiseOffset), 0.5f);
        Apply(spine, torsoHit * spineRotation, Vector3.zero);
        Apply(chest, torsoHit * spineRotation, Vector3.zero);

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
        ApplyArm(leftUpperArm, leftLowerArm, leftHand, leftArm * procedural + leftShake.x, -gait.armSpread * procedural + leftShake.y, leftDead, gait, right, forward,
            ElbowShake(leftUpperArm, leftHand, leftElbow, gait));
        ApplyArm(rightUpperArm, rightLowerArm, rightHand, rightArm * procedural + rightShake.x, gait.armSpread * procedural + rightShake.y, rightDead, gait, right, forward,
            ElbowShake(rightUpperArm, rightHand, rightElbow, gait));
    }

    // The whole arm turns around the line from shoulder to hand: the hand stays, the elbow swings out
    // and back (like the knee). Plus the shiver
    Quaternion ElbowShake(OverrideTransform upper, Transform hand, Wobble elbow, GaitProfile gait)
    {
        Quaternion shiver = Quaternion.Euler(elbow.Shiver(gait.hitShiverTime, legs.NoiseOffset));
        Transform shoulder = upper != null ? upper.data.constrainedObject : null;
        if (shoulder == null || hand == null)
        {
            return shiver;
        }
        Vector3 axis = hand.position - shoulder.position;
        if (axis.sqrMagnitude < 0.0001f)
        {
            return shiver;
        }
        return shiver * Quaternion.AngleAxis(elbow.Amount, axis.normalized);
    }

    // ==== HIT REACTION ====
    // Head: the upper body snaps back and the gaze is thrown off. Arm: the elbow shakes side to side.
    // Leg: the knee shakes side to side. Anything else: the torso jolts around the hips like a pushed
    // rigid body, (lever from the hips) x (shot direction), so a hit off-center also twists
    void OnDamaged(BodyPart part, float damage, Vector3 point, Vector3 direction)
    {
        GaitProfile gait = legs.Gait;
        if (!enabled || gait == null || hips == null || hips.data.constrainedObject == null)
        {
            return;
        }

        // Unknown direction (not a shot): as if pushed from the front
        Vector3 shot = direction.sqrMagnitude > 0.0001f ? direction.normalized : -transform.forward;
        float strength = gait.hitReferenceDamage > 0f ? Mathf.Clamp(damage / gait.hitReferenceDamage, 0.3f, 2f) : 1f;
        // Each spring kicks with its own frequency, so the jolt still peaks at the set degrees
        float legFrequency = gait.hitFrequency;
        float armFrequency = gait.armHitFrequency;
        float torsoFrequency = gait.torsoHitFrequency;
        float shiver = gait.hitShiver * strength;
        float shiverTime = gait.hitShiverTime;
        Vector3 pelvis = hips.data.constrainedObject.position;
        Vector3 flatShot = Vector3.ProjectOnPlane(shot, Vector3.up);

        switch (part)
        {
            case BodyPart.Head:
                torso.Kick(Turn(pelvis, point, shot) * (gait.headKick * strength), torsoFrequency, shiver, shiverTime);
                recoilGoal = Mathf.Max(recoilGoal, gait.headRecoilLean * strength);
                recoilGoalVelocity = 0f;
                if (look != null)
                {
                    look.Jolt((flatShot * HeadJoltBack + Vector3.up * HeadJoltUp) * strength);
                }
                break;

            case BodyPart.LeftArm:
                leftElbow.Kick(Vector3.right * (gait.elbowShake * strength * SideOf(shot, -1f)), armFrequency, shiver, shiverTime);
                break;
            case BodyPart.RightArm:
                rightElbow.Kick(Vector3.right * (gait.elbowShake * strength * SideOf(shot, 1f)), armFrequency, shiver, shiverTime);
                break;

            case BodyPart.LeftLeg:
                leftKnee.Kick(Vector3.right * (gait.kneeShake * strength * SideOf(shot, -1f)), legFrequency, shiver, shiverTime);
                break;
            case BodyPart.RightLeg:
                rightKnee.Kick(Vector3.right * (gait.kneeShake * strength * SideOf(shot, 1f)), legFrequency, shiver, shiverTime);
                break;

            default:
                torso.Kick(Turn(pelvis, point, shot) * (gait.torsoKick * strength), torsoFrequency, shiver, shiverTime);
                hipMove.Kick(flatShot * (HipPush * strength), torsoFrequency, 0f, shiverTime);
                break;
        }
    }

    // Which way a limb is thrown first: along the shot when it comes from the side, else outward
    // (outward = -1 for a left limb, +1 for a right one). The spring then swings it back and forth
    float SideOf(Vector3 shot, float outward)
    {
        float sideways = Vector3.Dot(shot, transform.right);
        return Mathf.Abs(sideways) > SideShotThreshold ? Mathf.Sign(sideways) : outward;
    }

    // Unit-ish turn axis of a push along `shot` at `point` on a part pivoting at `pivot`
    static Vector3 Turn(Vector3 pivot, Vector3 point, Vector3 shot)
    {
        Vector3 lever = point - pivot;
        return lever.sqrMagnitude > 0.0001f ? Vector3.Cross(lever.normalized, shot) : Vector3.zero;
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
    void ApplyArm(OverrideTransform upper, OverrideTransform lower, Transform hand, float swing, float spread, float dead, GaitProfile gait, Vector3 right, Vector3 forward,
        Quaternion upperHit)
    {
        Quaternion upperRotation = Quaternion.AngleAxis(spread, forward) * Quaternion.AngleAxis(-swing, right);
        Quaternion lowerRotation = Quaternion.AngleAxis(-Mathf.Max(0f, swing) * gait.elbowBend, right);
        if (dead > 0f)
        {
            Transform elbow = lower != null ? lower.data.constrainedObject : null;
            upperRotation = Quaternion.Slerp(upperRotation, HangRotation(upper, elbow), dead);
            lowerRotation = Quaternion.Slerp(lowerRotation, HangRotation(lower, hand), dead);
        }
        // Hits shake the arm on top of everything, dead or not
        Apply(upper, upperHit * upperRotation, Vector3.zero);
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
