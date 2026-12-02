using UnityEngine;

// Faint light carried by the player's view (RE7 style): not a flashlight, it only lifts what is very close
// (the wall in front, an item at the feet) out of the dark. No shadows, short range.
// Put it anywhere in the scene: it attaches its light to the main camera when the game starts
public class PlayerNearLight : MonoBehaviour
{
    [SerializeField] Color color = new Color(1f, 0.93f, 0.85f);
    [SerializeField] float intensity = 0.7f;
    [Tooltip("Meters the light reaches; past this it does nothing")]
    [SerializeField] float range = 4.2f;
    [Tooltip("Offset from the camera: a little above and behind keeps the light even on what's in front")]
    [SerializeField] Vector3 offset = new Vector3(0f, 0.15f, -0.2f);

    Light nearLight;

    void Start()
    {
        Camera view = Camera.main;
        if (view == null)
        {
            Debug.LogWarning("PlayerNearLight: no main camera found");
            return;
        }
        nearLight = new GameObject("PlayerNearLight").AddComponent<Light>();
        nearLight.transform.SetParent(view.transform, false);
        nearLight.transform.localPosition = offset;
        nearLight.type = LightType.Point;
        nearLight.shadows = LightShadows.None;
        Apply();
    }

    // Live tuning from the Inspector while playing
    void OnValidate()
    {
        if (nearLight != null)
        {
            Apply();
        }
    }

    void Apply()
    {
        nearLight.color = color;
        nearLight.intensity = intensity;
        nearLight.range = range;
        nearLight.transform.localPosition = offset;
    }

    void OnDestroy()
    {
        if (nearLight != null)
        {
            Destroy(nearLight.gameObject);
        }
    }
}
