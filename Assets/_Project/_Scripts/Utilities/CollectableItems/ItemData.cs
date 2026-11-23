using NUnit.Framework;
using UnityEngine;
using System.Collections.Generic;
using Unity.VisualScripting;
public enum ItemType
{
    Other,
    Weapon,
    Consumable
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
    [SerializeField] bool stackable;
    [SerializeField, Min(2)] int maxStack = 10;
    [SerializeField] GameObject inspectModel;

    public bool Stackable => stackable;

    public int MaxStack => stackable ? maxStack : 1;

    public ItemType Type => itemType;
    public string ItemName => itemName;
    public string Description => description;
    public Sprite Icon => icon;
    public int Width => width;
    public int Height => height;

    public ItemEffect UseEffect => useEffect;
    public GameObject InspectModel => inspectModel;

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
        actions.Add(ItemAction.Inspect);
        return actions;
    }
}
