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
    // After hitting the floor the body rebounds this much of the way back up (standing weight), for this long
    const float FallBounce = 0.06f;
    const float FallBounceTime = 0.2f;
    // Seconds to blend into and out of the crawl attack
    const float CrawlAttackFadeTime = 0.15f;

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


    [Header("Attack (upper body only)")]
    [Tooltip("Seconds to blend the attack in and out over the procedural upper body")]
    [SerializeField] float attackFadeTime = 0.15f;
    [SerializeField] float biteFadeTime = 0.2f;

    // Clip speeds live in the EnemyData (Clip speeds), read every frame
    static EnemyData defaults;
    EnemyData Data => brain != null && brain.Data != null ? brain.Data : defaults ??= ScriptableObject.CreateInstance<EnemyData>();
    float crawlClipSpeed => Data.crawlClipSpeed;
    float crawlIdleRate => Data.crawlIdleRate;
    float attackClipSpeed => Data.attackClipSpeed;
    float biteClipSpeed => Data.biteClipSpeed;
    float crawlAttackClipSpeed => Data.crawlAttackClipSpeed;

    public const string CrawlState = "Crawl";
    public const string CrawlAttackState = "CrawlAttack";
    // Layer holding the standing pose over everything while it falls (its weight goes from 1 to 0)
    public const string StandLayer = "Stand";
    public const string StandState = "Standing";
    public const string AttackLayer = "UpperBody";
    public const string AttackState = "Attack";
    public const string AttackSpeedParam = "AttackSpeed";
    public const string BiteState = "Bite";
    static readonly int BiteHash = Animator.StringToHash(BiteState);
    static readonly int CrawlHash = Animator.StringToHash(CrawlState);
    static readonly int CrawlAttackHash = Animator.StringToHash(CrawlAttackState);
    static readonly int StandHash = Animator.StringToHash(StandState);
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
    float fallStart;
    bool crawlAttacking;
    bool fallLanded;
    int standLayer = -1;
    float FallTime => Mathf.Max(0.05f, Data.fallTime);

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
    // Falling and lying still after hitting the floor, before crawling (the brain waits meanwhile)
    public bool IsFalling => fallen && Time.time - fallStart < FallTime + Data.fallLieTime;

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

    // Drops to the floor; afterwards the enemy only crawls. The fall is a blend from the standing pose (Stand layer,
    // over everything) to the first frame of the crawl, lying down: the blend follows a constant acceleration
    // (fallen part = t², like gravity), so it starts slow and hits the floor fast, then bounces a little
    public void Fall()
    {
        if (fallen || animator == null)
        {
            return;
        }
        fallen = true;
        fallStart = Time.time;
        animator.Play(CrawlHash, 0, 0f);
        if (standLayer >= 0)
        {
            animator.Play(StandHash, standLayer, 0f);
            animator.SetLayerWeight(standLayer, 1f);
            // Both poses held still while blending
            animator.speed = 0f;
        }
        else
        {
            // No Stand layer yet (Setup Hollow Animator not run again): plain fade
            animator.speed = 1f;
            animator.CrossFadeInFixedTime(CrawlHash, FallTime, 0);
        }
    }

    // Already on the floor (restored from a save with a crippled leg): straight to the crawl, no fall
    public void StartOnFloor()
    {
        if (fallen || animator == null)
        {
            return;
        }
        fallen = true;
        // Far in the past, so the fall (and its landing sound) are already over
        fallStart = -100f;
        fallLanded = true;
        animator.Play(CrawlHash, 0, 0f);
        if (standLayer >= 0)
        {
            animator.SetLayerWeight(standLayer, 0f);
        }
        animator.speed = 1f;
    }

    // Standing weight while falling: 1 - (t/T)², then a small rebound off the floor
    void UpdateFall()
    {
        float t = Time.time - fallStart;
        if (standLayer >= 0)
        {
            float weight;
            if (t < FallTime)
            {
                float fallen01 = t / FallTime;
                weight = 1f - fallen01 * fallen01;
            }
            else
            {
                if (!fallLanded)
                {
                    fallLanded = true;
                    SoundBank.Play(Sounds.HollowBodyFall, transform.position);
                }
                float bounce = (t - FallTime) / FallBounceTime;
                weight = bounce < 1f ? FallBounce * Mathf.Sin(bounce * Mathf.PI) : 0f;
            }
            animator.SetLayerWeight(standLayer, weight);
        }

        if (IsFalling)
        {
            animator.speed = standLayer >= 0 ? 0f : 1f;
            return;
        }

        // Attacking on the floor: the whole body plays the crawl attack, at the attack's tempo
        bool attacking = brain != null && brain.IsAttacking;
        if (attacking != crawlAttacking)
        {
            crawlAttacking = attacking;
            if (attacking)
            {
                float timeScale = Mathf.Max(0.1f, brain.AttackTimeScale);
                animator.SetFloat(AttackSpeedHash, crawlAttackClipSpeed / timeScale);
                animator.CrossFadeInFixedTime(CrawlAttackHash, CrawlAttackFadeTime, 0, 0f);
            }
            else
            {
                animator.CrossFadeInFixedTime(CrawlHash, CrawlAttackFadeTime, 0);
            }
        }
        if (crawlAttacking)
        {
            // Holding the player: the clip stops where it caught them (the bite), and goes on to the
            // recovery once it lets go
            animator.speed = brain.IsGrabbing ? 0f : 1f;
            return;
        }

        // The crawl follows the real speed like the walk (squirms slowly when it can't move)
        animator.speed = Mathf.Max(crawlIdleRate, speed / crawlClipSpeed);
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
            // -1 until Setup Hollow Animator builds the layers
            attackLayer = animator.GetLayerIndex(AttackLayer);
            standLayer = animator.GetLayerIndex(StandLayer);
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
            UpdateFall();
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
