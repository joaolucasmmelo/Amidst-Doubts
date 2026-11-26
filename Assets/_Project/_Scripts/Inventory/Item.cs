using UnityEngine;

public class Item
{
    public string itemName;
    public int width;
    public int height;

    public Sprite icon;

    public int gridX;
    public int gridY;

    public bool isRotated;

    public int quantity;

    public int FreeSpace => ItemData.MaxStack - quantity;

    public ItemData ItemData { get; }

    // Constructor to initialize the item with its name, dimensions, and icon
    public Item(ItemData data, int quantity = 1)
    {
        ItemData = data;
        width = data.Width;
        height = data.Height;

        this.quantity = Mathf.Clamp(quantity, 1, ItemData.MaxStack);
    }

    public void Rotate()
    {
        (width, height) = (height, width);
        isRotated = !isRotated;
    }
}
