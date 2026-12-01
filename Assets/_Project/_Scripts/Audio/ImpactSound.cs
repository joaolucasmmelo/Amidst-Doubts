using UnityEngine;

// Plays a sound when this body hits something hard enough (a severed piece or a corpse hitting the floor).
// Louder the harder it hits; a few times at most, so a piece rolling around doesn't keep making noise
public class ImpactSound : MonoBehaviour
{
    string sound;
    float minSpeed = 1.5f;
    float fullSpeed = 6f;
    float volume = 1f;
    int playsLeft = 3;
    float nextTime;

    public static void Add(GameObject target, string sound, float volume, int maxPlays, float minSpeed = 1.5f)
    {
        ImpactSound impact = target.AddComponent<ImpactSound>();
        impact.sound = sound;
        impact.volume = volume;
        impact.playsLeft = maxPlays;
        impact.minSpeed = minSpeed;
    }

    void OnCollisionEnter(Collision collision)
    {
        float speed = collision.relativeVelocity.magnitude;
        if (playsLeft <= 0 || speed < minSpeed || Time.time < nextTime)
        {
            return;
        }
        playsLeft--;
        nextTime = Time.time + 0.15f;
        Vector3 point = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
        SoundBank.Play(sound, point, volume * Mathf.InverseLerp(minSpeed * 0.5f, fullSpeed, speed));
    }
}
