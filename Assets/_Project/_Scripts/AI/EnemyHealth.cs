using System;
using UnityEngine;

// Enemy health, one pool per body part (EnemyData): hits come through the Hitboxes on its bones, scaled by the
// part's multiplier; damage without a part (no hitboxes, other sources) goes to the torso.
//   torso: at 0 it dies
//   head: at 0 the head bursts and it dies on the spot
//   arms and legs: at 0 the limb comes off (EnemyDismember): Crippled then Severed, in that order (a lost leg drops
//   it to crawl); only limbDamageToTorso of a limb hit reaches the torso, so shooting limbs kills slowly or never
public class EnemyHealth : MonoBehaviour, IDamageable
{
    float torsoHealth;
    bool dead;
    EnemyData data;
    // Left arm, right arm, left leg, right leg
    readonly float[] limbHealth = new float[4];
    readonly bool[] crippled = new bool[4];
    readonly bool[] severed = new bool[4];
    float headHealth;

    // Part hit, damage actually taken (after the multiplier), hit point and shot direction
    // (direction zero = unknown, e.g. damage from something that isn't a shot)
    public event Action<BodyPart, float, Vector3, Vector3> Damaged;
    // An arm or leg just stopped working
    public event Action<BodyPart> Crippled;
    // An arm or leg just came off: part, hit point and shot direction (always after Crippled)
    public event Action<BodyPart, Vector3, Vector3> Severed;
    // Dead: part, hit point and direction of the killing blow, and whether the head burst.
    // Without listeners (no EnemyRagdoll) the enemy is simply removed
    public event Action<BodyPart, Vector3, Vector3, bool> Died;
    // Health reached 0, raised first whatever happens next (the save remembers it as dead)
    public event Action Killed;

    // Torso health (what kills it, with the head) and its starting value
    public float Health => torsoHealth;
    public float MaxHealth => data != null ? data.torsoHealth : 0f;
    // Everything left: torso + head + limbs until they come off
    public float TotalHealth
    {
        get
        {
            float total = Mathf.Max(0f, torsoHealth) + Mathf.Max(0f, headHealth);
            for (int i = 0; i < 4; i++)
            {
                total += Mathf.Max(0f, limbHealth[i]);
            }
            return total;
        }
    }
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
        torsoHealth = data.torsoHealth;
        limbHealth[0] = limbHealth[1] = data.armHealth;
        limbHealth[2] = limbHealth[3] = data.legHealth;
        headHealth = data.headHealth;
    }

    // ---------- Save ----------

    public void WriteTo(SavedEnemy save)
    {
        save.health = torsoHealth;
        save.headHealth = headHealth;
        save.limbHealth = (float[])limbHealth.Clone();
        save.crippled = (bool[])crippled.Clone();
        save.severed = (bool[])severed.Clone();
    }

    // Brings back the saved wounds (after Setup). Doesn't raise Crippled or Severed: the brain puts a crippled
    // leg straight on the floor and hides the lost limbs instead of playing the fall and the cut again
    public void Restore(SavedEnemy save)
    {
        torsoHealth = Mathf.Min(save.health, MaxHealth);
        if (save.headHealth >= 0f && data != null)
        {
            headHealth = Mathf.Min(save.headHealth, data.headHealth);
        }
        if (save.severed != null && save.severed.Length == severed.Length)
        {
            save.severed.CopyTo(severed, 0);
        }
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

    public bool IsDead => dead;
    public bool HeadBurst { get; private set; }

    public bool IsSevered(BodyPart part)
    {
        int limb = LimbIndex(part);
        return limb >= 0 && severed[limb];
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
        if (dead)
        {
            return;
        }

        float damage = amount * Multiplier(part);
        Damaged?.Invoke(part, damage, point, direction);

        int limb = LimbIndex(part);
        if (part == BodyPart.Head)
        {
            headHealth -= damage;
            Debug.Log($"{name} hit in the head: {damage} damage (head {headHealth}/{data?.headHealth})");
            if (headHealth <= 0f)
            {
                HeadBurst = true;
                Debug.Log($"{name}: head burst");
                Die(part, point, direction);
            }
            return;
        }

        if (limb >= 0)
        {
            HitLimb(limb, part, damage, point, direction);
            damage *= data != null ? data.limbDamageToTorso : 1f;
            if (damage <= 0f)
            {
                return;
            }
        }

        torsoHealth -= damage;
        Debug.Log($"{name} hit in the {part}: {damage} to the torso ({torsoHealth}/{MaxHealth})");
        if (torsoHealth <= 0f)
        {
            Die(part, point, direction);
        }
    }

    // The limb's own health: at 0 it's lost and comes off (Crippled first, for what reacts to losing it, then Severed)
    void HitLimb(int limb, BodyPart part, float damage, Vector3 point, Vector3 direction)
    {
        if (severed[limb])
        {
            return;
        }
        limbHealth[limb] -= damage;
        Debug.Log($"{name} hit in the {part}: {damage} damage ({part} {limbHealth[limb]})");
        if (limbHealth[limb] > 0f)
        {
            return;
        }
        crippled[limb] = true;
        severed[limb] = true;
        Debug.Log($"{name}: {part} severed");
        Crippled?.Invoke(part);
        Severed?.Invoke(part, point, direction);
    }

    void Die(BodyPart part, Vector3 point, Vector3 direction)
    {
        dead = true;
        Debug.Log($"{name} died ({part}{(HeadBurst ? ", head burst" : "")})");
        Killed?.Invoke();
        SoundBank.Play(Sounds.HollowDeath, transform.position + Vector3.up * 1.2f, 1f);
        if (Died == null)
        {
            Destroy(gameObject);
            return;
        }
        Died.Invoke(part, point, direction, HeadBurst);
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
