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

    // Spawns the world version of the item in front of the player and gives it a small toss
    public void Drop(Item item)
    {
        Transform origin = dropOrigin != null ? dropOrigin : (Camera.main != null ? Camera.main.transform : transform);

        // Back to the default orientation, like a freshly picked up item
        if (item.isRotated)
        {
            item.Rotate();
        }

        GameObject worldObject = SpawnWorldObject(item.ItemData, FindDropPosition(origin), origin.rotation);

        TestItem pickup = worldObject.GetComponent<TestItem>();
        if (pickup == null)
        {
            pickup = worldObject.AddComponent<TestItem>();
        }
        // The same Item instance goes to the world, so quantity and state survive a later pickup
        pickup.Initialize(item);

        Throw(worldObject, origin);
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

    GameObject SpawnWorldObject(ItemData data, Vector3 position, Quaternion rotation)
    {
        GameObject prefab = data.WorldPrefab != null ? data.WorldPrefab : defaultWorldPrefab;
        if (prefab != null)
        {
            return Instantiate(prefab, position, rotation);
        }

        // Fallback so discarding works before any prefab is assigned
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = data.ItemName;
        cube.transform.SetPositionAndRotation(position, rotation);
        cube.transform.localScale = Vector3.one * 0.3f;
        return cube;
    }

    // Adds physics so the item falls and rolls; it starts moving when the game resumes (inventory closed)
    void Throw(GameObject worldObject, Transform origin)
    {
        Rigidbody body = worldObject.GetComponent<Rigidbody>();
        if (body == null)
        {
            body = worldObject.AddComponent<Rigidbody>();
        }
        body.isKinematic = false;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.linearDamping = 0.5f;
        body.angularDamping = 0.5f;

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

        Vector3 flatForward = Vector3.ProjectOnPlane(origin.forward, Vector3.up).normalized;
        body.AddForce(flatForward * throwForce + Vector3.up * upwardForce, ForceMode.VelocityChange);
    }
}
