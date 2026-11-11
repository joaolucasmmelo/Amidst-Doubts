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

    public ItemData ItemData { get; }

    // Constructor to initialize the item with its name, dimensions, and icon
    public Item(ItemData data)
    {
        ItemData = data;
        width = data.Width;
        height = data.Height;
    }

    public void Rotate()
    {
        (width, height) = (height, width);
        isRotated = !isRotated;
    }
}
