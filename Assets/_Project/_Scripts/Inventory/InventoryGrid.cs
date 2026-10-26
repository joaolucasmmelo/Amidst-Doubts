// Tracks which item occupies each cell of the inventory
public class InventoryGrid
{
    public int Width { get; }
    public int Height { get; }

    readonly Item[,] cells;

    // Creates an empty grid with the given number of columns and rows
    public InventoryGrid(int width, int height)
    {
        Width = width;
        Height = height;
        cells = new Item[width, height];
    }

    // Checks if the cell (x, y) is inside the grid bounds
    public bool IsInside(int x, int y)
    {
        return x >= 0 && y >= 0 && x < Width && y < Height;
    }

    // Checks if the cell (x, y) is inside the grid and not occupied
    public bool IsEmpty(int x, int y)
    {
        return IsInside(x, y) && cells[x, y] == null;
    }

    // Retrieves the item occupying the cell (x, y), or null if empty or out of bounds
    public Item GetItem(int x, int y)
    {
        return IsInside(x, y) ? cells[x, y] : null;
    }

    // Checks if an area of the given size starting at (startX, startY) is entirely free
    public bool CanPlace(int startX, int startY, int itemWidth, int itemHeight)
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

    // Occupies the cells covered by the item starting at (startX, startY), returning false if it does not fit
    public bool TryPlace(Item item, int startX, int startY)
    {
        if (!CanPlace(startX, startY, item.width, item.height))
        {
            return false;
        }

        for (int i = 0; i < item.width; i++)
        {
            for (int j = 0; j < item.height; j++)
            {
                cells[startX + i, startY + j] = item;
            }
        }
        return true;
    }

    // Frees every cell occupied by the item
    public void Remove(Item item)
    {
        for (int x = 0; x < Width; x++)
        {
            for (int y = 0; y < Height; y++)
            {
                if (cells[x, y] == item)
                {
                    cells[x, y] = null;
                }
            }
        }
    }

    // Finds the first free area that fits the given size, scanning column by column
    public bool TryFindFreeSpot(int itemWidth, int itemHeight, out int x, out int y)
    {
        for (x = 0; x < Width; x++)
        {
            for (y = 0; y < Height; y++)
            {
                if (CanPlace(x, y, itemWidth, itemHeight))
                {
                    return true;
                }
            }
        }
        x = -1;
        y = -1;
        return false;
    }
    
}
