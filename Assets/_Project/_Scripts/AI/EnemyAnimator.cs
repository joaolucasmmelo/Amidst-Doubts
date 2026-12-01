using UnityEngine;

// Drives an enemy's Animator from how fast it really moves, so it works both while the NavMeshAgent
// walks it and while it crosses a passage by hand. Speed blends Idle into Walk over the first
// walkBlendSpeed m/s; past that the walk plays at (speed / walkClipSpeed) so the feet don't slide
public class EnemyAnimator : MonoBehaviour
{
    public const string SpeedParam = "Speed";
    static readonly int SpeedHash = Animator.StringToHash(SpeedParam);

    // A jump bigger than this in one frame is a teleport (Warp, door push), not walking
    const float MaxStepPerFrame = 1f;

    [Tooltip("Animator of the model (child of the enemy). Empty = first one found in the children")]
    [SerializeField] Animator animator;
    [Tooltip("Meters per second the walk clip covers at normal playback. Tune until the feet stop sliding")]
    [SerializeField] float walkClipSpeed = 1.2f;
    [Tooltip("Speed in m/s at which the blend is fully Walk. Below it Idle and Walk mix while starting or stopping")]
    [SerializeField] float walkBlendSpeed = 0.3f;
    [Tooltip("How fast the measured speed follows the real one. Higher = snappier, lower = smoother")]
    [SerializeField] float speedSmoothing = 10f;
    [Tooltip("Play the walk clip while moving. Off = the model stays on Idle (base pose) and EnemyLegs walks the legs")]
    [SerializeField] bool useWalkClip = false;

    [Header("Fall and crawl")]
    [Tooltip("Meters per second the crawl clip covers at normal playback. Tune until the hands stop sliding")]
    [SerializeField] float crawlClipSpeed = 0.4f;
    [Tooltip("Crawl playback rate while not moving (slow squirming instead of freezing)")]
    [SerializeField] float crawlIdleRate = 0.15f;
    [SerializeField] float fallFadeTime = 0.15f;

    [Header("Attack (upper body only)")]
    [Tooltip("Playback speed of the attack clip. Tune so the hands strike during the lunge's hit window")]
    [SerializeField] float attackClipSpeed = 1f;
    [Tooltip("Seconds to blend the attack in and out over the procedural upper body")]
    [SerializeField] float attackFadeTime = 0.15f;
    [Tooltip("Playback speed of the bite clip while holding the player. Tune so the bite lands when the damage does (EnemyData.grabBiteDelay)")]
    [SerializeField] float biteClipSpeed = 1f;
    [SerializeField] float biteFadeTime = 0.2f;

    public const string FallState = "Fall";
    public const string CrawlState = "Crawl";
    public const string AttackLayer = "UpperBody";
    public const string AttackState = "Attack";
    public const string AttackSpeedParam = "AttackSpeed";
    public const string BiteState = "Bite";
    static readonly int BiteHash = Animator.StringToHash(BiteState);
    static readonly int FallHash = Animator.StringToHash(FallState);
    static readonly int CrawlHash = Animator.StringToHash(CrawlState);
    static readonly int AttackHash = Animator.StringToHash(AttackState);
    static readonly int AttackSpeedHash = Animator.StringToHash(AttackSpeedParam);

    EnemyBrain brain;
    int attackLayer = -1;
    float attackWeight;
    bool wasAttacking;
    bool wasGrabbing;

    Vector3 lastPosition;
    float speed;
    bool fallen;
    float fallTime;

    public float WalkBlendSpeed => walkBlendSpeed;
    // How much the attack clip owns the upper body right now (0-1); EnemyBody fades its swing by it
    public float AttackWeight => attackWeight;
    // The bite clip played to its end (false while fading into it, or with no attack layer)
    public bool BiteFinished
    {
        get
        {
            if (animator == null || attackLayer < 0 || animator.IsInTransition(attackLayer))
            {
                return false;
            }
            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(attackLayer);
            return state.shortNameHash == BiteHash && state.normalizedTime >= 1f;
        }
    }
    public bool HasBiteAnimation => animator != null && attackLayer >= 0;
    // Playing the fall (the controller moves on to the crawl when it ends). The first frames count
    // too, before the Animator has started the fade
    public bool IsFalling
    {
        get
        {
            if (!fallen || animator == null)
            {
                return false;
            }
            if (Time.time - fallTime < 0.2f)
            {
                return true;
            }
            AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(0);
            AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(0);
            return current.shortNameHash == FallHash || (animator.IsInTransition(0) && next.shortNameHash == FallHash);
        }
    }

