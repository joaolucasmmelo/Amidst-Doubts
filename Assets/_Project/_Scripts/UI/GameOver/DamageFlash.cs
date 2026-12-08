using UnityEngine;
using UnityEngine.UI;

// Red vignette that flashes on the screen edges when the player loses a life (the center stays clear,
// so it reads as blood/pain instead of the screen going dark). Health itself is only shown in the inventory.
// With few lives left the border stays on, faint, beating like a heart (stronger and faster at 2 and 1 life)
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

    [Header("Low health")]
    [Tooltip("At this many lives or fewer the border stays on, beating like a heart")]
    [SerializeField, Min(0)] int lowHealthLives = 3;
    [Tooltip("Strength of the border at lowHealthLives lives and at 1 life (in between it's interpolated)")]
    [SerializeField] Vector2 lowHealthAlpha = new Vector2(0.035f, 0.17f);
    [Tooltip("Heartbeats per second at lowHealthLives lives and at 1 life")]
    [SerializeField] Vector2 heartRate = new Vector2(0.9f, 1.6f);
    [Tooltip("How much each beat adds on top of the steady border (fraction of its strength)")]
    [SerializeField, Range(0f, 1f)] float beatStrength = 0.4f;
    [Tooltip("Seconds to fade the border in or out when lives change")]
    [SerializeField] float lowHealthBlend = 0.8f;

    RawImage image;
    Texture2D texture;
    PlayerHealth player;
    int lastLives = -1;
    // Time since the last hit (real seconds); starts "long ago"
    float sinceHit = float.MaxValue;
    // Low health border: current strength (eased toward the target) and heartbeat phase
    float lowHealthCurrent;
    float beatPhase;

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

        float flash = 0f;
        if (sinceHit != float.MaxValue)
        {
            sinceHit += Time.unscaledDeltaTime;
            float strength = sinceHit < attackTime
                ? sinceHit / attackTime
                : 1f - Mathf.SmoothStep(0f, 1f, (sinceHit - attackTime) / fadeTime);
            flash = Mathf.Clamp01(strength) * flashAlpha;
            if (sinceHit > attackTime + fadeTime)
            {
                sinceHit = float.MaxValue;
            }
        }

        // The hit flash wins while it's stronger; the low health border shows under it
        SetAlpha(Mathf.Max(flash, LowHealthAlpha(lives)));
    }

    // Steady border that beats like a heart, stronger and faster the fewer lives are left. Dead = off
    float LowHealthAlpha(int lives)
    {
        bool low = lives > 0 && lives <= lowHealthLives;
        // 0 at lowHealthLives lives, 1 at a single life
        float danger = lowHealthLives > 1 ? Mathf.InverseLerp(lowHealthLives, 1f, lives) : 1f;
        // Discreet at the first low life (yellow), building up gently through orange to red
        float target = low ? Mathf.Lerp(lowHealthAlpha.x, lowHealthAlpha.y, Mathf.Pow(danger, 1.3f)) : 0f;
        float blendSpeed = lowHealthBlend > 0f ? Time.unscaledDeltaTime / lowHealthBlend : 1f;
        lowHealthCurrent = Mathf.MoveTowards(lowHealthCurrent, target, Mathf.Max(lowHealthAlpha.y, 0.01f) * blendSpeed);
        if (lowHealthCurrent <= 0f)
        {
            beatPhase = 0f;
            return 0f;
        }

        beatPhase = (beatPhase + Time.unscaledDeltaTime * Mathf.Lerp(heartRate.x, heartRate.y, danger)) % 1f;
        return lowHealthCurrent * (1f + beatStrength * Heartbeat(beatPhase));
    }

    // Test helpers (component menu, Play mode): lose or recover a life without being attacked
    [ContextMenu("Debug: Lose a life")]
    void DebugLoseLife()
    {
        PlayerHealth target = FindFirstObjectByType<PlayerHealth>();
        if (Application.isPlaying && target != null)
        {
            target.TakeDamage(1f);
        }
    }

    [ContextMenu("Debug: Recover a life")]
    void DebugRecoverLife()
    {
        PlayerHealth target = FindFirstObjectByType<PlayerHealth>();
        if (Application.isPlaying && target != null)
        {
            target.TryHeal(1f);
        }
    }

    // One heartbeat over a 0-1 phase: a strong beat, a softer second one right after, then rest
    static float Heartbeat(float phase)
    {
        float first = Mathf.Exp(-Mathf.Pow((phase - 0.08f) / 0.05f, 2f));
        float second = 0.6f * Mathf.Exp(-Mathf.Pow((phase - 0.28f) / 0.06f, 2f));
        return first + second;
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
