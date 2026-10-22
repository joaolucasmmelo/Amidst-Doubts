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

    void Start()
    {
        controller = GetComponent<CharacterController>();
    }

    void Update()
    {
        // Controls Movement relative to orientation
        Vector3 move = (orientation.forward * moveInput.y) + (orientation.right * moveInput.x);
        controller.Move(move * speed * Time.deltaTime);

        // Gravity and Ground Check Logic
        velocity.y += gravity * Time.deltaTime;
        controller.Move(velocity * Time.deltaTime);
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