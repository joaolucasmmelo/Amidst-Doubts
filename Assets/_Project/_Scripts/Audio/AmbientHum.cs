using UnityEngine;

// A looping sound coming from a spot in the level (an electric hum on a lamp or a fuse box): heard up close,
// fading out as the player walks away. Add it to any object in the scene and give it the clip (AMB_Hum)
public class AmbientHum : MonoBehaviour
{
    [SerializeField] AudioClip clip;
    [Range(0f, 1f)]
    [SerializeField] float volume = 0.4f;
    [Tooltip("Full volume within this distance (meters)")]
    [SerializeField] float nearDistance = 1f;
    [Tooltip("Silent past this distance (meters)")]
    [SerializeField] float farDistance = 8f;

    void Start()
    {
        if (clip == null)
        {
            return;
        }
        AudioSource source = gameObject.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        source.volume = volume;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = nearDistance;
        source.maxDistance = farDistance;
        source.dopplerLevel = 0f;
        // Several hums don't start in step
        source.time = Random.value * clip.length;
        source.Play();
    }
}
