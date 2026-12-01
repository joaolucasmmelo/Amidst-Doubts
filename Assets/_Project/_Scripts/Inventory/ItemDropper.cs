using UnityEngine;

// Puts discarded inventory items back into the world, thrown from the player's view
public class ItemDropper : MonoBehaviour
{
    [Tooltip("Where items are thrown from. Defaults to the main camera")]
    [SerializeField] Transform dropOrigin;
    [Tooltip("Used when the ItemData has no World Prefab. If empty, a small cube is created")]
    [SerializeField] GameObject defaultWorldPrefab;
    [SerializeField] float dropDistance = 0.8f;
    [SerializeField] float throwForce = 2.5f;
    [SerializeField] float upwardForce = 1f;
    [Tooltip("Keeps the item from spawning inside walls")]
    [SerializeField] LayerMask obstacleLayers = ~0;

    public GameObject DefaultWorldPrefab => defaultWorldPrefab;

    // Spawns the world version of the item in front of the player and gives it a small toss
    public void Drop(Item item)
    {
        Transform origin = dropOrigin != null ? dropOrigin : (Camera.main != null ? Camera.main.transform : transform);

        // Back to the default orientation, like a freshly picked up item
        if (item.isRotated)
        {
            item.Rotate();
        }

        GameObject prefab = item.ItemData.WorldPrefab != null ? item.ItemData.WorldPrefab : defaultWorldPrefab;
        GameObject worldObject = CreateWorldItem(item, prefab, FindDropPosition(origin), origin.rotation);
        Throw(worldObject, origin);
    }

    // Creates a pickable, physical world item. Also used to respawn discarded items when a scene loads
    public static GameObject CreateWorldItem(Item item, GameObject prefab, Vector3 position, Quaternion rotation)
    {
        GameObject worldObject;
        if (prefab != null)
        {
            worldObject = Instantiate(prefab, position, rotation);
        }
        else
        {
            // Fallback so discarding works before any prefab is assigned
            worldObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            worldObject.name = item.ItemData.ItemName;
            worldObject.transform.SetPositionAndRotation(position, rotation);
            worldObject.transform.localScale = Vector3.one * 0.3f;
        }

        TestItem pickup = worldObject.GetComponent<TestItem>();
        if (pickup == null)
        {
            pickup = worldObject.AddComponent<TestItem>();
        }
        // The same Item instance goes to the world, so quantity and state survive a later pickup
        pickup.Initialize(item);
        // Remembered per scene, so it is still there when the player comes back
        pickup.MarkAsDropped(prefab);

        Rigidbody body = worldObject.GetComponent<Rigidbody>();
        if (body == null)
        {
            body = worldObject.AddComponent<Rigidbody>();
        }
        body.isKinematic = false;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.linearDamping = 0.5f;
        body.angularDamping = 0.5f;
        return worldObject;
    }

    // In front of the view, or just before the first wall in that direction
    Vector3 FindDropPosition(Transform origin)
    {
        Vector3 forward = origin.forward;
        if (Physics.Raycast(origin.position, forward, out RaycastHit hit, dropDistance, obstacleLayers, QueryTriggerInteraction.Ignore))
        {
            return hit.point - forward * 0.25f;
        }
        return origin.position + forward * dropDistance;
    }

    // Small toss forward and up; it starts moving when the game resumes (inventory closed)
    void Throw(GameObject worldObject, Transform origin)
    {
        // The player's capsule would push or block the item right after the throw
        Collider itemCollider = worldObject.GetComponent<Collider>();
        CharacterController player = GetComponentInParent<CharacterController>();
        if (player == null)
        {
            player = FindFirstObjectByType<CharacterController>();
        }
        if (itemCollider != null && player != null)
        {
            Physics.IgnoreCollision(itemCollider, player);
        }

        Rigidbody body = worldObject.GetComponent<Rigidbody>();
        Vector3 flatForward = Vector3.ProjectOnPlane(origin.forward, Vector3.up).normalized;
        body.AddForce(flatForward * throwForce + Vector3.up * upwardForce, ForceMode.VelocityChange);
    }
}
