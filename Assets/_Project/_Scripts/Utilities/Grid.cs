using UnityEngine;
using CodeMonkey.Utils;

public class Grid
{
    int width;
    int height;
    Item[,] gridArray;

    float cellSize;
    TextMesh[,] debugTextArray;
    Vector3 originPosition;

    // Constructor to initialize the grid with specified dimensions, cell size, and origin position
    public Grid(int width, int height, float cellSize, Vector3 originPosition)
    {
        this.width = width;
        this.height = height;
        this.cellSize = cellSize;
        this.originPosition = originPosition;
        gridArray = new Item[width, height];
        debugTextArray = new TextMesh[width, height];

        for(int x = 0; x < gridArray.GetLength(0); x++)
        {
            for (int y = 0; y < gridArray.GetLength(1); y++)
            {
                debugTextArray[x, y] = UtilsClass.CreateWorldText("0", null, GetWorldPosition(x, y) + new Vector3(cellSize, cellSize) * 0.5f, 20, Color.white, TextAnchor.MiddleCenter);
                Debug.DrawLine(GetWorldPosition(x, y), GetWorldPosition(x, y + 1), Color.white, 100f);
                Debug.DrawLine(GetWorldPosition(x, y), GetWorldPosition(x + 1, y), Color.white, 100f);
            }
            Debug.DrawLine(GetWorldPosition(0, height), GetWorldPosition(width, height), Color.white, 100f);
            Debug.DrawLine(GetWorldPosition(width, 0), GetWorldPosition(width, height), Color.white, 100f);
        }
    }
    // Returns the world position of a grid cell based on its x and y indices
    Vector3 GetWorldPosition(int x, int y)
    {
        return new Vector3(x, y) * cellSize + originPosition;
    }
    // Converts a world position to grid coordinates (x, y) based on the cell size and origin position
    public void GetXY(Vector3 worldPosition, out int x, out int y)
    {
        x = Mathf.FloorToInt((worldPosition - originPosition).x / cellSize);
        y = Mathf.FloorToInt((worldPosition - originPosition).y / cellSize);
    }
    // Sets the value of a grid cell at the specified x and y indices, updating the debug text accordingly
    public void SetValue(int x, int y, Item value)
    {
        if (x >= 0 && y >= 0 && x < width && y < height)
        {
            gridArray[x, y] = value;
            debugTextArray[x, y].text = value != null ? "1" : "0";
        }
    }
    // Sets the value of a grid cell based on a world position, converting it to grid coordinates first
    public void SetValue(Vector3 worldPosition, Item value)
    {
        int x, y;
        GetXY(worldPosition, out x, out y);
        SetValue(x, y, value);
    }
    // Retrieves the value of a grid cell at the specified x and y indices, returning null if the indices are out of bounds
    public Item GetValue(int x, int y)
    {
        if (x >= 0 && y >= 0 && x < width && y < height)
        {
            return gridArray[x, y];
        }
        else
        {
            return null;
        }
    }
    // Retrieves the value of a grid cell based on a world position, converting it to grid coordinates first
    public Item GetValue(Vector3 worldPosition)
    {
        int x, y;
        GetXY(worldPosition, out x, out y);
        return GetValue(x, y);
    }
    // Checks if a grid cell at the specified x and y indices is empty (null), returning false if the indices are out of bounds
    public bool IsEmpty(int x, int y)
    {
        if(x < 0 || y < 0 || x >= width || y >= height)
        {
            return false;
        }
        else
        {
            return gridArray[x, y] == null;
        }
    }
    // Checks if an item can be placed at the specified starting grid coordinates (startX, startY) with the given width and height, ensuring all required cells are empty
    public bool CanPlaceItem(int startX, int startY, int itemWidth, int itemHeight)
    {
        for (int i = 0; i < itemWidth; i++)
        {
            for (int j = 0; j < itemHeight; j++)
            {
                if (!IsEmpty(startX + i, startY + j))
                {
                    return false;
                }
            }
        }
        return true;
    }
    // Places an item at the specified starting grid coordinates (startX, startY) if it can be placed, updating the grid cells accordingly
    public void PlaceItem(int startX, int startY, Item item)
    {
        if(!CanPlaceItem(startX, startY, item.width, item.height))
        {
            return;
        }

        for (int i = 0; i < item.width; i++)
        {
            for (int j = 0; j < item.height; j++)
            {
                SetValue(startX + i, startY + j, item);
            }
        }
    }
    // Removes an item from the grid by iterating through all grid cells and setting the value to null for any cell that contains the specified item
    public void RemoveItem(Item item)
    {
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                if (gridArray[x, y] == item)
                {
                    SetValue(x, y, null);
                }
            }
        }
    }
}
