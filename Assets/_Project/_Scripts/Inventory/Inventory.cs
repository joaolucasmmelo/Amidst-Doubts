using System;
using System.Collections.Generic;
using UnityEngine;

// Owns the inventory data: which items the player has and where they are in the grid
public class Inventory : MonoBehaviour
{
    [SerializeField] int width = 6;
    [SerializeField] int height = 5;

    InventoryGrid grid;
    readonly List<Item> items = new List<Item>();
    public Item EquippedItem { get; private set; }

    public event Action<Item> EquippedChanged;

    public int Width => grid.Width;
    public int Height => grid.Height;
    public IReadOnlyList<Item> Items => items;

    // Creates the grid in Awake so it is ready before any UI reads it in Start
    void Awake()
    {
        grid = new InventoryGrid(width, height);
    }

    // Checks if the item fits at the grid coordinates (x, y)
    public bool CanPlace(Item item, int x, int y)
    {
        return grid.CanPlace(x, y, item.width, item.height);
    }

    // Places the item at (x, y), registering it in the inventory if it is new
    public bool TryPlace(Item item, int x, int y)
    {
        if (!grid.TryPlace(item, x, y))
        {
            return false;
        }

        item.gridX = x;
        item.gridY = y;

        if (!items.Contains(item))
        {
            items.Add(item);
        }
        return true;
    }

    // Places the item in the first free spot available
    public bool TryAdd(Item item)
    {
        if (!grid.TryFindFreeSpot(item.width, item.height, out int x, out int y))
        {
            return false;
        }
        return TryPlace(item, x, y);
    }
    // Finds a free spot for the item and returns its coordinates in (x, y)
    public bool TryFindFreeSpot(Item item, out int x, out int y)
    {
        return grid.TryFindFreeSpot(item.width, item.height, out x, out y);
    }
    // Frees the cells of the item while keeping it in the inventory (used while it is being moved)
    public void Remove(Item item)
    {
        if (item == EquippedItem)
        {
            SetEquipped(null);
        }
        grid.Remove(item);
        items.Remove(item);
    }
    // Removes the item from the inventory completely (grid and item list)
    public void RemoveFromGrid(Item item)
    {
        grid.Remove(item);
    }
    // Returns the item occupying the cell (x, y), or null if the cell is empty
    public Item GetItemAt(int x, int y)
    {
        return grid.GetItem(x, y);
    }
    // Sets the equipped item and invokes the EquippedChanged event if it has changed
    public void SetEquipped(Item item)
    {
        if (EquippedItem == item)
        {
            return;
        }
        EquippedItem = item;
        EquippedChanged?.Invoke(EquippedItem);
    }
    // Tries to merge the incoming item into existing stacks of the same item type, returning true if successful and false otherwise
    public bool TryMergeIntoStacks(Item incoming)
    {
        if (!incoming.ItemData.Stackable)
        {
            return false;
        }

        int space = 0;
        foreach (Item stack in items)
        {
            if (stack.ItemData == incoming.ItemData)
            {
                space += stack.FreeSpace;
            }
        }

        if (space < incoming.quantity)
        {
            return false;
        }

        int remaining = incoming.quantity;
        foreach (Item stack in items)
        {
            if (remaining == 0)
            {
                break;
            }
            if (stack.ItemData != incoming.ItemData)
            {
                continue;
            }

            int moved = Mathf.Min(stack.FreeSpace, remaining);
            stack.quantity += moved;
            remaining -= moved;
        }

        incoming.quantity = 0;
        return true;
    }
    // Finds a merge target for the given item at the specified grid coordinates (x, y). Returns the target item if found, or null if no suitable target exists.
    public Item FindMergeTarget(Item item, int x, int y)
    {
        Item target = GetItemAt(x, y);
        if (target == null || target == item)
        {
            return null;
        }
        if (!item.ItemData.Stackable || target.ItemData != item.ItemData)
        {
            return null;
        }
        return target.FreeSpace > 0 ? target : null;
    }
    // Merges the specified item into the target item, transferring as much quantity as possible. Returns the number of items moved from the source item to the target item.
    public int MergeInto(Item target, Item item)
    {
        int moved = Mathf.Min(target.FreeSpace, item.quantity);
        target.quantity += moved;
        item.quantity -= moved;
        return moved;
    }
    
}
