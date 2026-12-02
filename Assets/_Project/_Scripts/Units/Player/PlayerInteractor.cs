using UnityEngine;
using UnityEngine.InputSystem;

// Interface for objects that can be interacted with by the player
interface IInteractable
{
    public void Interact();
}

public class PlayerInteractor : MonoBehaviour
{
    public Transform interactorSource;
    public float interactRange;
    public InputActionReference interactAction;

    [Tooltip("Optional: found in the scene, or created, if left empty")]
    [SerializeField] InteractionPromptUI prompt;

    PlayerGrab grab;
    IInteractable currentTarget;
    Component currentTargetComponent;

    void Start()
    {
        if (prompt == null)
        {
            prompt = FindFirstObjectByType<InteractionPromptUI>();
        }
        if (prompt == null)
        {
            prompt = new GameObject("InteractionPrompt").AddComponent<InteractionPromptUI>();
        }
    }

    void OnEnable()
    {
        if (interactAction != null) interactAction.action.Enable();
    }
    void OnDisable()
    {
        if (interactAction != null) interactAction.action.Disable();
        SetTarget(null);
    }


    void Update()
    {
        // Held by an enemy: Interact is the escape button, not doors
        if (grab == null)
        {
            grab = GetComponentInParent<PlayerGrab>();
        }
        if (grab != null && grab.IsGrabbed)
        {
            SetTarget(null);
            return;
        }

        // Looked up every frame, so the prompt shows what the press would interact with
        SetTarget(FindTarget());

        // No interacting from behind a menu (the save screen keeps the interactor running)
        if (PauseMenu.BlocksInput || SaveMenu.BlocksInput || ModalScreens.BlocksInput)
        {
            return;
        }
        if (currentTarget != null && interactAction != null && interactAction.action.WasPressedThisFrame())
        {
            currentTarget.Interact();
        }
    }

    // The interactable in front of the interactor source, within range
    IInteractable FindTarget()
    {
        // Create a ray from the interactor source position in the forward direction
        Ray r = new Ray(interactorSource.position, interactorSource.forward);
        // Perform a raycast to check for interactable objects within the specified range
        // Triggers are ignored: they are invisible areas (a door's detection zone, enemy hitboxes) that
        // would otherwise catch the ray before the object being looked at. Doors are still hit through their leaf
        if (Physics.Raycast(r, out RaycastHit hitInfo, interactRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            // Searches parents too, so child colliders (e.g. a door leaf) reach the interactable on the root
            return hitInfo.collider.GetComponentInParent<IInteractable>();
        }
        return null;
    }

    // Updates the prompt only when the aimed object changes (or the old one was destroyed)
    void SetTarget(IInteractable target)
    {
        bool destroyed = currentTarget != null && currentTargetComponent == null;
        if (target == currentTarget && !destroyed)
        {
            return;
        }
        currentTarget = target;
        currentTargetComponent = target as Component;

        if (prompt == null)
        {
            return;
        }
        // Only interactables that describe a prompt show one (items, doors, puzzles)
        string key = interactAction != null ? InventoryUI.GetKeyLabel(interactAction.action) : "E";
        prompt.Show(target as IInteractionPrompt, key);
    }
}
