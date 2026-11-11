using UnityEngine;

[CreateAssetMenu(fileName = "NewItem", menuName = "Inventory/ItemData")]
public class ItemData : ScriptableObject
{
    [SerializeField] string itemName;
    [SerializeField, TextArea] string description;
    [SerializeField] Sprite icon;
    [SerializeField, Min(1)] int width = 1;
    [SerializeField, Min(1)] int height = 1;

    public string ItemName => itemName;
    public string Description => description;
    public Sprite Icon => icon;
    public int Width => width;
    public int Height => height;
}
