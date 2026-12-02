using UnityEngine;

// Group of rooms. Its rooms are the Room components found under this object
public class Zone : MonoBehaviour
{
    [Tooltip("Color used to paint this zone's floor in the Scene view")]
    [SerializeField] Color color = new Color(0.3f, 0.7f, 1f);

    public Color Color => color;

    // New zones get a random color so neighbouring zones are easy to tell apart
    void Reset()
    {
        color = Random.ColorHSV(0f, 1f, 0.5f, 0.8f, 0.8f, 1f);
    }
}
