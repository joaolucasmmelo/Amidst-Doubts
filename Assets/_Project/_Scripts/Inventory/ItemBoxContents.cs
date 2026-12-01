using System.Collections.Generic;
using UnityEngine;

// One line of the item box: every unit of the same item is kept together, whatever its stack size
public class ItemBoxEntry
{
    public ItemData data;
    public int quantity;
}

// What is stored in the item box. There is only one, shared by every ItemBox in every scene
// (it lives in GameSession), so an item stored in one safe room can be taken out in any other.
// No capacity limit
public class ItemBoxContents
{
    readonly List<ItemBoxEntry> entries = new List<ItemBoxEntry>();

    // In the order the items were first stored
    public IReadOnlyList<ItemBoxEntry> Entries => entries;

    public void Add(ItemData data, int quantity)
    {
        if (data == null || quantity <= 0)
        {
            return;
        }
        int index = IndexOf(data);
        if (index >= 0)
        {
            entries[index].quantity += quantity;
        }
        else
        {
            entries.Add(new ItemBoxEntry { data = data, quantity = quantity });
        }
    }

    // Takes up to 'quantity' units out of the box; the line disappears when it runs out.
    // Returns how many units were actually taken
    public int Remove(ItemData data, int quantity)
    {
        int index = IndexOf(data);
        if (index < 0 || quantity <= 0)
        {
            return 0;
        }
        ItemBoxEntry entry = entries[index];
        int taken = Mathf.Min(entry.quantity, quantity);
        entry.quantity -= taken;
        if (entry.quantity <= 0)
        {
            entries.RemoveAt(index);
        }
        return taken;
    }

    public int IndexOf(ItemData data)
    {
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].data == data)
            {
                return i;
            }
        }
        return -1;
    }

    public void Clear()
    {
        entries.Clear();
    }
}
