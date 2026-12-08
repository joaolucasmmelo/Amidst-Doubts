using UnityEngine;

// The moans a Hollow lets out now and then while it's alive: one of the idle sounds at a random interval,
// never back to back, so a room of them doesn't drone. Added by EnemyBrain to every enemy
public class EnemyVoice : MonoBehaviour
{
    [Tooltip("Seconds between moans (a random value in this range each time)")]
    [SerializeField] Vector2 interval = new Vector2(6f, 16f);
    [SerializeField, Range(0f, 1f)] float volume = 0.45f;

    EnemyHealth health;
    EnemyBrain brain;
    float next;

    void Awake()
    {
        health = GetComponent<EnemyHealth>();
        brain = GetComponent<EnemyBrain>();
        // Not all at once when the scene starts
        next = Time.time + Random.Range(1f, interval.y);
    }

    void Update()
    {
        if (Time.time < next)
        {
            return;
        }
        next = Time.time + Random.Range(interval.x, interval.y);
        if (health != null && health.IsDead)
        {
            enabled = false;
            return;
        }
        // The attack has its own sound
        if (brain != null && brain.IsAttacking)
        {
            return;
        }
        SoundBank.Play(Sounds.HollowIdle, transform.position + Vector3.up * 1.5f, volume, 1f, 0f, 0.1f);
    }
}
