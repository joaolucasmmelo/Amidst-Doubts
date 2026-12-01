using UnityEngine;

// A box the player stores items in (usually in a safe room). Every ItemBox opens the same storage
// (GameSession.ItemBox), so what goes in one can be taken out of any other, in any scene.
// Needs a collider so the PlayerInteractor's ray can hit it
public class ItemBox : MonoBehaviour, IInteractable, IInteractionPrompt
{
    [Header("Interaction prompt")]
    [Tooltip("Optional: where the prompt's arrowhead points. If empty, just above the top of the object")]
    [SerializeField] Transform promptPoint;
    [Tooltip("Height of the arrowhead above the top of the object, in meters (when Prompt Point is empty)")]
    [SerializeField] float promptHeight = 0.15f;

    InventoryUI inventoryUI;

    // Only the key, like doors and puzzles
    public string PromptLabel => null;
    public Vector3 PromptAnchor => promptPoint != null ? promptPoint.position : PromptAnchors.Above(this, promptHeight);
    public bool PromptVisible => !SaveMenu.IsOpen && (FindInventoryUI() == null || !inventoryUI.IsOpen);

    public void Interact()
    {
        if (SaveMenu.IsOpen || PauseMenu.IsPaused)
        {
            return;
        }
        InventoryUI ui = FindInventoryUI();
        if (ui == null)
        {
            Debug.LogWarning("ItemBox: no InventoryUI in the scene.", this);
            return;
        }
        ui.OpenForItemBox();
    }

    InventoryUI FindInventoryUI()
    {
        if (inventoryUI == null)
        {
            inventoryUI = FindFirstObjectByType<InventoryUI>();
        }
        return inventoryUI;
    }
}
