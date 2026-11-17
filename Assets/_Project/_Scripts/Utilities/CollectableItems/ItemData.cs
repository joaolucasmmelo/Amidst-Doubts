using NUnit.Framework;
using UnityEngine;
using System.Collections.Generic;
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

    public ItemType Type => itemType;
    public string ItemName => itemName;
    public string Description => description;
    public Sprite Icon => icon;
    public int Width => width;
    public int Height => height;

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
