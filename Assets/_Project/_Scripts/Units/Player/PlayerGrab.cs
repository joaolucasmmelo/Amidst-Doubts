using UnityEngine;
using UnityEngine.InputSystem;

// Being held by an enemy (RE2-style grab): walking, running, shooting, reloading (a reload going on is cut),
// interacting and the inventory are locked, the body is
// pulled in front of the enemy and the view turns to its face. One press of Interact breaks free
// (BrokeFree); the enemy reads it and lets go, otherwise it holds until its bite animation ends.
// The enemy adds this component at runtime if the player prefab lacks it
[RequireComponent(typeof(PlayerController))]
public class PlayerGrab : MonoBehaviour
{
    const string EscapeActionName = "Interact";
    // How fast the body is pulled to the hold point, and how long the release push lasts
    const float PullSpeed = 6f;
    const float PushTime = 0.2f;

    PlayerController controller;
    CharacterController body;
    PlayerCamera playerCamera;
    InputAction escapeAction;

    // Held stays true until a release, so a holder destroyed mid-grab is noticed and let go
    bool held;
    Object holder;
    Transform holderTransform;
    Transform face;
    float holdDistance;
    Vector3 push;
    float pushLeft;

    public bool IsGrabbed => held;
    // Goes up by one on every new hold, so others can tell two grabs apart (PlayerHealth: one life per grab)
    public int GrabCount { get; private set; }
    // Someone is holding the player right now (for things that don't have the PlayerGrab at hand, like menus)
    public static bool PlayerHeld { get; private set; }
    // Interact was pressed during this hold; the holder lets go
    public bool BrokeFree { get; private set; }

    void Awake()
    {
        controller = GetComponent<PlayerController>();
        body = GetComponent<CharacterController>();
        playerCamera = GetComponentInChildren<PlayerCamera>();
        if (playerCamera == null)
        {
            playerCamera = FindFirstObjectByType<PlayerCamera>();
        }
        PlayerInput input = GetComponent<PlayerInput>();
        escapeAction = input != null && input.actions != null ? input.actions.FindAction(EscapeActionName) : null;
    }

    // Starts a hold. Fails if someone is already holding the player
    public bool TryGrab(Object by, Transform byTransform, Transform byFace, float distance)
    {
        if (IsGrabbed || by == null || byTransform == null)
        {
            return false;
        }
        held = true;
        GrabCount++;
        PlayerHeld = true;
        holder = by;
        holderTransform = byTransform;
        face = byFace != null ? byFace : byTransform;
        holdDistance = distance;
        BrokeFree = false;
        controller.MovementLocked = true;
        if (playerCamera != null)
        {
            playerCamera.SetLookOverride(face);
        }
        return true;
    }

    // Ends the hold (only the one holding can) and shoves the player by `shove` over a moment
    public void Release(Object by, Vector3 shove)
    {
        if (!held || holder != by)
        {
            return;
        }
        EndHold(shove);
    }

    void EndHold(Vector3 shove)
    {
        held = false;
        PlayerHeld = false;
        holder = null;
        holderTransform = null;
        face = null;
        controller.MovementLocked = false;
        if (playerCamera != null)
        {
            playerCamera.SetLookOverride(null);
        }
        push = shove;
        pushLeft = PushTime;
    }

    void OnDisable()
    {
        if (held)
        {
            PlayerHeld = false;
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f)
        {
            return;
        }

        if (held)
        {
            // The holder was destroyed or disabled without letting go
            if (holder == null || holderTransform == null || (holder is Behaviour behaviour && !behaviour.isActiveAndEnabled))
            {
                EndHold(Vector3.zero);
                return;
            }

            if (escapeAction != null && escapeAction.WasPressedThisFrame())
            {
                BrokeFree = true;
            }

            // Pulled to the hold point in front of the enemy
            Vector3 hold = holderTransform.position + holderTransform.forward * holdDistance;
            Vector3 offset = hold - transform.position;
            offset.y = 0f;
            if (body != null && offset.sqrMagnitude > 0.0001f)
            {
                body.Move(Vector3.ClampMagnitude(offset, PullSpeed * dt));
            }
        }
        else if (pushLeft > 0f)
        {
            float step = Mathf.Min(dt, pushLeft);
            if (body != null)
            {
                body.Move(push * (step / PushTime));
            }
            pushLeft -= step;
        }
    }
}
