using UnityEngine;

public class TestItem : MonoBehaviour, IInteractable
{
    public string itemName;
    public int width;
    public int height;

    public Sprite icon;

    // Implements the Interact method from the IInteractable interface, allowing the player to pick up the item and add it to their inventory
    public void Interact()
    {
        InventoryUI inventoryUI = FindFirstObjectByType<InventoryUI>();
        if (inventoryUI.IsOpen) return;
        Item item = new Item(itemName, width, height, icon);
        inventoryUI.BeginItemPickup(item, gameObject);
    }
}
