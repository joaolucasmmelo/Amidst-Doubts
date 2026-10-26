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

    // Constructor to initialize the item with its name, dimensions, and icon
    public Item(string itemName, int width, int height, Sprite icon)
    {
        this.itemName = itemName;
        this.width = width;
        this.height = height;
        this.icon = icon;
    }

    public void Rotate()
    {
        (width, height) = (height, width);
        isRotated = !isRotated;
    }
}
