using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Cheap horror mood for menu screens: animated film grain, a dark vignette and a flickering title.
// The textures are generated at runtime, so there are no extra image assets to keep in the repository.
public class MenuAtmosphere : MonoBehaviour
{
    [Header("Grain")]
    [SerializeField] RawImage grain;
    [SerializeField] int grainSize = 256;
    [SerializeField, Range(0f, 1f)] float grainOpacity = 0.06f;
    [SerializeField] float grainFps = 24f;

    [Header("Vignette")]
    [SerializeField] RawImage vignette;
    [SerializeField, Range(0f, 1f)] float vignetteStrength = 0.9f;

    [Header("Title")]
    [SerializeField] TextMeshProUGUI title;
    [SerializeField, Range(0f, 1f)] float titleFlicker = 0.55f;
    [SerializeField] Vector2 titleFlickerInterval = new Vector2(3f, 9f);
    // Slow breathing of the title alpha
    [SerializeField, Range(0f, 1f)] float titlePulse = 0.08f;

    Texture2D grainTexture;
    Texture2D vignetteTexture;
    float grainTimer;
    Color titleColor;
    float flickerTimer;
    float nextFlicker;

    void Awake()
    {
        if (grain != null)
        {
            grainTexture = CreateGrain(grainSize);
            grain.texture = grainTexture;
            grain.color = new Color(1f, 1f, 1f, grainOpacity);
            grain.raycastTarget = false;
        }
        if (vignette != null)
        {
            vignetteTexture = CreateVignette(256, vignetteStrength);
            vignette.texture = vignetteTexture;
            vignette.color = Color.white;
            vignette.raycastTarget = false;
        }
        if (title != null)
        {
            titleColor = title.color;
        }
        nextFlicker = Random.Range(titleFlickerInterval.x, titleFlickerInterval.y);
    }

    void OnDestroy()
    {
        Destroy(grainTexture);
        Destroy(vignetteTexture);
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;

        // Jumps the grain to a random offset a few times per second instead of scrolling, like real film noise
        if (grain != null)
        {
            grainTimer += dt;
            if (grainTimer >= 1f / grainFps)
            {
                grainTimer = 0f;
                Rect rect = grain.rectTransform.rect;
                float tilesX = Mathf.Max(1f, rect.width / grainSize);
                float tilesY = Mathf.Max(1f, rect.height / grainSize);
                grain.uvRect = new Rect(Random.value, Random.value, tilesX, tilesY);
            }
        }

        if (title != null)
        {
            float alpha = 1f - titlePulse * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 0.8f));
            flickerTimer += dt;
            if (flickerTimer >= nextFlicker)
            {
                float f = flickerTimer - nextFlicker;
                if (f < 0.35f)
                {
                    // Irregular stutter: a few dips of different lengths
                    bool off = f < 0.04f || (f > 0.09f && f < 0.12f) || (f > 0.22f && f < 0.3f);
                    if (off)
                    {
                        alpha *= 1f - titleFlicker;
                    }
                }
                else
                {
                    flickerTimer = 0f;
                    nextFlicker = Random.Range(titleFlickerInterval.x, titleFlickerInterval.y);
                }
            }
            Color c = titleColor;
            c.a *= alpha;
            title.color = c;
        }
    }

    static Texture2D CreateGrain(int size)
    {
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "MenuGrain",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Point,
        };
        Color32[] pixels = new Color32[size * size];
        for (int i = 0; i < pixels.Length; i++)
        {
            byte v = (byte)Random.Range(0, 256);
            pixels[i] = new Color32(v, v, v, 255);
        }
        texture.SetPixels32(pixels);
        texture.Apply();
        return texture;
    }

    // Transparent center fading to black at the edges
    public static Texture2D CreateVignette(int size, float strength)
    {
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "MenuVignette",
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
                float d = Mathf.Sqrt(u * u + v * v) / Mathf.Sqrt(2f);
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 1f, d)) * strength;
                pixels[y * size + x] = new Color32(0, 0, 0, (byte)(a * 255f));
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply();
        return texture;
    }
}
