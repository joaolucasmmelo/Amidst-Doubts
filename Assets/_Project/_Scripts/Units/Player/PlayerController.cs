using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerController : MonoBehaviour
{
    [SerializeField] private float speed = 4f;
    [SerializeField] private float gravity = -9.8f;
    [SerializeField] private Transform orientation;

    private CharacterController controller;
    private Vector2 moveInput;
    private Vector3 velocity;

    // Slowdown while pushing a door: the door sets it every frame, then it fades out over the door's recovery time
    private const float SlowdownBlendRate = 4f;
    private const float PushGraceTime = 0.1f;
    private float speedMultiplier = 1f;
    private float pushMultiplier = 1f;
    private float pushRecovery;
    private float pushTimer;

    private float CurrentSpeed => speed * speedMultiplier;

    // Held by an enemy (PlayerGrab): walking input is ignored, gravity still applies
    public bool MovementLocked { get; set; }

    public bool IsMoving => !MovementLocked && moveInput.sqrMagnitude > 0.01f;
    // Velocity the player is trying to walk at, even when something blocks them
    public Vector3 DesiredVelocity { get; private set; }

    void Start()
    {
        controller = GetComponent<CharacterController>();
    }

    void Update()
    {
        // Controls Movement relative to orientation
        pushTimer -= Time.deltaTime;
        if (pushTimer > 0f)
        {
            speedMultiplier = Mathf.MoveTowards(speedMultiplier, pushMultiplier, SlowdownBlendRate * Time.deltaTime);
        }
        else
        {
            float recoveryRate = pushRecovery > 0f ? (1f - pushMultiplier) / pushRecovery : float.MaxValue;
            speedMultiplier = Mathf.MoveTowards(speedMultiplier, 1f, recoveryRate * Time.deltaTime);
        }

        Vector2 input = MovementLocked ? Vector2.zero : moveInput;
        Vector3 move = (orientation.forward * input.y) + (orientation.right * input.x);
        DesiredVelocity = move * CurrentSpeed;
        controller.Move(DesiredVelocity * Time.deltaTime);

        // Gravity and Ground Check Logic
        velocity.y += gravity * Time.deltaTime;
        controller.Move(velocity * Time.deltaTime);
    }

    // Called by a door every frame the player is pushing it: slows the player by the door's percentage
    public void ApplyPushSlowdown(float multiplier, float recoveryTime)
    {
        pushMultiplier = multiplier;
        pushRecovery = recoveryTime;
        pushTimer = PushGraceTime;
    }

    // Called by a door whose leaf is sweeping into the player: moves them out of its way,
    // colliding with walls like normal movement
    public void PushBy(Vector3 displacement)
    {
        if (controller != null)
        {
            controller.Move(displacement);
        }
    }

    // ========================================================
    // INPUT SYSTEM CALLBACKS
    // ========================================================

    public void OnMove(InputAction.CallbackContext context) 
    {
        moveInput = context.ReadValue<Vector2>();
    }


    // public void OnFire(InputAction.CallbackContext context)
    // {
    //     if (context.performed)
    //     {
    //         isFiring = true;
    //         if (activeGun != null) activeGun.Shoot();
    //     }

    //     if (context.canceled)
    //     {
    //         isFiring = false;
    //     }
    // }
}