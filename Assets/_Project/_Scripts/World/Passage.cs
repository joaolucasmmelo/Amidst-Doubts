using Unity.AI.Navigation;
using UnityEngine;

public enum TraversalType
{
    Walk,
    Crouch,
    Crawl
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

    public NavMeshLink Link { get; private set; }
    public Transform SideA => sideA;
    public Transform SideB => sideB;
    public TraversalType Traversal => traversalType;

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
    }
}
