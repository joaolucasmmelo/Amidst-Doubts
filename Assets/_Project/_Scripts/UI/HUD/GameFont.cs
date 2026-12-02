using TMPro;
using UnityEngine;

// The game's font for texts created by code (world message, code screen). Taken from the inventory's
// control hints, like the AmmoHUD: font, material (outline/shadow) and the canvas channels SDF text needs
public static class GameFont
{
    public static void Apply(TMP_Text text)
    {
        InventoryUI inventory = Object.FindFirstObjectByType<InventoryUI>(FindObjectsInactive.Include);
        TextMeshProUGUI source = inventory != null ? inventory.ControlHintsText : null;
        if (source == null || text == null)
        {
            return;
        }
        text.font = source.font;
        text.fontSharedMaterial = source.fontSharedMaterial;

        Canvas canvas = text.canvas;
        if (canvas != null)
        {
            canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1
                | AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
        }
    }
}
