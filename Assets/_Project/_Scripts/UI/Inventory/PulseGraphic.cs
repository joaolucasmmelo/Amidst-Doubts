using UnityEngine;
using UnityEngine.UI;

// Slow breathing of a graphic's alpha (used on the inventory cursor). Runs on real time because the
// inventory freezes the game
[RequireComponent(typeof(Graphic))]
public class PulseGraphic : MonoBehaviour
{
    [SerializeField, Range(0f, 1f)] float minAlpha = 0.55f;
    [SerializeField, Range(0f, 1f)] float maxAlpha = 1f;
    [SerializeField] float speed = 3f;

    Graphic graphic;

    void Awake()
    {
        graphic = GetComponent<Graphic>();
    }

    void Update()
    {
        Color c = graphic.color;
        c.a = Mathf.Lerp(minAlpha, maxAlpha, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * speed));
        graphic.color = c;
    }
}
