using UnityEngine;

// Object the player interacts with to save or load (e.g. a typewriter in a safe room).
// Needs a collider so the PlayerInteractor's ray can hit it
public class SavePoint : MonoBehaviour, IInteractable, IInteractionPrompt
{
    [Tooltip("Spent (1 unit) on every save, e.g. Ink for the diary. Empty = saving is free")]
    [SerializeField] ItemData requiredItem;

    [Header("Interaction prompt")]
    [Tooltip("Optional: where the prompt's arrowhead points. If empty, just above the top of the object")]
    [SerializeField] Transform promptPoint;
    [Tooltip("Height of the arrowhead above the top of the object, in meters (when Prompt Point is empty)")]
    [SerializeField] float promptHeight = 0.15f;

    // Only the key, like doors and puzzles
    public string PromptLabel => null;
    public Vector3 PromptAnchor => promptPoint != null ? promptPoint.position : PromptAnchors.Above(this, promptHeight);
    public bool PromptVisible => !SaveMenu.IsOpen;

    public void Interact()
    {
        if (SaveMenu.IsOpen || PauseMenu.IsPaused)
        {
            return;
        }
        InventoryUI inventoryUI = FindFirstObjectByType<InventoryUI>();
        if (inventoryUI != null && inventoryUI.IsOpen)
        {
            return;
        }
        // A diary on this object comes up to the camera and the menu is written on its pages
        SaveMenu.Open(requiredItem, GetComponent<DiaryPages>());
    }
}
