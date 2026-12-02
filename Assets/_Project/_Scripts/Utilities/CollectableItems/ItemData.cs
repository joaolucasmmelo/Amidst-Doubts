using NUnit.Framework;
using UnityEngine;
using System.Collections.Generic;
using Unity.VisualScripting;
public enum ItemType
{
    Other,
    Weapon,
    Consumable,
    // Material whose purpose is to be combined with other items
    Craftable,
    // Ammunition used by a weapon when reloading
    Ammo
}
[CreateAssetMenu(fileName = "NewItem", menuName = "Inventory/ItemData")]
public class ItemData : ScriptableObject
{
    [SerializeField] ItemType itemType;
    [SerializeField] string itemName;
    [SerializeField, TextArea] string description;
    [SerializeField] Sprite icon;
    [SerializeField, Min(1)] int width = 1;
    [SerializeField, Min(1)] int height = 1;

    [SerializeField] ItemEffect useEffect;
    [Tooltip("Using it closes the inventory and plays the first-person drinking animation with the Inspect Model; the effect lands mid-sip")]
    [SerializeField] bool drinkOnUse;
    [SerializeField] bool stackable;
    [SerializeField, Min(2)] int maxStack = 10;
    [SerializeField] GameObject inspectModel;

    [Header("World")]
    [Tooltip("Spawned when the item is discarded. If empty, the ItemDropper's default prefab is used")]
    [SerializeField] GameObject worldPrefab;
    [Tooltip("Turn off for key items that must never leave the inventory")]
    [SerializeField] bool discardable = true;

    [Header("Combination")]
    // Recipes only need to be listed on one of the two items
    [SerializeField] List<ItemCombination> combinations = new List<ItemCombination>();

    [Header("Save")]
    [Tooltip("Generated automatically (the asset's GUID). Save files store items by this id")]
    [SerializeField] string id;

    public string Id => id;
    public bool Stackable => stackable;

    public int MaxStack => stackable ? maxStack : 1;

    public ItemType Type => itemType;
    // In the current language (see Loc)
    public string ItemName => Loc.T(itemName);
    public string Description => Loc.T(description);
    public Sprite Icon => icon;
    public int Width => width;
    public int Height => height;

    public ItemEffect UseEffect => useEffect;
    public bool DrinkOnUse => drinkOnUse;
    // Keys (BrassKey, IronKey, PadlockKey...) stay in the inventory after opening their lock
    public bool IsKey => name.EndsWith("Key");
    public GameObject InspectModel => inspectModel;
    public GameObject WorldPrefab => worldPrefab;
    public bool Discardable => discardable;

    public List<ItemAction> GetActions()
    {
        var actions = new List<ItemAction>();
        actions.Add(ItemAction.Move);
        if (Type == ItemType.Weapon)
        {
            actions.Add(ItemAction.Equip);
        }
        if (Type == ItemType.Consumable)
        {
            actions.Add(ItemAction.Use);
        }
        // Always available: items without a recipe just show the "can't be combined" message
        actions.Add(ItemAction.Combine);
        actions.Add(ItemAction.Inspect);
        // Last, so the destructive option is never the one selected by default
        if (discardable)
        {
            actions.Add(ItemAction.Discard);
        }
        return actions;
    }

    // Looks for a recipe between the two items, checking the recipes of both
    public static bool TryGetCombination(ItemData a, ItemData b, out ItemCombination combination)
    {
        combination = a.FindCombination(b) ?? b.FindCombination(a);
        return combination != null;
    }

#if UNITY_EDITOR
    // Keeps the id equal to the asset's GUID: a duplicated asset gets a new GUID, so a new id
    void OnValidate()
    {
        string path = UnityEditor.AssetDatabase.GetAssetPath(this);
        if (!string.IsNullOrEmpty(path) && EditorAssignId(UnityEditor.AssetDatabase.AssetPathToGUID(path)))
        {
            UnityEditor.EditorUtility.SetDirty(this);
        }
    }

    // Returns true when the id changed (the caller marks the asset dirty)
    public bool EditorAssignId(string guid)
    {
        if (string.IsNullOrEmpty(guid) || id == guid)
        {
            return false;
        }
        id = guid;
        return true;
    }
#endif

    ItemCombination FindCombination(ItemData other)
    {
        foreach (ItemCombination entry in combinations)
        {
            if (entry.With == other && entry.Result != null)
            {
                return entry;
            }
        }
        return null;
    }
}
