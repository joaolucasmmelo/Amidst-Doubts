using UnityEngine;

// Item lying in the world: shows the pickup prompt and starts the pickup into the inventory
public class TestItem : MonoBehaviour, IInteractable, IInteractionPrompt
{
    public Sprite icon;
    public ItemData data;
    Item item;

    [SerializeField, Min(1)] int quantity = 1;
    [Tooltip("Height of the prompt's arrowhead above the top of the object, in meters")]
    [SerializeField] float promptHeight = 0.15f;

    // Set for items the player discarded; only those are remembered between scenes for now
    bool dropped;
    GameObject sourcePrefab;

    public void MarkAsDropped(GameObject prefab)
    {
        dropped = true;
        sourcePrefab = prefab;
    }

    // When the scene unloads with this discarded item still on the floor, it is saved for that scene.
    // Being picked up also destroys it, but then the scene is still loaded and nothing is saved
    void OnDestroy()
    {
        if (!dropped || data == null || !GameSession.IsSceneUnloading(gameObject))
        {
            return;
        }
        GameSession.RecordDrop(gameObject.scene.name, new DroppedItemSave
        {
            data = data,
            quantity = item != null ? item.quantity : quantity,
            prefab = sourcePrefab,
            position = transform.position,
            rotation = transform.rotation
        });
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
    public Vector3 PromptAnchor
    {
        get
        {
            Bounds bounds;
            Renderer visual = GetComponentInChildren<Renderer>();
            Collider body = GetComponentInChildren<Collider>();
            if (visual != null)
            {
                bounds = visual.bounds;
            }
            else if (body != null)
            {
                bounds = body.bounds;
            }
            else
            {
                return transform.position + Vector3.up * promptHeight;
            }
            return new Vector3(bounds.center.x, bounds.max.y + promptHeight, bounds.center.z);
        }
    }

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
