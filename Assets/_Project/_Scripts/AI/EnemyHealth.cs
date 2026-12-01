using System;
using UnityEngine;

// Enemy health. Hits come through the Hitboxes on its bones, scaled by the body part's multiplier
// from EnemyData; damage without a part (no hitboxes, other sources) counts as the torso.
// Arms and legs also keep their own health: at 0 the limb is crippled (dead arm, fallen on a bad leg)
public class EnemyHealth : MonoBehaviour, IDamageable
{
    float currentHealth;
    float maxHealth;
    EnemyData data;
    // Left arm, right arm, left leg, right leg
    readonly float[] limbHealth = new float[4];
    readonly bool[] crippled = new bool[4];

    // Part hit, damage actually taken (after the multiplier), hit point and shot direction
    // (direction zero = unknown, e.g. damage from something that isn't a shot)
    public event Action<BodyPart, float, Vector3, Vector3> Damaged;
    // An arm or leg just stopped working
    public event Action<BodyPart> Crippled;
    // Health reached 0; raised right before the enemy is destroyed
    public event Action Died;

    public float Health => currentHealth;
    public float MaxHealth => maxHealth;
    // With hitboxes, the root capsule is only for movement: shots pass through it to the bones
    public bool HasHitboxes { get; private set; }
    public int CrippledArms => (crippled[0] ? 1 : 0) + (crippled[1] ? 1 : 0);
    public bool LegCrippled => crippled[2] || crippled[3];
    // Attack damage multiplier from useless arms
    public float AttackScale => data != null ? Mathf.Pow(data.crippledArmDamage, CrippledArms) : 1f;

    void Awake()
    {
        HasHitboxes = GetComponentInChildren<Hitbox>(true) != null;
    }

    public void Setup(EnemyData enemyData)
    {
        data = enemyData;
        maxHealth = data.maxHealth;
        currentHealth = maxHealth;
        limbHealth[0] = limbHealth[1] = data.armHealth;
        limbHealth[2] = limbHealth[3] = data.legHealth;
    }

    // ---------- Save ----------

    public void WriteTo(SavedEnemy save)
    {
        save.health = currentHealth;
        save.limbHealth = (float[])limbHealth.Clone();
        save.crippled = (bool[])crippled.Clone();
    }

    // Brings back the saved wounds (after Setup). Doesn't raise Crippled: the brain puts a crippled leg
    // straight on the floor instead of playing the fall again
    public void Restore(SavedEnemy save)
    {
        currentHealth = Mathf.Min(save.health, maxHealth);
        if (save.limbHealth != null && save.limbHealth.Length == limbHealth.Length)
        {
            save.limbHealth.CopyTo(limbHealth, 0);
        }
        if (save.crippled != null && save.crippled.Length == crippled.Length)
        {
            save.crippled.CopyTo(crippled, 0);
        }
    }

    public bool IsCrippled(BodyPart part)
    {
        int limb = LimbIndex(part);
        return limb >= 0 && crippled[limb];
    }

    public void TakeDamage(float amount)
    {
        TakeHit(amount, BodyPart.Torso);
    }

    public void TakeHit(float amount, BodyPart part)
    {
        TakeHit(amount, part, transform.position, Vector3.zero);
    }

    public void TakeHit(float amount, BodyPart part, Vector3 point, Vector3 direction)
    {
        if (currentHealth <= 0f)
        {
            return;
        }

        float damage = amount * Multiplier(part);
        currentHealth -= damage;
        Debug.Log($"{name} hit in the {part}: {damage} damage ({currentHealth}/{maxHealth})");
        Damaged?.Invoke(part, damage, point, direction);

        if (currentHealth <= 0f)
        {
            Died?.Invoke();
            Destroy(gameObject);
            return;
        }

        int limb = LimbIndex(part);
        if (limb >= 0 && !crippled[limb])
        {
            limbHealth[limb] -= damage;
            if (limbHealth[limb] <= 0f)
            {
                crippled[limb] = true;
                Debug.Log($"{name}: {part} crippled");
                Crippled?.Invoke(part);
            }
        }
    }

    static int LimbIndex(BodyPart part)
    {
        switch (part)
        {
            case BodyPart.LeftArm:
                return 0;
            case BodyPart.RightArm:
                return 1;
            case BodyPart.LeftLeg:
                return 2;
            case BodyPart.RightLeg:
                return 3;
            default:
                return -1;
        }
    }

    float Multiplier(BodyPart part)
    {
        if (data == null)
        {
            return 1f;
        }
        switch (part)
        {
            case BodyPart.Head:
                return data.headMultiplier;
            case BodyPart.LeftArm:
            case BodyPart.RightArm:
                return data.armMultiplier;
            case BodyPart.LeftLeg:
            case BodyPart.RightLeg:
                return data.legMultiplier;
            default:
                return data.torsoMultiplier;
        }
    }
}
