using UnityEngine;

// Background tension: a low drone loops all the time, its volume slowly swelling and fading so the ear doesn't tune it
// out, and a stinger plays only twice in a run: the first time any Hollow sees the player, and the first time the boss does.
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

    AudioSource droneSource;
    AudioSource stingerSource;
    float noiseOffset;
    // Each kind of enemy stings once: the first Hollow and the first sight of the boss, never again
    bool hollowStung;
    bool bossStung;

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

    // First Hollow ever to see the player, and the boss's first sight of them: one sting each
    void UpdateStinger()
    {
        if (!hollowStung)
        {
            foreach (EnemyBrain enemy in EnemyBrain.All)
            {
                if (enemy.SeesPlayer)
                {
                    hollowStung = true;
                    Sting();
                    break;
                }
            }
        }
        if (!bossStung)
        {
            foreach (BossBrain boss in BossBrain.All)
            {
                if (boss.SeesPlayer)
                {
                    bossStung = true;
                    Sting();
                    break;
                }
            }
        }
    }

    void Sting()
    {
        if (stingers == null || stingers.Length == 0)
        {
            return;
        }
        AudioClip clip = stingers[Random.Range(0, stingers.Length)];
        if (clip != null)
        {
            stingerSource.PlayOneShot(clip, stingerVolume);
        }
    }
}
