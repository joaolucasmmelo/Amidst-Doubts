using System;
using System.Collections.Generic;
using UnityEngine;

// A boss's health: one pool, no limbs to cripple or sever. Shots come through its BossHitZones (built on the
// model's bones at start, plus the weak point placed in the prefab): body hits use BossData.bodyMultiplier, weak
// point hits the weak point's own multiplier. Damage without a zone (other sources) counts as the body
public class BossHealth : MonoBehaviour, IDamageable
{
    [Tooltip("Health of this boss. Each pistol shot does 10 on the body (times the weak point's multiplier there)")]
    [SerializeField, Min(1f)] float maxHealth = 1500f;

    float health;
    BossData data;
    bool built;
    readonly List<BossHitZone> weakPoints = new();

    // Damage actually taken, hit point, shot direction (zero = unknown) and whether it was the weak point
    public event Action<float, Vector3, Vector3, bool> Damaged;
    // Health reached 0: hit point and shot direction of the killing blow
    public event Action<Vector3, Vector3> Died;

    public float Health => health;
    public float MaxHealth => maxHealth;
    public bool IsDead => built && health <= 0f;
    // With hit zones the root capsule only blocks movement: shots pass through it to the zones (PlayerShooting)
    public bool HasHitZones { get; private set; }

    public void Setup(BossData bossData)
    {
        data = bossData;
        health = maxHealth;
        built = true;
        BuildBodyZones();
    }

    // Zones announce themselves from their Awake (the weak point in the prefab, the ones built here)
    public void Register(BossHitZone zone)
    {
        HasHitZones = true;
        if (zone.IsWeakPoint && !weakPoints.Contains(zone))
        {
            weakPoints.Add(zone);
        }
    }

    public void TakeDamage(float amount)
    {
        Apply(amount, false, transform.position, Vector3.zero);
    }

    public void TakeHit(float amount, BossHitZone zone, Vector3 point, Vector3 direction)
    {
        bool weak = zone != null && (zone.IsWeakPoint || WeakPointAt(point) != null);
        float multiplier = weak
            ? (zone.IsWeakPoint ? zone.Multiplier : WeakPointAt(point).Multiplier)
            : (zone != null ? zone.Multiplier : 1f);
        Apply(amount * multiplier, weak, point, direction);
    }

    void Apply(float amount, bool weak, Vector3 point, Vector3 direction)
    {
        if (!built || health <= 0f || amount <= 0f)
        {
            return;
        }
        // The body multiplier applies to everything but the weak point
        float damage = weak ? amount : amount * (data != null ? data.bodyMultiplier : 1f);
        health -= damage;
        Debug.Log($"{name} hit{(weak ? " in the WEAK POINT" : "")}: {damage} damage ({Mathf.Max(0f, health)}/{MaxHealth})");
        Damaged?.Invoke(damage, point, direction, weak);

        if (health <= 0f)
        {
            health = 0f;
            Died?.Invoke(point, direction);
        }
    }

    BossHitZone WeakPointAt(Vector3 point)
    {
        foreach (BossHitZone weakPoint in weakPoints)
        {
            if (weakPoint != null && weakPoint.Contains(point))
            {
                return weakPoint;
            }
        }
        return null;
    }

    // Turns every zone off (dead: shots hit the ragdoll's colliders, which do nothing)
    public void DisableZones()
    {
        foreach (BossHitZone zone in GetComponentsInChildren<BossHitZone>())
        {
            zone.gameObject.SetActive(false);
        }
        HasHitZones = false;
    }

    // ---------- Save ----------

    public void WriteTo(SavedEnemy save)
    {
        save.health = health;
    }

    // Brings back the saved wounds (after Setup): the boss never heals
    public void Restore(SavedEnemy save)
    {
        if (save.health > 0f)
        {
            health = Mathf.Min(save.health, MaxHealth);
        }
    }

    // ---------- Hit zones ----------

    // Capsules along the Humanoid bones (torso, head, arms, legs), sized by BossData
    void BuildBodyZones()
    {
        Animator animator = GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman)
        {
            Debug.LogWarning($"{name}: no Humanoid Animator, shots hit the root collider instead of hit zones", this);
            return;
        }
        Transform Bone(HumanBodyBones bone) => animator.GetBoneTransform(bone);

        Transform hips = Bone(HumanBodyBones.Hips);
        Transform chest = Bone(HumanBodyBones.UpperChest) ?? Bone(HumanBodyBones.Chest) ?? Bone(HumanBodyBones.Spine);
        Transform neck = Bone(HumanBodyBones.Neck);
        Transform head = Bone(HumanBodyBones.Head);

        if (hips != null && chest != null)
        {
            BossHitZone.CreateCapsule(hips, chest, data.torsoZoneRadius, "HitZone_Belly");
        }
        if (chest != null && (neck != null || head != null))
        {
            BossHitZone.CreateCapsule(chest, neck != null ? neck : head, data.torsoZoneRadius, "HitZone_Chest");
        }
        if (head != null)
        {
            BossHitZone.CreateSphere(head, data.headZoneRadius, transform.up * data.headZoneRadius * 0.8f, "HitZone_Head");
        }

        foreach ((HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones end, float radius, string zoneName) in new[]
        {
            (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, data.armZoneRadius, "ArmL"),
            (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, data.armZoneRadius, "ArmR"),
            (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, data.legZoneRadius, "LegL"),
            (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, data.legZoneRadius, "LegR"),
        })
        {
            Transform upperBone = Bone(upper), lowerBone = Bone(lower), endBone = Bone(end);
            if (upperBone == null || lowerBone == null)
            {
                continue;
            }
            BossHitZone.CreateCapsule(upperBone, lowerBone, radius, $"HitZone_{zoneName}_Upper");
            if (endBone != null)
            {
                BossHitZone.CreateCapsule(lowerBone, endBone, radius * 0.85f, $"HitZone_{zoneName}_Lower");
            }
        }
    }
}
