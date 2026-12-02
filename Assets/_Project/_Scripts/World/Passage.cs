using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;

public enum TraversalType
{
    Walk,
    Crouch,
    Crawl
}

public enum PassageAccess
{
    Everyone,
    // Only the enemy types in the list
    OnlyListed,
    // Every enemy type except the ones in the list
    AllExceptListed
}

// Connection between two rooms. The floor under it is cut out of the NavMesh,
// so its NavMeshLink is the only way to walk from one side to the other
[RequireComponent(typeof(NavMeshLink))]
public class Passage : MonoBehaviour
{
    [SerializeField] Transform sideA;
    [SerializeField] Transform sideB;
    [Tooltip("Only changes the animation used to go through")]
    [SerializeField] TraversalType traversalType = TraversalType.Walk;

    [Header("Enemy Permission")]
    [Tooltip("Capabilities an enemy needs to go through")]
    [SerializeField] EnemyCapabilities requiredCapabilities;
    [SerializeField] PassageAccess access = PassageAccess.Everyone;
    [Tooltip("Enemy types used by Access")]
    [SerializeField] List<EnemyData> enemies = new();

    public NavMeshLink Link { get; private set; }

    public bool IsRestricted => requiredCapabilities != EnemyCapabilities.None || access != PassageAccess.Everyone;

    // Whether this enemy type may go through. Without permission it bashes doors for no damage
    public virtual bool Allows(EnemyData enemy)
    {
        if (enemy == null)
        {
            return true;
        }
        if (!enemy.Can(requiredCapabilities))
        {
            return false;
        }

        switch (access)
        {
            case PassageAccess.OnlyListed:
                return enemies.Contains(enemy);
            case PassageAccess.AllExceptListed:
                return !enemies.Contains(enemy);
            default:
                return true;
        }
    }
    public Transform SideA => sideA;
    public Transform SideB => sideB;
    public TraversalType Traversal => traversalType;

    // Whether one of its two sides is a safe room: enemies never cross it, bash it or hold it open.
    // From the map's connection, or else from the rooms right past each side (a connection the map
    // didn't record let a Hollow walk into a safe room)
    public bool LeadsToSafeRoom
    {
        get
        {
            if (!safeRoomChecked && Map.Instance != null)
            {
                safeRoomChecked = true;
                leadsToSafeRoom = FindSafeRoom();
            }
            return leadsToSafeRoom;
        }
    }
    bool safeRoomChecked;
    bool leadsToSafeRoom;

    bool FindSafeRoom()
    {
        RoomConnection connection = Map.Instance.GetConnection(this);
        if (connection != null && ((connection.roomA != null && connection.roomA.IsSafeRoom) || (connection.roomB != null && connection.roomB.IsSafeRoom)))
        {
            return true;
        }
        foreach (Transform side in new[] { sideA, sideB })
        {
            if (side == null)
            {
                continue;
            }
            Vector3 away = side.position - transform.position;
            away.y = 0f;
            Vector3 step = away.sqrMagnitude > 0.0001f ? away.normalized : Vector3.zero;
            foreach (float distance in new[] { 0f, 0.5f, 1f })
            {
                Room room = Map.Instance.GetRoomAt(side.position + step * distance + Vector3.up * 0.1f);
                if (room != null && room.IsSafeRoom)
                {
                    return true;
                }
            }
        }
        return false;
    }

    // Open passages can always be walked through, doors override this
    public virtual bool IsOpen => true;

    protected virtual void Awake()
    {
        Link = GetComponent<NavMeshLink>();
        Link.startTransform = sideA;
        Link.endTransform = sideB;
        Link.UpdateLink();
    }

    // Returns the side closest to a position
    public Transform GetNearestSide(Vector3 position)
    {
        float distanceA = (sideA.position - position).sqrMagnitude;
        float distanceB = (sideB.position - position).sqrMagnitude;
        return distanceA <= distanceB ? sideA : sideB;
    }

    public Transform GetOppositeSide(Transform side)
    {
        return side == sideA ? sideB : sideA;
    }

    // +1 or -1: which side of the passage's middle plane (its local Z = 0) a position is on
    public float SideOf(Vector3 position)
    {
        return Vector3.Dot(position - transform.position, transform.forward) >= 0f ? 1f : -1f;
    }

    // True when the position is inside the passage area (between its sides, within its width).
    // onSideA tells which half of the passage it is in
    public bool TryGetSide(Vector3 position, out bool onSideA)
    {
        onSideA = false;
        if (sideA == null || sideB == null)
        {
            return false;
        }

        NavMeshLink link = Link != null ? Link : GetComponent<NavMeshLink>();
        Vector3 local = transform.InverseTransformPoint(position);
        float depth = Mathf.Abs(sideA.localPosition.z);

        if (Mathf.Abs(local.x) > link.width / 2f || Mathf.Abs(local.z) > depth || local.y < -0.5f || local.y > 2.5f)
        {
            return false;
        }

        onSideA = Mathf.Sign(local.z) == Mathf.Sign(sideA.localPosition.z);
        return true;
    }

    protected virtual void OnDrawGizmos()
    {
        if (sideA == null || sideB == null)
        {
            return;
        }

        Gizmos.color = IsOpen ? Color.green : Color.red;
        Gizmos.DrawLine(sideA.position, sideB.position);
        Gizmos.DrawWireSphere(sideA.position, 0.15f);
        Gizmos.DrawWireSphere(sideB.position, 0.15f);

#if UNITY_EDITOR
        if (IsRestricted)
        {
            UnityEditor.Handles.Label(transform.position + Vector3.up * 2.8f, "RESTRICTED", Map.LabelStyle(new Color(1f, 0.5f, 0f)));
        }
#endif
    }
}
