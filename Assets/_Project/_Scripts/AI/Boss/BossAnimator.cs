using UnityEngine;

// Drives the boss's Animator (AC_FirstBoss, built by Tools > Amidst Doubts > Setup First Boss). The Locomotion blend
// tree is 2D: Speed (real walking speed, Idle → Walk) and Turn (how fast the body is turning, -1 left .. +1 right,
// Idle → TurnLeft / TurnRight). Both are measured from how the boss really moves, so whatever the motor does the
// feet follow: walking faster than the walk clip plays it faster, and turning in place plays the turn clip at the
// pace the body turns (BossData.turnClipAngle), so the feet step around instead of sliding. The attack is played
// by the brain (PlayAttack) on the same layer: the boss stands still while it strikes
public class BossAnimator : MonoBehaviour
{
    public const string SpeedParam = "Speed";
    public const string TurnParam = "Turn";
    public const string AttackSpeedParam = "AttackSpeed";
    public const string LocomotionState = "Locomotion";
    public const string AttackState = "Attack";
    // Clips are found by these parts of their names (FBoss TurnLeft, FBoss TurnRight, FBoss Attack)
    public const string TurnLeftClip = "TurnLeft";
    public const string TurnRightClip = "TurnRight";
    static readonly int SpeedHash = Animator.StringToHash(SpeedParam);
    static readonly int TurnHash = Animator.StringToHash(TurnParam);
    static readonly int AttackSpeedHash = Animator.StringToHash(AttackSpeedParam);
    static readonly int LocomotionHash = Animator.StringToHash(LocomotionState);
    static readonly int AttackHash = Animator.StringToHash(AttackState);

    // A jump bigger than this in one frame is a teleport (warp), not walking
    const float MaxStepPerFrame = 1f;
    // A turn bigger than this in one frame (degrees) is a snap (load), not turning
    const float MaxTurnPerFrame = 45f;

    [Tooltip("Animator of the model (child of the boss). Empty = first one found in the children")]
    [SerializeField] Animator animator;
    [Tooltip("How fast the measured speed follows the real one. Higher = snappier, lower = smoother")]
    [SerializeField] float speedSmoothing = 8f;
    [Tooltip("How fast the measured turn follows the real one. Lower = the turn steps ease in and out more")]
    [SerializeField] float turnSmoothing = 6f;
    [Tooltip("Seconds to blend into and out of the attack")]
    [SerializeField] float attackFadeTime = 0.2f;

    BossBrain brain;
    Vector3 lastPosition;
    float lastYaw;
    float speed;
    // Smoothed turning speed in degrees per second (+ = right)
    float turnRate;
    bool attacking;
    // Degrees per second each turn clip turns at normal playback (0 = no clip)
    float leftClipRate;
    float rightClipRate;

    public Animator Animator => animator;

    // Length in seconds of the attack clip at playback 1 (0 = no clip)
    public float AttackClipLength => ClipLength(AttackState);

    void Awake()
    {
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }
        if (animator != null)
        {
            // The agent moves and turns the boss, the animation only follows
            animator.applyRootMotion = false;
        }
        brain = GetComponent<BossBrain>();
        lastPosition = transform.position;
        lastYaw = transform.eulerAngles.y;
    }

    void Start()
    {
        float angle = brain != null && brain.Data != null ? brain.Data.turnClipAngle : 45f;
        float left = ClipLength(TurnLeftClip);
        float right = ClipLength(TurnRightClip);
        leftClipRate = left > 0f ? angle / left : 0f;
        rightClipRate = right > 0f ? angle / right : 0f;
    }

    public void PlayAttack(float clipSpeed)
    {
        if (animator == null)
        {
            return;
        }
        attacking = true;
        animator.speed = 1f;
        animator.SetFloat(AttackSpeedHash, Mathf.Max(0.05f, clipSpeed));
        animator.CrossFadeInFixedTime(AttackHash, attackFadeTime, 0, 0f);
    }

    // Back to walking (attack over or cut short)
    public void EndAttack()
    {
        if (animator == null || !attacking)
        {
            return;
        }
        attacking = false;
        animator.CrossFadeInFixedTime(LocomotionHash, attackFadeTime, 0);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (animator == null || dt <= 0f)
        {
            return;
        }
        BossData data = brain != null ? brain.Data : null;

        // Real walking speed (teleports ignored)
        Vector3 delta = transform.position - lastPosition;
        delta.y = 0f;
        lastPosition = transform.position;
        float measured = delta.magnitude > MaxStepPerFrame ? 0f : delta.magnitude / dt;
        speed = Mathf.Lerp(speed, measured, 1f - Mathf.Exp(-speedSmoothing * dt));

        // Real turning speed (snaps ignored)
        float yaw = transform.eulerAngles.y;
        float turned = Mathf.DeltaAngle(lastYaw, yaw);
        lastYaw = yaw;
        float measuredTurn = Mathf.Abs(turned) > MaxTurnPerFrame ? 0f : turned / dt;
        turnRate = Mathf.Lerp(turnRate, measuredTurn, 1f - Mathf.Exp(-turnSmoothing * dt));

        float walkClipSpeed = data != null ? Mathf.Max(0.1f, data.walkClipSpeed) : 1.2f;
        // Turn steps only while (nearly) standing: walking, the walk clip already moves the feet through the curve
        float standing = 1f - Mathf.Clamp01(speed / (walkClipSpeed * 0.5f));
        float blendRate = data != null ? Mathf.Max(1f, data.turnBlendRate) : 25f;
        float turn = Mathf.Clamp(turnRate / blendRate, -1f, 1f) * standing;
        bool hasTurnClip = turn >= 0f ? rightClipRate > 0f : leftClipRate > 0f;
        if (!hasTurnClip)
        {
            turn = 0f;
        }

        animator.SetFloat(SpeedHash, speed);
        animator.SetFloat(TurnHash, turn);
        if (attacking)
        {
            animator.speed = 1f;
            return;
        }

        // Walking faster than the clip: the walk plays faster (the blend tree tops out at the walk clip's speed)
        float walkPlayback = speed > walkClipSpeed ? speed / walkClipSpeed : 1f;
        // Turning: the turn clip plays at the pace the body turns, so each step lands where the foot goes
        float turnPlayback = 1f;
        float clipRate = turn >= 0f ? rightClipRate : leftClipRate;
        if (clipRate > 0f)
        {
            float maxPlayback = data != null ? Mathf.Max(1f, data.maxTurnPlayback) : 2.5f;
            turnPlayback = Mathf.Clamp(Mathf.Abs(turnRate) / clipRate, 0.5f, maxPlayback);
        }
        animator.speed = Mathf.Lerp(walkPlayback, turnPlayback, Mathf.Abs(turn));
    }

    float ClipLength(string namePart)
    {
        if (animator == null || animator.runtimeAnimatorController == null)
        {
            return 0f;
        }
        foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
        {
            if (clip != null && clip.name.Contains(namePart))
            {
                return clip.length;
            }
        }
        return 0f;
    }
}
