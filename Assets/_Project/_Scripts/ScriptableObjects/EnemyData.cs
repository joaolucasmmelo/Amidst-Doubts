using System;
using UnityEngine;

[Flags]
public enum EnemyCapabilities
{
    None = 0,
    // Opens doors like the player instead of bashing them
    OpenDoors = 1 << 0,
}

// Stats shared by every enemy of one type (one asset per type, e.g. HollowData)
[CreateAssetMenu(fileName = "EnemyData", menuName = "Amidst Doubts/Enemy Data")]
public class EnemyData : ScriptableObject
{
    [Header("Health")]
    public float maxHealth = 50f;

    [Header("Damage Zones")]
    [Tooltip("Damage multiplier for hits on each body part (Hitboxes on the bones)")]
    public float headMultiplier = 3f;
    public float torsoMultiplier = 1f;
    public float armMultiplier = 0.5f;
    public float legMultiplier = 0.5f;

    [Header("Limbs")]
    [Tooltip("Damage (after the multiplier) an arm takes before it stops working and hangs dead")]
    public float armHealth = 20f;
    [Tooltip("Damage (after the multiplier) a leg takes before it gives out (the enemy falls and crawls)")]
    public float legHealth = 20f;
    [Tooltip("Attack damage multiplier for each useless arm")]
    [Range(0f, 1f)] public float crippledArmDamage = 0.6f;

    [Header("Crawling (after a leg gives out)")]
    [Tooltip("Crawling speed in m/s (scaled by the individual's gait speed)")]
    public float crawlSpeed = 0.35f;
    public float crawlEyeHeight = 0.4f;
    public float crawlAttackRange = 1f;
    [Tooltip("Height of the movement capsule while lying on the floor")]
    public float crawlColliderHeight = 0.6f;

    [Header("Movement")]
    public float moveSpeed = 3f;

    [Header("Vision")]
    public float viewDistance = 15f;
    [Range(0f, 360f)] public float viewAngle = 100f;
    public float eyeHeight = 1.6f;
    [Tooltip("Seconds without seeing the player before the chase turns into a search")]
    public float loseInterestTime = 5f;
    [Tooltip("Player farther than this (straight line, meters) makes the enemy give up and go home")]
    public float giveUpDistance = 30f;

    [Header("Search")]
    [Tooltip("Seconds looking around at each spot searched")]
    public float searchLookTime = 3f;
    [Tooltip("Rooms checked after the spot where the player was last seen, before going home")]
    public int searchRooms = 2;
    [Tooltip("Player leaving the room up to this many seconds after being lost is followed (heard leaving)")]
    public float trailTime = 3f;

    [Header("Territory")]
    [Tooltip("Seconds waiting at the passage the player left its territory through, before going home")]
    public float borderWaitTime = 8f;

    [Header("Attack")]
    public float attackRange = 1.6f;
    public float attackDamage = 10f;
    [Tooltip("Seconds between attacks")]
    public float attackCooldown = 1.2f;

    [Header("Doors")]
    [Tooltip("Damage dealt to a door per bash, separate from attack damage")]
    public float doorDamage = 10f;
    [Tooltip("Seconds between bashes")]
    public float bashCooldown = 1f;
    [Tooltip("Seconds bashing a door before giving up")]
    public float bashGiveUpTime = 10f;

    [Header("Capabilities")]
    public EnemyCapabilities capabilities;

    public bool Can(EnemyCapabilities capability)
    {
        return (capabilities & capability) == capability;
    }
}
