using UnityEngine;

// Blood on the boss when it's shot, like the Hollow: every shot that lands sprays a little blood where it went in
// (Blood.Hit: out along the shot and a few drops back toward the shooter) with the flesh hit sound. Bigger hits
// spray more, and the weak point sprays more still. Damage that isn't a shot (no direction) makes no blood
[RequireComponent(typeof(BossHealth))]
public class BossBlood : MonoBehaviour
{
    [Tooltip("Material of the blood drops (M_Blood, the same as the Hollow's)")]
    [SerializeField] Material bloodMaterial;
    [Tooltip("Drops a normal hit sprays (more for bigger hits, up to double). 0 = no blood")]
    [SerializeField, Min(0)] int hitCount = 16;
    [Tooltip("Damage of a normal hit (a pistol shot on the body). Hits above it spray more, below it less")]
    [SerializeField, Min(0.1f)] float referenceDamage = 10f;
    [Tooltip("Extra blood on weak point hits (x the normal amount)")]
    [SerializeField, Min(0f)] float weakPointScale = 1.5f;
    [Tooltip("Volume of the flesh hit sound")]
    [SerializeField, Range(0f, 1f)] float soundVolume = 1f;

    BossHealth health;

    void Awake()
    {
        health = GetComponent<BossHealth>();
    }

    void OnEnable()
    {
        health.Damaged += OnDamaged;
    }

    void OnDisable()
    {
        health.Damaged -= OnDamaged;
    }

    void OnDamaged(float damage, Vector3 point, Vector3 direction, bool weakPoint)
    {
        if (direction.sqrMagnitude < 0.0001f)
        {
            return;
        }
        float scale = Mathf.Clamp(damage / referenceDamage, 0.5f, 2f);
        if (weakPoint)
        {
            scale *= weakPointScale;
        }
        Blood.Hit(bloodMaterial, point, direction, Mathf.RoundToInt(hitCount * scale));
        SoundBank.Play(Sounds.FleshHit, point, soundVolume * Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(scale - 0.5f)));
    }
}
