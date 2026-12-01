using TMPro;
using UnityEngine;

// Look shared by the inventory pieces that are built at runtime (the item box list), so they match the
// styled prefab. Lives on the inventory canvas and is filled by Tools > Amidst Doubts > Menus > Style Inventory.
// Without it those pieces keep their plain default look
public class InventoryStyle : MonoBehaviour
{
    public TMP_FontAsset font;
    // Font material with a drop shadow, for small numbers drawn over icons
    public Material shadowedFontMaterial;
    public Sprite panelSprite;
    public Sprite slotSprite;
    public Sprite frameSprite;

    public Color textColor = new Color(0.88f, 0.85f, 0.8f, 1f);
    public Color dimTextColor = new Color(0.78f, 0.74f, 0.7f, 0.45f);
    public Color accentColor = new Color(0.62f, 0.08f, 0.07f, 1f);
    public Color selectionColor = new Color(0.85f, 0.1f, 0.08f, 1f);
}
