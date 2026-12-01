using UnityEngine;

// Moves a part to its open pose (drawer sliding out, safe door swinging). Called by puzzle events:
// Open() animates it, SnapOpen() puts it there at once (scene loaded with the puzzle already solved)
public class OpenMotion : MonoBehaviour
{
    [Tooltip("Local position change when open")]
    [SerializeField] Vector3 openOffset;
    [Tooltip("Local rotation change when open, in degrees")]
    [SerializeField] Vector3 openRotation;
    [SerializeField, Min(0.01f)] float duration = 0.6f;

    Vector3 closedPosition;
    Quaternion closedRotation;
    float progress = -1f;

    void Awake()
    {
        closedPosition = transform.localPosition;
        closedRotation = transform.localRotation;
    }

    public void Open()
    {
        if (progress < 0f)
        {
            progress = 0f;
        }
    }

    public void SnapOpen()
    {
        progress = 1f;
        Apply(1f);
    }

    void Update()
    {
        if (progress < 0f || progress >= 1f)
        {
            return;
        }
        progress = Mathf.Min(1f, progress + Time.deltaTime / duration);
        Apply(Mathf.SmoothStep(0f, 1f, progress));
    }

    void Apply(float t)
    {
        transform.localPosition = closedPosition + openOffset * t;
        transform.localRotation = closedRotation * Quaternion.Euler(openRotation * t);
    }
}
