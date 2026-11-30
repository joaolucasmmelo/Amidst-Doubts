using UnityEngine;

// Hides a piece of the inventory UI (mood overlay, health monitor...) while the inventory is in puzzle mode,
// where the puzzle object must stay visible behind the grid
[RequireComponent(typeof(CanvasGroup))]
public class HideInPuzzleMode : MonoBehaviour
{
    CanvasGroup group;
    InventoryUI inventoryUI;

    void Awake()
    {
        group = GetComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        inventoryUI = GetComponentInParent<InventoryUI>(true);
    }

    void Update()
    {
        group.alpha = inventoryUI != null && inventoryUI.InPuzzleMode ? 0f : 1f;
    }
}
