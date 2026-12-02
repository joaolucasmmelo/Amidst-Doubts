using UnityEngine;

// Item lying in the world: shows the pickup prompt and starts the pickup into the inventory.
// Items placed in the scene have a UniqueId, so once picked up they don't come back with the scene
[RequireComponent(typeof(UniqueId))]
public class TestItem : MonoBehaviour, IInteractable, IInteractionPrompt
{
    public Sprite icon;
    public ItemData data;
    Item item;

    [SerializeField, Min(1)] int quantity = 1;
    [Tooltip("Height of the prompt's arrowhead above the top of the object, in meters")]
    [SerializeField] float promptHeight = 0.15f;

    // Set for items the player discarded: they are created at runtime and saved by position instead of id
    bool dropped;
    GameObject sourcePrefab;
    // "SceneName/id", null for items without an id (created at runtime)
    string saveKey;
    // Removed on load because it was already picked up: nothing to save when it is destroyed
    bool alreadyCollected;

    // Runs before the item can be seen or interacted with: an item already picked up in this session
    // disappears, and a stack the player only took part of comes back with what was left
    void Awake()
    {
        saveKey = UniqueId.KeyOf(this);
        if (GameSession.IsItemCollected(saveKey))
        {
            alreadyCollected = true;
            gameObject.SetActive(false);
            Destroy(gameObject);
            return;
        }
        if (GameSession.TryGetRemainingQuantity(saveKey, out int remaining))
        {
            quantity = remaining;
        }
    }

#if UNITY_EDITOR
    // Adds the UniqueId to items that were placed in the scenes before it existed
    void OnValidate()
    {
        UniqueId.EnsureOn(this);
    }
#endif

    // Items placed in the scene rest on whatever is under them (floor, table, shelf): some ended up floating a
    // little after their models changed. Discarded items have physics and land by themselves
    void Start()
    {
        if (!dropped && GetComponent<Rigidbody>() == null)
        {
            FitColliderToModel();
            SettleOnSurface();
        }
    }

    // Smallest side of the interaction box: a key lying flat is only millimeters thick
    const float MinColliderSide = 0.05f;

