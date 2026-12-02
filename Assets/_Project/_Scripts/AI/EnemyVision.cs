using UnityEngine;
using UnityEngine.AI;

// Vision cone: the target is seen when it is in range, inside the angle and nothing blocks the line of sight
public class EnemyVision : MonoBehaviour
{
    [SerializeField] LayerMask obstacleLayers = ~0;

    EnemyData data;
    NavMeshAgent agent;

    public void Setup(EnemyData enemyData)
    {
        data = enemyData;
        agent = GetComponent<NavMeshAgent>();
    }

    // Negative = EnemyData.eyeHeight (a crawling enemy sees from near the floor)
    float eyeHeightOverride = -1f;

    public Vector3 EyePosition => GetEyePosition(data, agent);

    public void SetEyeHeight(float height)
    {
        eyeHeightOverride = height;
    }

    // Eye height is measured from the feet, not from the pivot
    Vector3 GetEyePosition(EnemyData enemyData, NavMeshAgent navAgent)
    {
        float pivotHeight = navAgent != null ? navAgent.baseOffset : 0f;
        float eyeHeight = eyeHeightOverride >= 0f ? eyeHeightOverride : enemyData.eyeHeight;
        return transform.position + Vector3.up * (eyeHeight - pivotHeight);
    }

    public bool CanSee(Collider target)
    {
        if (target == null)
        {
            return false;
        }

        Vector3 targetPoint = target.bounds.center;
        Vector3 toTarget = targetPoint - EyePosition;

        if (toTarget.magnitude > data.viewDistance)
        {
            return false;
        }

        // Angle is checked on the horizontal plane so height differences don't hide the target
        Vector3 flatToTarget = Vector3.ProjectOnPlane(toTarget, Vector3.up);
        if (Vector3.Angle(transform.forward, flatToTarget) > data.viewAngle / 2f)
        {
            return false;
        }

        // Line of sight: the first thing hit must be the target or something attached to it
        if (Physics.Raycast(EyePosition, toTarget.normalized, out RaycastHit hit, data.viewDistance, obstacleLayers, QueryTriggerInteraction.Ignore))
        {
            return hit.transform.IsChildOf(target.transform);
        }
        return false;
    }

    void OnDrawGizmosSelected()
    {
        EnemyBrain brain = GetComponent<EnemyBrain>();
        EnemyData gizmoData = data != null ? data : brain != null ? brain.Data : null;
        if (gizmoData == null)
        {
            return;
        }

        Vector3 eye = GetEyePosition(gizmoData, GetComponent<NavMeshAgent>());
        Vector3 left = Quaternion.Euler(0f, -gizmoData.viewAngle / 2f, 0f) * transform.forward;
        Vector3 right = Quaternion.Euler(0f, gizmoData.viewAngle / 2f, 0f) * transform.forward;

        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(eye, eye + left * gizmoData.viewDistance);
        Gizmos.DrawLine(eye, eye + right * gizmoData.viewDistance);
        Gizmos.DrawWireSphere(eye, gizmoData.viewDistance);
    }
}
