using UnityEngine;

// Background tension: a low drone loops all the time, its volume slowly swelling and fading so the ear doesn't tune it
// out, and a stinger plays when an enemy spots the player after a calm stretch (not every time one sees them).
// Plays flat (not from a point). Put on the Player (Tools > Amidst Doubts > Setup Ambience)
public class AmbiencePlayer : MonoBehaviour
{
    [Header("Drone")]
    [SerializeField] AudioClip drone;
    [Range(0f, 1f)]
    [SerializeField] float droneVolume = 0.3f;
    [Tooltip("How much of the volume comes and goes (0 = steady, 1 = fades all the way out at times)")]
    [Range(0f, 1f)]
    [SerializeField] float droneSwell = 0.4f;
    [Tooltip("Seconds of a slow swell, roughly")]
    [SerializeField] float droneSwellPeriod = 25f;

    [Header("Stinger (spotted)")]
    [SerializeField] AudioClip[] stingers;
    [Range(0f, 1f)]
    [SerializeField] float stingerVolume = 0.6f;
    [Tooltip("Seconds nobody must have seen the player for the next sighting to play a stinger")]
    [SerializeField] float calmTime = 15f;
    [Tooltip("Shortest time between two stingers (seconds)")]
    [SerializeField] float stingerCooldown = 30f;

    AudioSource droneSource;
    AudioSource stingerSource;
    float noiseOffset;
    bool wasSeen;
    float lastSeenTime = float.NegativeInfinity;
    float lastStingerTime = float.NegativeInfinity;

    void Awake()
    {
        noiseOffset = Random.value * 100f;
        droneSource = AddFlatSource(drone, true);
        stingerSource = AddFlatSource(null, false);
        if (droneSource.clip != null)
        {
            droneSource.time = Random.value * droneSource.clip.length;
            droneSource.Play();
        }
    }

    AudioSource AddFlatSource(AudioClip clip, bool loop)
    {
        AudioSource source = gameObject.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = loop;
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        return source;
    }

    void Update()
    {
        if (droneSource.clip != null)
        {
            float swell = Mathf.PerlinNoise(Time.time / Mathf.Max(1f, droneSwellPeriod), noiseOffset);
            droneSource.volume = droneVolume * (1f - droneSwell + droneSwell * swell);
        }
        UpdateStinger();
    }

    // Seen again after a calm stretch: the sting
    void UpdateStinger()
    {
        bool seen = false;
        foreach (EnemyBrain enemy in EnemyBrain.All)
        {
            if (enemy.SeesPlayer)
            {
                seen = true;
                break;
            }
        }
        foreach (BossBrain boss in BossBrain.All)
        {
            if (boss.SeesPlayer)
            {
                seen = true;
                break;
            }
        }

        if (seen && !wasSeen && Time.time - lastSeenTime >= calmTime && Time.time - lastStingerTime >= stingerCooldown
            && stingers != null && stingers.Length > 0)
        {
            AudioClip clip = stingers[Random.Range(0, stingers.Length)];
            if (clip != null)
            {
                stingerSource.PlayOneShot(clip, stingerVolume);
                lastStingerTime = Time.time;
            }
        }
        if (seen)
        {
            lastSeenTime = Time.time;
        }
        wasSeen = seen;
    }
}
