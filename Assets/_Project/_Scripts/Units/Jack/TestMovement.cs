using UnityEngine;
using UnityEngine.InputSystem;

public class TestMovement : MonoBehaviour
{
    [SerializeField] InventoryUI inventoryUI;
    bool inventoryOpen = false;

    [Header("Input Actions")]
    public InputActionReference moveAction;
    public InputActionReference lookAction;
    public InputActionReference jumpAction;

    [Header("Configurações de Movimento")]
    public float moveSpeed = 5.0f;
    public float jumpHeight = 1.5f;
    public float gravity = -19.62f;

    [Header("Configurações da Câmara")]
    public Transform playerCamera;
    public float mouseSensitivity = 0.1f;
    public float verticalLookLimit = 85.0f;

    private CharacterController controller;
    private Vector3 velocity;
    private float cameraPitch = 0.0f;

    private void OnEnable()
    {
        if (moveAction != null) moveAction.action.Enable();
        if (lookAction != null) lookAction.action.Enable();
        if (jumpAction != null) jumpAction.action.Enable();
        if (inventoryUI != null) inventoryUI.OnOpenChanged += HandleInventoryOpenChanged;
    }

    private void OnDisable()
    {
        if (moveAction != null) moveAction.action.Disable();
        if (lookAction != null) lookAction.action.Disable();
        if (jumpAction != null) jumpAction.action.Disable();
        if (inventoryUI != null) inventoryUI.OnOpenChanged -= HandleInventoryOpenChanged;
    }

    private void HandleInventoryOpenChanged(bool open)
    {
        inventoryOpen = open;
    }

    private void Start()
    {
        controller = GetComponent<CharacterController>();
    }

    private void Update()
    {
        ProcessLook();
        ProcessMovement();
    }

    private void ProcessLook()
    {
        if (inventoryOpen) return;

        if (playerCamera == null || lookAction == null) return;

        Vector2 lookInput = lookAction.action.ReadValue<Vector2>();

        float mouseX = lookInput.x * mouseSensitivity;
        float mouseY = lookInput.y * mouseSensitivity;

        cameraPitch -= mouseY;
        cameraPitch = Mathf.Clamp(cameraPitch, -verticalLookLimit, verticalLookLimit);

        playerCamera.localRotation = Quaternion.Euler(cameraPitch, 0f, 0f);

        transform.Rotate(Vector3.up * mouseX);
    }

    private void ProcessMovement()
    {
        if (inventoryOpen) return;

        if (moveAction == null) return;

        bool isGrounded = controller.isGrounded;

        if (isGrounded && velocity.y < 0)
        {
            velocity.y = -2f;
        }

        Vector2 moveInput = moveAction.action.ReadValue<Vector2>();
        Vector3 move = transform.right * moveInput.x + transform.forward * moveInput.y;

        controller.Move(move * moveSpeed * Time.deltaTime);

        if (jumpAction != null && jumpAction.action.WasPressedThisFrame() && isGrounded)
        {
            velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }

        velocity.y += gravity * Time.deltaTime;
        controller.Move(velocity * Time.deltaTime);
    }
}
