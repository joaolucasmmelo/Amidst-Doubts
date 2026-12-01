using UnityEngine;

// Warm, uneven candle light: intensity and a little position jitter driven by noise
[RequireComponent(typeof(Light))]
public class CandleFlicker : MonoBehaviour
{
    [SerializeField] float baseIntensity = 1.2f;
    [SerializeField, Range(0f, 1f)] float flicker = 0.35f;
    [SerializeField] float speed = 7f;
    [Tooltip("How far the light wanders, in meters, so the shadows move a little")]
    [SerializeField] float wander = 0.008f;

    Light candle;
    Vector3 origin;
    float seed;

    void Awake()
    {
        candle = GetComponent<Light>();
        origin = transform.localPosition;
        seed = Random.value * 100f;
    }

    void Update()
    {
        float t = Time.time * speed + seed;
        float noise = Mathf.PerlinNoise(t, 0.3f) * 0.7f + Mathf.PerlinNoise(t * 2.7f, 1.7f) * 0.3f;
        candle.intensity = baseIntensity * (1f - flicker + flicker * 2f * noise);
        transform.localPosition = origin + new Vector3(
            (Mathf.PerlinNoise(t * 0.5f, 5f) - 0.5f) * wander,
            (Mathf.PerlinNoise(t * 0.5f, 9f) - 0.5f) * wander,
            (Mathf.PerlinNoise(t * 0.5f, 13f) - 0.5f) * wander);
    }
}
