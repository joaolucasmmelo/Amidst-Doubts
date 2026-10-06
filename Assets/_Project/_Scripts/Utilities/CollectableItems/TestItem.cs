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
        // Create a new Item instance with the specified properties
        Item item = new Item(itemName, width, height, icon);
        PlayerInventory inventory = FindFirstObjectByType<PlayerInventory>();
        if (inventory.AddItem(item))
        {
            Destroy(gameObject);
        }
        
    }
}
