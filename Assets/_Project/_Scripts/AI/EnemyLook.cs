using UnityEngine;
using UnityEngine.Animations.Rigging;

// Turns the enemy's head (and a bit of the neck) toward the player while it sees them.
// Moves the look target that the Multi-Aim constraints of the look rig aim at, and fades the rig weight
// in and out so the head never snaps. Built by Tools > Amidst Doubts > Setup Hollow Rig
[RequireComponent(typeof(EnemyBrain))]
public class EnemyLook : MonoBehaviour
{
    [Tooltip("Rig holding the neck and head aims. Its weight is driven by this script")]
    [SerializeField] Rig lookRig;
    [Tooltip("Point the aims follow")]
    [SerializeField] Transform lookTarget;
    [SerializeField] Transform head;
    [Tooltip("Distance in front of the head where the gaze rests when not looking at anything")]
    [SerializeField] float restDistance = 2f;

    // Angle, blend and follow speed live in the GaitProfile (EnemyLegs.Gait), read every frame
    static GaitProfile defaults;
    EnemyLegs legs;
    GaitProfile Gait => legs != null ? legs.Gait : defaults ??= ScriptableObject.CreateInstance<GaitProfile>();
    float maxAngle => Gait.lookMaxAngle;
    float blendTime => Gait.lookBlendTime;
    float followSpeed => Gait.lookFollowSpeed;

    EnemyBrain brain;
    Transform playerEyes;
    float weight;

    void Awake()
    {
        brain = GetComponent<EnemyBrain>();
        legs = GetComponent<EnemyLegs>();
    }

    void Start()
    {
        // The player's camera is their eyes
        Camera eyes = Camera.main;
        if (eyes != null)
        {
            playerEyes = eyes.transform;
        }
        else
        {
            PlayerController player = FindFirstObjectByType<PlayerController>();
            playerEyes = player != null ? player.transform : null;
        }

        if (lookTarget != null && head != null)
        {
            lookTarget.position = RestPoint();
        }
    }

    void Update()
    {
        if (lookRig == null || lookTarget == null || head == null)
        {
            return;
        }

        bool looking = brain.SeesPlayer && playerEyes != null && WithinAngle(playerEyes.position);
        Vector3 goal = looking ? playerEyes.position : RestPoint();

        float follow = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
        lookTarget.position = Vector3.Lerp(lookTarget.position, goal, follow);

        float rate = blendTime > 0f ? Time.deltaTime / blendTime : 1f;
        weight = Mathf.MoveTowards(weight, looking ? 1f : 0f, rate);
        lookRig.weight = weight;
    }

    // Throws the gaze off by this many meters per meter of look distance (a head shot snaps the head
    // away); it comes back on its own as the target follows the player again
    public void Jolt(Vector3 offset)
    {
        if (lookTarget == null || head == null)
        {
            return;
        }
        float distance = Vector3.Distance(head.position, lookTarget.position);
        lookTarget.position += offset * distance;
    }

    bool WithinAngle(Vector3 point)
    {
        Vector3 toPoint = point - head.position;
        toPoint.y = 0f;
        return toPoint.sqrMagnitude > 0.01f && Vector3.Angle(transform.forward, toPoint) <= maxAngle;
    }

    Vector3 RestPoint()
    {
        return head.position + transform.forward * restDistance;
    }
}
