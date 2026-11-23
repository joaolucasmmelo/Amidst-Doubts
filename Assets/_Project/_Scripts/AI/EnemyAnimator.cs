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

    Vector3 lastPosition;
    float speed;

    public float WalkBlendSpeed => walkBlendSpeed;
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
        }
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
