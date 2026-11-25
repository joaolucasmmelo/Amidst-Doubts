using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerCamera : MonoBehaviour
{
    [SerializeField] private float sensX = 0.5f;
    [SerializeField] private float sensY = 0.5f;
    [Tooltip("Degrees per second the view turns when something takes it over (e.g. grabbed by an enemy)")]
    [SerializeField] private float forcedTurnSpeed = 360f;

    public Transform orientation;

    float yRotation;
    float xRotation;

    // While set, the view turns to this point and the mouse is ignored
    Transform lookOverride;
    Vector3 lookOverrideOffset;

    public void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        // Start from the rotation set in the scene instead of snapping to zero
        Vector3 euler = transform.rotation.eulerAngles;
        yRotation = euler.y;
        xRotation = Mathf.DeltaAngle(0f, euler.x);
    }

    // Turns the view toward a point (plus an offset) every frame until cleared with null. The mouse
    // takes over again from wherever the view ended up, so there is no snap
    public void SetLookOverride(Transform target, Vector3 offset = default)
    {
        lookOverride = target;
        lookOverrideOffset = offset;
    }

    public void Update()
    {
        // Game is paused (e.g. inventory open)
        if (Time.timeScale == 0f) return;

        if (lookOverride != null)
        {
            Vector3 toTarget = lookOverride.position + lookOverrideOffset - transform.position;
            if (toTarget.sqrMagnitude > 0.0001f)
            {
                Quaternion goal = Quaternion.LookRotation(toTarget);
                Vector3 euler = goal.eulerAngles;
                float step = forcedTurnSpeed * Time.deltaTime;
                yRotation = Mathf.MoveTowardsAngle(yRotation, euler.y, step);
                xRotation = Mathf.Clamp(Mathf.MoveTowardsAngle(xRotation, Mathf.DeltaAngle(0f, euler.x), step), -90f, 90f);
            }
        }
        else
        {
            if (Mouse.current == null) return;

            float mouseX = Mouse.current.delta.x.ReadValue() * sensX;
            float mouseY = Mouse.current.delta.y.ReadValue() * sensY;

            yRotation += mouseX;

            xRotation -= mouseY;
            xRotation = Mathf.Clamp(xRotation, -90f, 90f);
        }

        transform.rotation = Quaternion.Euler(xRotation, yRotation, 0f);
        orientation.rotation = Quaternion.Euler(0f, yRotation, 0f);
    }
}
