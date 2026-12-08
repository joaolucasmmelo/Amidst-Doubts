using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerController : MonoBehaviour
{
    [SerializeField] private float speed = 4f;
    [SerializeField] private float gravity = -9.8f;
    [SerializeField] private Transform orientation;

    [Header("Sprint")]
    [SerializeField] private float sprintSpeed = 7f;
    [Tooltip("Name of the hold-to-sprint action in the Player Input's actions")]
    [SerializeField] private string sprintActionName = "Sprint";

    private CharacterController controller;
    private Vector2 moveInput;
    private Vector3 velocity;

    [Header("Noise (enemies hear it)")]
    [Tooltip("Meters a walking step carries")]
    [SerializeField] private float walkNoise = 4f;
    [Tooltip("Meters a running step carries")]
    [SerializeField] private float sprintNoise = 10f;
    [Tooltip("Meters walked between steps (each step is a noise)")]
    [SerializeField] private float stepLength = 0.7f;

    [Header("Shoving Enemies")]
    [Tooltip("Meters per second an enemy is shoved when the player walks straight into it, so it can't pin them. 0 = off")]
    [SerializeField] private float enemyPushSpeed = 1f;

    private InputAction sprintAction;
    private float stepProgress;
    private float sprintBlockedUntil;

    // Slowdown while pushing a door: the door sets it every frame, then it fades out over the door's recovery time
    private const float SlowdownBlendRate = 4f;
    private const float PushGraceTime = 0.1f;
    private float speedMultiplier = 1f;
    private float pushMultiplier = 1f;
    private float pushRecovery;
    private float pushTimer;

    private float CurrentSpeed => (IsSprinting ? sprintSpeed : speed) * speedMultiplier;

    // Held by an enemy (PlayerGrab): walking input is ignored, gravity still applies
    public bool MovementLocked { get; set; }

    public bool IsMoving => !MovementLocked && moveInput.sqrMagnitude > 0.01f;
    // Sprint key held while moving forward, and nothing (a shot, a reload) is blocking it
    public bool IsSprinting { get; private set; }
    // Velocity the player is trying to walk at, even when something blocks them
    public Vector3 DesiredVelocity { get; private set; }

    void Start()
    {
        controller = GetComponent<CharacterController>();

        PlayerInput playerInput = GetComponentInParent<PlayerInput>();
        if (playerInput == null) playerInput = GetComponentInChildren<PlayerInput>();
        sprintAction = playerInput != null ? playerInput.actions.FindAction(sprintActionName) : null;
        if (sprintAction == null)
        {
            Debug.LogWarning($"PlayerController: no '{sprintActionName}' action found, sprint disabled", this);
        }
    }

    void Update()
    {
        IsSprinting = sprintAction != null && sprintAction.IsPressed()
            && IsMoving && moveInput.y > 0.1f
            && Time.time >= sprintBlockedUntil;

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
        MakeStepNoise();

        // Gravity and Ground Check Logic
        velocity.y += gravity * Time.deltaTime;
        controller.Move(velocity * Time.deltaTime);
    }

    // Walking into an enemy shoves it away, as much as the player is heading into it
    // (the gravity move hitting from above is skipped)
    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (enemyPushSpeed <= 0f || MovementLocked)
        {
            return;
        }
        Vector3 moveDirection = hit.moveDirection;
        moveDirection.y = 0f;
        if (moveDirection.sqrMagnitude < 0.01f)
        {
            return;
        }

        EnemyBrain enemy = hit.collider.GetComponentInParent<EnemyBrain>();
        if (enemy == null)
        {
            return;
        }

        Vector3 away = enemy.transform.position - transform.position;
        away.y = 0f;
        if (away.sqrMagnitude < 0.0001f)
        {
            return;
        }
        away.Normalize();
        float into = Vector3.Dot(moveDirection.normalized, away);
        if (into > 0f)
        {
            enemy.PushedByPlayer(away * (enemyPushSpeed * into * Time.deltaTime));
        }
    }

    // Every stepLength walked is a footstep enemies can hear (louder running)
    private void MakeStepNoise()
    {
        if (!IsMoving)
        {
            stepProgress = 0f;
            return;
        }
        stepProgress += DesiredVelocity.magnitude * Time.deltaTime;
        if (stepProgress >= stepLength)
        {
            stepProgress = 0f;
            // Only enemies in the same room hear the steps
            Noise.Emit(transform.position, IsSprinting ? sprintNoise : walkNoise, true);
            // Left and right in turn; running covers the step length sooner, so they come faster
            SoundBank.PlayNext(Sounds.PlayerStep, transform.position, IsSprinting ? 0.7f : 0.45f, 0f);
        }
    }

    // Stops the sprint now and keeps it off for some seconds, even with the key held (shooting, reloading)
    public void BlockSprint(float duration)
    {
        sprintBlockedUntil = Mathf.Max(sprintBlockedUntil, Time.time + duration);
        IsSprinting = false;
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