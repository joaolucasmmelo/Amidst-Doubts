using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerCamera : MonoBehaviour
{
    [SerializeField] private float sensX;
    [SerializeField] private float sensY;

    public Transform orientation;

    float yRotation;
    float xRotation;

    public void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        sensX = 0.5f;
        sensY = 0.5f;
    }

    public void Update()
    {
        // Game is paused (e.g. inventory open)
        if (Time.timeScale == 0f) return;

        if (Mouse.current == null) return;

        float mouseX = Mouse.current.delta.x.ReadValue() * sensX;
        float mouseY = Mouse.current.delta.y.ReadValue() * sensY;

        yRotation += mouseX;

        xRotation -= mouseY;
        xRotation = Mathf.Clamp(xRotation, -90f, 90f);

        transform.rotation = Quaternion.Euler(xRotation, yRotation, 0f);
        orientation.rotation = Quaternion.Euler(0f, yRotation, 0f);
    }
}