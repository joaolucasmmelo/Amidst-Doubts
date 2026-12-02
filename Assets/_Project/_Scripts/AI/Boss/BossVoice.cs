using UnityEngine;

// The boss's idle grunts: every so often while it's alive and not attacking (the attack has its roar).
// Added by BossBrain
public class BossVoice : MonoBehaviour
{
    [Tooltip("Seconds between grunts (a random value in this range each time)")]
    [SerializeField] Vector2 interval = new Vector2(18f, 32f);
    [SerializeField, Range(0f, 1f)] float volume = 0.7f;

    BossHealth health;
    BossBrain brain;
    float next;

    void Awake()
    {
        health = GetComponent<BossHealth>();
        brain = GetComponent<BossBrain>();
    }

    // Not right away when it appears: the waking roar comes first
    void OnEnable()
    {
        next = Time.time + Random.Range(8f, 14f);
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
        if (brain != null && brain.IsAttacking)
        {
            return;
        }
        SoundBank.Play(Sounds.BossGrunt, transform.position + Vector3.up * 2f, volume, 1f, 0f, 0.05f);
    }
}