    // While the brain attacks (standing), the attack clip plays from the start on the upper-body layer
    // and fades in over the procedural arms and spine; it fades out when the attack ends. Crawling
    // attacks have no clip yet (the crawl owns the whole body)
    void UpdateAttackLayer()
    {
        if (attackLayer < 0)
        {
            return;
        }
        bool attacking = brain != null && brain.IsAttacking && !fallen;
        if (attacking && !wasAttacking)
        {
            // Slower attack (individual tempo, per-attack variation) = slower clip, so the strike still
            // lands in the lunge's hit window
            float timeScale = Mathf.Max(0.1f, brain.AttackTimeScale);
            animator.SetFloat(AttackSpeedHash, attackClipSpeed / timeScale);
            animator.Play(AttackHash, attackLayer, 0f);
        }
        wasAttacking = attacking;

        // The lunge connected: moves on to the bite on the same layer
        bool grabbing = attacking && brain.IsGrabbing;
        if (grabbing && !wasGrabbing)
        {
            animator.SetFloat(AttackSpeedHash, biteClipSpeed);
            animator.CrossFadeInFixedTime(BiteHash, biteFadeTime, attackLayer);
        }
        wasGrabbing = grabbing;

        float rate = attackFadeTime > 0f ? Time.deltaTime / attackFadeTime : 1f;
        attackWeight = Mathf.MoveTowards(attackWeight, attacking ? 1f : 0f, rate);
        animator.SetLayerWeight(attackLayer, attackWeight);
    }

    // Drops to the floor; afterwards the enemy only crawls
    public void Fall()
    {
        if (fallen || animator == null)
        {
            return;
        }
        fallen = true;
        fallTime = Time.time;
        animator.speed = 1f;
        animator.CrossFadeInFixedTime(FallHash, fallFadeTime, 0);
    }

    // Already on the floor (restored from a save with a crippled leg): straight to the crawl, no fall
    public void StartOnFloor()
    {
        if (fallen || animator == null)
        {
            return;
        }
        fallen = true;
        // Far in the past, so IsFalling doesn't count the first frames as falling
        fallTime = -100f;
        animator.Play(CrawlHash, 0, 0f);
    }

    // Smoothed real speed in m/s (teleports ignored)
    public float Speed => speed;

    void Awake()
    {
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }
        if (animator != null)
        {
            // The agent moves the enemy, the animation only follows
            animator.applyRootMotion = false;
            // -1 until Setup Hollow Animator builds the layer
            attackLayer = animator.GetLayerIndex(AttackLayer);
        }
        brain = GetComponent<EnemyBrain>();
        lastPosition = transform.position;
    }

    void Update()
    {
        if (animator == null || Time.deltaTime <= 0f)
        {
            return;
        }

        Vector3 delta = transform.position - lastPosition;
        delta.y = 0f;
        lastPosition = transform.position;

        float measured = delta.magnitude > MaxStepPerFrame ? 0f : delta.magnitude / Time.deltaTime;
        speed = Mathf.Lerp(speed, measured, 1f - Mathf.Exp(-speedSmoothing * Time.deltaTime));
        UpdateAttackLayer();

        if (fallen)
        {
            // The fall plays at its own pace; the crawl follows the real speed like the walk
            animator.speed = IsFalling ? 1f : Mathf.Max(crawlIdleRate, speed / crawlClipSpeed);
            return;
        }

        if (!useWalkClip)
        {
            animator.SetFloat(SpeedHash, 0f);
            animator.speed = 1f;
            return;
        }

        animator.SetFloat(SpeedHash, speed);
        // Playback follows the real speed once fully walking; eases in from normal speed while blending
        float walkRate = Mathf.Max(walkBlendSpeed, speed) / walkClipSpeed;
        animator.speed = speed >= walkBlendSpeed ? walkRate : Mathf.Lerp(1f, walkRate, speed / walkBlendSpeed);
    }
}
