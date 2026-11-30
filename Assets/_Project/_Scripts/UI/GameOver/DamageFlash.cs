using UnityEngine;
using UnityEngine.UI;

// Red vignette that flashes on the screen edges when the player loses a life (the center stays clear,
// so it reads as blood/pain instead of the screen going dark). Health itself is only shown in the inventory.
[RequireComponent(typeof(RawImage))]
public class DamageFlash : MonoBehaviour
{
    [SerializeField] Color color = new Color(0.85f, 0.03f, 0.02f, 1f);
    [SerializeField, Range(0f, 1f)] float flashAlpha = 0.9f;
    [Tooltip("Seconds to reach full strength (a quick punch)")]
    [SerializeField] float attackTime = 0.06f;
    [Tooltip("Seconds to fade back out")]
    [SerializeField] float fadeTime = 0.9f;
    [Tooltip("Distance from the center (0-1) where the red starts; higher = thinner border")]
    [SerializeField, Range(0f, 0.9f)] float innerRadius = 0.35f;

    RawImage image;
    Texture2D texture;
    PlayerHealth player;
    int lastLives = -1;
    // Time since the last hit (real seconds); starts "long ago"
    float sinceHit = float.MaxValue;

    void Awake()
    {
        image = GetComponent<RawImage>();
        image.raycastTarget = false;
        texture = CreateEdgeTexture(256, innerRadius);
        image.texture = texture;
        SetAlpha(0f);
    }

    void OnDestroy()
    {
        Destroy(texture);
    }

    void Update()
    {
        if (player == null)
        {
            player = FindFirstObjectByType<PlayerHealth>();
            if (player == null)
            {
                return;
            }
        }

        // Polled instead of using the event, so it does not matter which Start runs first
        int lives = player.Lives;
        if (lastLives > 0 && lives < lastLives)
        {
            sinceHit = 0f;
        }
        lastLives = lives;

        if (sinceHit == float.MaxValue)
        {
            return;
        }
        sinceHit += Time.unscaledDeltaTime;
        float strength = sinceHit < attackTime
            ? sinceHit / attackTime
            : 1f - Mathf.SmoothStep(0f, 1f, (sinceHit - attackTime) / fadeTime);
        SetAlpha(Mathf.Clamp01(strength) * flashAlpha);
        if (sinceHit > attackTime + fadeTime)
        {
            sinceHit = float.MaxValue;
            SetAlpha(0f);
        }
    }

    void SetAlpha(float alpha)
    {
        Color c = color;
        c.a = alpha;
        image.color = c;
    }

    // White with alpha rising toward the edges; the RawImage color tints it red
    static Texture2D CreateEdgeTexture(int size, float inner)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "DamageVignette",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };
        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = x / (size - 1f) * 2f - 1f;
                float v = y / (size - 1f) * 2f - 1f;
                // Rounded-rectangle distance, so the red hugs the screen borders instead of being a circle
                float d = Mathf.Pow(Mathf.Pow(Mathf.Abs(u), 4f) + Mathf.Pow(Mathf.Abs(v), 4f), 0.25f);
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(inner, 1f, d));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        return tex;
    }
}
