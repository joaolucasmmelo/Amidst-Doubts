using UnityEngine;

// Disables gameplay behaviours (camera, controller, interactor...) while the inventory or the pause menu is open,
// and for good once the player dies
public class PauseBehavioursWhileMenuOpen : MonoBehaviour
{
    [SerializeField] InventoryUI inventoryUI;
    // The behaviours that should be paused while a menu is open
    [SerializeField] Behaviour[] behavioursToPause;

    bool inventoryOpen;
    bool paused;
    bool dead;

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
        PlayerHealth.PlayerDied += OnPlayerDied;
    }

    void OnDisable()
    {
        if (inventoryUI != null)
        {
            inventoryUI.OnOpenChanged -= OnInventoryChanged;
        }
        PauseMenu.PauseChanged -= OnPauseChanged;
        PlayerHealth.PlayerDied -= OnPlayerDied;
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

    void OnPlayerDied(PlayerHealth player)
    {
        dead = true;
        Apply();
    }

    // Behaviours stay disabled while any menu is open
    void Apply()
    {
        bool enable = !inventoryOpen && !paused && !dead;
        foreach (Behaviour behaviour in behavioursToPause)
        {
            if (behaviour != null)
            {
                behaviour.enabled = enable;
            }
        }
    }
}
