using UnityEngine;

public class TestItem : MonoBehaviour, IInteractable
{
    string itemName;
    int width;
    int height;

    public Sprite icon;
    public ItemData data;

    // Implements the Interact method from the IInteractable interface, allowing the player to pick up the item and add it to their inventory
    public void Interact()
    {
        InventoryUI inventoryUI = FindFirstObjectByType<InventoryUI>();
        if (inventoryUI.IsOpen) return;
        inventoryUI.BeginItemPickup(new Item(data), gameObject);
    }
}
