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

    // How far behind the first surface hit an interactable still counts. Wall and floor colliders are often
    // thicker than what is drawn, so a painting on a wall or a box on the floor sits partly inside them:
    // a single ray stopped at the wall and only grazing angles reached the object
    const float BuriedTolerance = 0.2f;
    // Second, wider look for small things (a box of bullets on the floor), closer than the full range
    const float AimAssistRadius = 0.1f;
    const float AimAssistRange = 3f;

    static readonly RaycastHit[] hits = new RaycastHit[32];

    // The interactable in front of the interactor source, within range
    IInteractable FindTarget()
    {
        // Triggers are ignored: they are invisible areas (a door's detection zone, enemy hitboxes) that
        // would otherwise catch the ray before the object being looked at. Doors are still hit through their leaf
        Ray ray = new Ray(interactorSource.position, interactorSource.forward);
        int count = Physics.RaycastNonAlloc(ray, hits, interactRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        IInteractable target = Closest(count, out float firstSurface);
        if (target != null)
        {
            return target;
        }

        // Nothing right under the crosshair: a thin ray easily slips past small items
        float range = Mathf.Min(AimAssistRange, interactRange);
        count = Physics.SphereCastNonAlloc(ray, AimAssistRadius, hits, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        target = Closest(count, out _);
        // Never through a wall: what the sphere found can't be far behind what the ray hit
        if (target != null && (firstSurface == float.PositiveInfinity || targetDistance <= firstSurface + BuriedTolerance))
        {
            return target;
        }
        return null;
    }

    // Distance to the interactable the last Closest call found
    float targetDistance;

    // Interactable among the hits that isn't more than BuriedTolerance behind the first surface hit
    IInteractable Closest(int count, out float firstSurface)
    {
        firstSurface = float.PositiveInfinity;
        System.Array.Sort(hits, 0, count, HitDistance.Instance);
        Transform self = transform.root;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = hits[i];
            // The player's own body, and shapes the cast started inside of
            if (hit.collider.transform.root == self || hit.distance <= 0f)
            {
                continue;
            }
            if (firstSurface == float.PositiveInfinity)
            {
                firstSurface = hit.distance;
            }
            if (hit.distance > firstSurface + BuriedTolerance)
            {
                break;
            }
            // Searches parents too, so child colliders (e.g. a door leaf) reach the interactable on the root
            IInteractable interactable = hit.collider.GetComponentInParent<IInteractable>();
            if (interactable != null)
            {
                targetDistance = hit.distance;
                return interactable;
            }
        }
        return null;
    }

    sealed class HitDistance : System.Collections.Generic.IComparer<RaycastHit>
    {
        public static readonly HitDistance Instance = new HitDistance();
        public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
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
