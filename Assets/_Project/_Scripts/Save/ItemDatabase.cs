using System.Collections.Generic;
using UnityEngine;

// Every ItemData of the project, so a save file can turn an item id back into the asset.
// Lives at Resources/ItemDatabase and is filled automatically by the editor (ItemDatabaseBuilder)
// before entering Play mode and before a build, so it never needs to be edited by hand
public class ItemDatabase : ScriptableObject
{
    public const string ResourcePath = "ItemDatabase";

    [SerializeField] List<ItemData> items = new List<ItemData>();

    static ItemDatabase instance;
    Dictionary<string, ItemData> byId;

    public static ItemDatabase Instance
    {
        get
        {
            if (instance == null)
            {
                instance = Resources.Load<ItemDatabase>(ResourcePath);
                if (instance == null)
                {
                    Debug.LogError($"ItemDatabase not found at Resources/{ResourcePath}. Use Tools > Save > Refresh Item Database.");
                }
            }
            return instance;
        }
    }

    public IReadOnlyList<ItemData> Items => items;

    // The item with this id, or null (e.g. an item deleted after the save was made)
    public ItemData Find(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }
        if (byId == null)
        {
            byId = new Dictionary<string, ItemData>();
            foreach (ItemData item in items)
            {
                if (item != null && !string.IsNullOrEmpty(item.Id))
                {
                    byId[item.Id] = item;
                }
            }
        }
        return byId.TryGetValue(id, out ItemData found) ? found : null;
    }

    void OnEnable()
    {
        byId = null;
    }

#if UNITY_EDITOR
    // Returns true when the list changed
    public bool SetItems(List<ItemData> newItems)
    {
        bool same = newItems.Count == items.Count;
        for (int i = 0; same && i < items.Count; i++)
        {
            same = items[i] == newItems[i];
        }
        if (same)
        {
            return false;
        }
        items = newItems;
        byId = null;
        return true;
    }
#endif
}
