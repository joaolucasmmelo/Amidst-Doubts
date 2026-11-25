using UnityEngine;

// Disables gameplay behaviours (camera, controller, interactor...) while the inventory or the pause menu is open
public class PauseBehavioursWhileMenuOpen : MonoBehaviour
{
    [SerializeField] InventoryUI inventoryUI;
    // The behaviours that should be paused while a menu is open
    [SerializeField] Behaviour[] behavioursToPause;

    bool inventoryOpen;
    bool paused;

    void Awake()
    {
        if (inventoryUI == null)
        {
            inventoryUI = FindFirstObjectByType<InventoryUI>(FindObjectsInactive.Include);
        }
    }

    void OnEnable()
    {
        if (inventoryUI != null)
        {
            inventoryUI.OnOpenChanged += OnInventoryChanged;
        }
        PauseMenu.PauseChanged += OnPauseChanged;
    }

    void OnDisable()
    {
        if (inventoryUI != null)
        {
            inventoryUI.OnOpenChanged -= OnInventoryChanged;
        }
        PauseMenu.PauseChanged -= OnPauseChanged;
    }

    void OnInventoryChanged(bool open)
    {
        inventoryOpen = open;
        Apply();
    }

    void OnPauseChanged(bool isPaused)
    {
        paused = isPaused;
        Apply();
    }

    // Behaviours stay disabled while any menu is open
    void Apply()
    {
        bool enable = !inventoryOpen && !paused;
        foreach (Behaviour behaviour in behavioursToPause)
        {
            if (behaviour != null)
            {
                behaviour.enabled = enable;
            }
        }
    }
}