    // The interaction box wraps what is drawn. Keys placed over old test boxes kept the box's 1 m cube: standing
    // close put the camera inside it, where rays don't hit it, so the prompt only showed from a step back
    void FitColliderToModel()
    {
        BoxCollider box = GetComponent<BoxCollider>();
        if (box == null)
        {
            return;
        }
        bool any = false;
        Vector3 min = Vector3.zero, max = Vector3.zero;
        foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>())
        {
            Renderer renderer = filter.GetComponent<Renderer>();
            if (filter.sharedMesh == null || renderer == null || !renderer.enabled)
            {
                continue;
            }
            Bounds local = filter.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = local.center + Vector3.Scale(local.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 point = transform.InverseTransformPoint(filter.transform.TransformPoint(corner));
                if (!any)
                {
                    min = max = point;
                    any = true;
                }
                min = Vector3.Min(min, point);
                max = Vector3.Max(max, point);
            }
        }
        if (!any)
        {
            return;
        }
        Vector3 scale = transform.lossyScale;
        Vector3 size = max - min;
        for (int axis = 0; axis < 3; axis++)
        {
            float minLocal = MinColliderSide / Mathf.Max(Mathf.Abs(scale[axis]), 0.0001f);
            size[axis] = Mathf.Max(size[axis], minLocal);
        }
        box.center = (min + max) * 0.5f;
        box.size = size;
    }

    const float MaxSettleDrop = 1.5f;

    void SettleOnSurface()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            return;
        }
        Bounds bounds = renderers[0].bounds;
        foreach (Renderer renderer in renderers)
        {
            bounds.Encapsulate(renderer.bounds);
        }
        // From a little inside the item's bottom, straight down, skipping its own colliders
        Vector3 origin = new Vector3(bounds.center.x, bounds.min.y + 0.02f, bounds.center.z);
        // Its bottom already inside something (a floor collider thicker than the floor drawn): it's resting,
        // and a ray from in there would miss that surface and fall to the floor below
        foreach (Collider overlap in Physics.OverlapSphere(origin, 0.01f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (!overlap.transform.IsChildOf(transform))
            {
                return;
            }
        }
        RaycastHit[] found = Physics.RaycastAll(origin, Vector3.down, MaxSettleDrop + 0.02f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float best = float.PositiveInfinity;
        foreach (RaycastHit hit in found)
        {
            if (hit.collider.transform.IsChildOf(transform) || hit.collider.GetComponentInParent<TestItem>() != null)
            {
                continue;
            }
            best = Mathf.Min(best, hit.distance);
        }
        if (float.IsPositiveInfinity(best))
        {
            return;
        }
        float drop = best - 0.02f;
        // Already resting (or slightly sunk): left as placed
        if (drop > 0.005f)
        {
            transform.position += Vector3.down * drop;
        }
    }

    public void MarkAsDropped(GameObject prefab)
    {
        dropped = true;
        sourcePrefab = prefab;
        // A discarded copy is never the original scene item, even if its prefab had an id
        saveKey = null;
    }

    // An item is only destroyed during play when it is picked up (every pickup path in InventoryUI ends
    // with Destroy), so that is where it is marked as collected. When the scene unloads instead:
    // a discarded item is saved with its position, and a scene item keeps the units left in it
    void OnDestroy()
    {
        if (alreadyCollected || data == null)
        {
            return;
        }
        bool unloading = GameSession.IsSceneUnloading(gameObject);
        // Leaving the scene to load a save (the file already says what is on the floor) or to start over
        if (unloading && GameSession.DiscardsLeavingScene)
        {
            return;
        }
        if (dropped)
        {
            if (unloading)
            {
                RecordDrop();
            }
            return;
        }
        if (saveKey == null)
        {
            return;
        }
        if (!unloading)
        {
            GameSession.MarkItemCollected(saveKey);
        }
        else if (item != null)
        {
            GameSession.SetRemainingQuantity(saveKey, item.quantity);
        }
    }

    void RecordDrop()
    {
        GameSession.RecordDrop(gameObject.scene.name, CreateDropSave());
    }

    DroppedItemSave CreateDropSave()
    {
        return new DroppedItemSave
        {
            data = data,
            quantity = item != null ? item.quantity : quantity,
            prefab = sourcePrefab,
            position = transform.position,
            rotation = transform.rotation
        };
    }

    // Saving to a file while the scene runs: the same thing this item would save when the scene unloads
    public void WriteLiveState(SaveFile file)
    {
        if (alreadyCollected || data == null)
        {
            return;
        }
        if (dropped)
        {
            GameSession.AddDrop(file, gameObject.scene.name, CreateDropSave());
        }
        else if (saveKey != null && item != null)
        {
            file.SetRemainingQuantity(saveKey, item.quantity);
        }
    }

    // Name, plus the amount for stacks of more than one (e.g. "Pistol Ammo x18")
    public string PromptLabel
    {
        get
        {
            if (data == null)
            {
                return name;
            }
            int amount = item != null ? item.quantity : quantity;
            return amount > 1 ? $"{data.ItemName} x{amount}" : data.ItemName;
        }
    }

    // Just above the visible top of the object, recalculated every frame because dropped items roll
    public Vector3 PromptAnchor => PromptAnchors.Above(this, promptHeight);

    // Used when an item is discarded from the inventory: keeps the same Item instance (and its quantity)
    public void Initialize(Item existing)
    {
        item = existing;
        data = existing.ItemData;
        quantity = existing.quantity;
    }

    // Implements the Interact method from the IInteractable interface, allowing the player to pick up the item and add it to their inventory
    public void Interact()
    {
        InventoryUI inventoryUI = FindFirstObjectByType<InventoryUI>();
        if (inventoryUI.IsOpen) return;
        item ??= new Item(data, quantity);
        inventoryUI.BeginItemPickup(item, gameObject);
    }
}
