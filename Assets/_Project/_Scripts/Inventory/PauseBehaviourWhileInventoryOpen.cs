using UnityEngine;

public class PauseBehaviourWhileInventoryOpen : MonoBehaviour
{
    [SerializeField] InventoryUI inventoryUI;
    // The behaviours that should be paused when the inventory is open
    [SerializeField] Behaviour[] behavioursToPause;


    private void OnEnable()
    {
        inventoryUI.OnOpenChanged += Apply;
    }
    void OnDisable()
    {
        inventoryUI.OnOpenChanged -= Apply;
    }
    // Applies the pause state to the specified behaviours based on the inventory open state
    void Apply(bool inventoryOpen)
    {
        foreach(Behaviour behaviour in behavioursToPause)
        {
            behaviour.enabled = !inventoryOpen;
        }
    }
}
