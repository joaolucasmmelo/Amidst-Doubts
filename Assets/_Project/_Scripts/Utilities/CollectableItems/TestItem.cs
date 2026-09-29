using UnityEngine;

public class TestItem : MonoBehaviour, IInteractable
{
    public string itemName;
    public int width;
    public int height;

    public Sprite icon;
    
    public void Interact()
    {
        Item item = new Item(itemName, width, height, icon);
        PlayerInventory inventory = FindFirstObjectByType<PlayerInventory>();
        if (inventory.AddItem(item))
        {
            Destroy(gameObject);
        }
        
    }
}
