using UnityEngine;
using UnityEngine.UI;

// Hides HUD graphics (the crosshair) while the inventory, the pause menu, the save menu, a note or the game over screen is up.
// Only the graphics are turned off, so this component keeps running and shows them again afterwards
public class HideDuringMenus : MonoBehaviour
{
    Graphic[] graphics;
    InventoryUI inventoryUI;
    bool hidden;
    bool searched;

    void Awake()
    {
        graphics = GetComponentsInChildren<Graphic>(true);
    }

    void Update()
    {
        // Scenes without an inventory: looks again about once a second instead of every frame
        if (inventoryUI == null && (!searched || Time.frameCount % 60 == 0))
        {
            searched = true;
            inventoryUI = FindFirstObjectByType<InventoryUI>(FindObjectsInactive.Include);
        }
        bool hide = PauseMenu.IsPaused || SaveMenu.IsOpen || NoteReader.IsOpen || PickupNotice.IsOpen || PlayerHealth.PlayerIsDead || (inventoryUI != null && inventoryUI.IsOpen);
        if (hide == hidden)
        {
            return;
        }
        hidden = hide;
        foreach (Graphic graphic in graphics)
        {
            if (graphic != null)
            {
                graphic.enabled = !hide;
            }
        }
    }
}
