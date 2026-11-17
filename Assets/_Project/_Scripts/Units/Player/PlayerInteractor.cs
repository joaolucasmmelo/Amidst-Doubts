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

    void Start()
    {
        
    }

    void OnEnable()
    {
        if (interactAction != null) interactAction.action.Enable();
    }
    void OnDisable()
    {
        if (interactAction != null) interactAction.action.Disable();
    }


    void Update()
    {
        if (interactAction != null && interactAction.action.WasPressedThisFrame())
        {
            // Create a ray from the interactor source position in the forward direction
            Ray r = new Ray(interactorSource.position, interactorSource.forward);
            // Perform a raycast to check for interactable objects within the specified range
            if (Physics.Raycast(r, out RaycastHit hitInfo, interactRange))
            {
                // Check if the hit object has a component that implements IInteractable
                // Searches parents too, so child colliders (e.g. a door leaf) reach the interactable on the root
                IInteractable interactObject = hitInfo.collider.GetComponentInParent<IInteractable>();
                if (interactObject != null)
                {
                    // Call the Interact method on the interactable object
                    interactObject.Interact();
                }
            }
        }
    }
}
