using UnityEngine;
using UnityEngine.Animations.Rigging;

// Puts the enemy's feet on the real ground with the leg rig (one Two Bone IK per leg).
// Each foot is placed where it rests in the bind pose, dropped onto the ground by a raycast and tilted
// to the slope; when a foot needs to reach lower than the body (stair edge, ramp) the whole model
// drops so the leg can get there. While walking the rig fades out and the walk clip takes over,
// until the procedural steps replace it. Built by Tools > Amidst Doubts > Setup Hollow Legs
[DefaultExecutionOrder(100)]
public class EnemyLegs : MonoBehaviour
{
    const int MaxHits = 8;

    [Header("Rig (filled by the setup menu)")]
    [Tooltip("Rig holding both leg IKs. Its weight is driven by this script")]
    [SerializeField] Rig legRig;
    [Tooltip("The model (Animator object). Moved down when a foot needs to reach lower")]
    [SerializeField] Transform model;
    [SerializeField] Transform leftTarget;
    [SerializeField] Transform rightTarget;
    [Tooltip("Ankle position in the model's space in the bind pose (y = ankle height above the sole)")]
    [SerializeField] Vector3 leftRest;
    [SerializeField] Vector3 rightRest;

    [Header("Stance")]
    [Tooltip("Extra distance each foot is set apart from the bind pose, in meters")]
    [SerializeField] float stanceWidth = 0f;
    [Tooltip("Moves both feet forward (or back, negative) from the bind pose, in meters")]
    [SerializeField] float stanceForward = 0f;

    [Header("Ground")]
    [SerializeField] LayerMask groundMask = ~0;
    [Tooltip("How far above the body's floor the ground is searched (step up)")]
    [SerializeField] float stepUp = 0.5f;
    [Tooltip("How far below the body's floor the ground is searched (step down)")]
    [SerializeField] float stepDown = 0.5f;
    [Tooltip("Max meters the model drops so a foot can reach lower ground")]
    [SerializeField] float maxHipDrop = 0.4f;
    [Tooltip("How fast the feet follow the ground. Lower = smoother, laggier")]
    [SerializeField] float footSmoothing = 15f;
    [Tooltip("How fast the model drops and rises")]
    [SerializeField] float hipSmoothing = 8f;

    [Header("Walking (until procedural steps)")]
    [Tooltip("Above this speed (m/s) the leg rig fades out and the walk clip moves the legs")]
    [SerializeField] float walkFadeSpeed = 0.15f;
    [Tooltip("Seconds to fade the leg rig in or out")]
    [SerializeField] float fadeTime = 0.25f;

    [SerializeField] bool showDebug;

    readonly RaycastHit[] hits = new RaycastHit[MaxHits];
    EnemyAnimator enemyAnimator;
    Vector3 modelBaseLocal;
    Vector3 leftFoot, rightFoot;
    Vector3 leftNormal = Vector3.up, rightNormal = Vector3.up;
    float hipDrop;
    float weight = 1f;

    void Awake()
    {
        enemyAnimator = GetComponent<EnemyAnimator>();
        if (model != null)
        {
            modelBaseLocal = model.localPosition;
        }
    }

    void Start()
    {
        if (!IsReady())
        {
            return;
        }
        // Snap on spawn, smoothing only after
        PlaceFoot(leftRest, -1f, out leftFoot, out leftNormal, out _);
        PlaceFoot(rightRest, 1f, out rightFoot, out rightNormal, out _);
    }

    void Update()
    {
        if (!IsReady() || Time.deltaTime <= 0f)
        {
            return;
        }

        bool walking = enemyAnimator != null && enemyAnimator.Speed > walkFadeSpeed;
        float rate = fadeTime > 0f ? Time.deltaTime / fadeTime : 1f;
        weight = Mathf.MoveTowards(weight, walking ? 0f : 1f, rate);
        legRig.weight = weight;

        PlaceFoot(leftRest, -1f, out Vector3 leftGoal, out Vector3 leftGoalNormal, out float leftHeight);
        PlaceFoot(rightRest, 1f, out Vector3 rightGoal, out Vector3 rightGoalNormal, out float rightHeight);

        float footFollow = 1f - Mathf.Exp(-footSmoothing * Time.deltaTime);
        leftFoot = Vector3.Lerp(leftFoot, leftGoal, footFollow);
        rightFoot = Vector3.Lerp(rightFoot, rightGoal, footFollow);
        leftNormal = Vector3.Slerp(leftNormal, leftGoalNormal, footFollow);
        rightNormal = Vector3.Slerp(rightNormal, rightGoalNormal, footFollow);

        // The lower foot decides how much the body drops (a raised foot just bends the knee)
        float neededDrop = Mathf.Clamp(-Mathf.Min(leftHeight, rightHeight), 0f, maxHipDrop);
        hipDrop = Mathf.Lerp(hipDrop, neededDrop, 1f - Mathf.Exp(-hipSmoothing * Time.deltaTime));
        model.localPosition = modelBaseLocal + Vector3.down * (hipDrop * weight);

        // Targets are written every frame; the rig reads them when the Animator evaluates (after Update)
        SetTarget(leftTarget, leftFoot, leftNormal);
        SetTarget(rightTarget, rightFoot, rightNormal);
    }

    bool IsReady()
    {
        return legRig != null && model != null && leftTarget != null && rightTarget != null;
    }

    // Where the ankle goes: the rest spot in the body's frame, dropped onto the ground.
    // height = ground height relative to the body's floor (negative = lower)
    void PlaceFoot(Vector3 rest, float side, out Vector3 ankle, out Vector3 normal, out float height)
    {
        Vector3 floor = FloorPoint();
        Vector3 flat = new Vector3(rest.x + stanceWidth * side, 0f, rest.z + stanceForward);
        Vector3 spot = floor + transform.rotation * flat;

        if (CastGround(spot + Vector3.up * stepUp, stepUp + stepDown, out RaycastHit hit))
        {
            normal = hit.normal;
            height = hit.point.y - floor.y;
            ankle = hit.point + normal * rest.y;
        }
        else
        {
            normal = Vector3.up;
            height = 0f;
            ankle = spot + Vector3.up * rest.y;
        }
    }

    // The body's floor: where the model's feet are when nothing drops it
    Vector3 FloorPoint()
    {
        return model.parent != null ? model.parent.TransformPoint(modelBaseLocal) : modelBaseLocal;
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

    // Foot faces where the body faces, tilted to the ground (the rig keeps the foot's own bind offset)
    void SetTarget(Transform target, Vector3 position, Vector3 normal)
    {
        target.SetPositionAndRotation(position, Quaternion.FromToRotation(Vector3.up, normal) * transform.rotation);
    }
}
