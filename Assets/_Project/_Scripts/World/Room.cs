using UnityEngine;

// A room of the map. Goes on the object that groups the room's geometry, under its Zone.
// The map bake starts at the seed point and floods the NavMesh until it hits passages:
// everything reached is this room's floor
public class Room : MonoBehaviour
{
    [Tooltip("Optional point inside the room where the bake starts. Empty uses the center of the room's colliders. " +
             "Needed when that center falls outside the floor (L or U shaped rooms)")]
    [SerializeField] Transform seed;

    Zone zone;
    bool safeRoomChecked;
    bool isSafeRoom;

    // Has a SafeRoom component: no enemy may ever enter it
    public bool IsSafeRoom
    {
        get
        {
            // Components can be added while editing, so only cache in Play mode
            if (!Application.isPlaying || !safeRoomChecked)
            {
                isSafeRoom = GetComponent<SafeRoom>() != null;
                safeRoomChecked = Application.isPlaying;
            }
            return isSafeRoom;
        }
    }

    public Zone Zone
    {
        get
        {
            // Hierarchy can change while editing, so only cache in Play mode
            if (!Application.isPlaying || zone == null)
            {
                zone = GetComponentInParent<Zone>();
            }
            return zone;
        }
    }

    public Vector3 GetSeedPoint()
    {
        if (seed != null)
        {
            return seed.position;
        }

        Bounds bounds = new Bounds(transform.position, Vector3.zero);
        bool found = false;
        foreach (Collider roomCollider in GetComponentsInChildren<Collider>())
        {
            if (roomCollider.isTrigger)
            {
                continue;
            }
            if (!found)
            {
                bounds = roomCollider.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(roomCollider.bounds);
            }
        }
        return bounds.center;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.white;
        Gizmos.DrawWireSphere(GetSeedPoint(), 0.3f);
    }
}
