using UnityEngine;

public class TestItem : MonoBehaviour, IInteractable
{
    string itemName;
    int width;
    int height;

    public Sprite icon;
    public ItemData data;
    Item item;

    [SerializeField, Min(1)] int quantity = 1;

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
