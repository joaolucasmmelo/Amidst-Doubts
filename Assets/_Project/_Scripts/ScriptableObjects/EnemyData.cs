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

    [Header("Hit slow")]
    [Tooltip("Fraction of its speed lost on each hit (stacks)")]
    [Range(0f, 1f)] public float hitSlow = 0.4f;
    [Tooltip("Most of its speed hits can take away together")]
    [Range(0f, 1f)] public float hitSlowMax = 0.8f;
    [Tooltip("Fraction of speed won back per second")]
    public float hitSlowRecovery = 0.8f;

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
    [Tooltip("Player this close (meters, flat) and in sight: the attack starts")]
    public float attackRange = 1.6f;
    public float attackDamage = 10f;
    [Tooltip("Seconds after recovering before it can attack again")]
    public float attackCooldown = 1.2f;

    [Header("Attack: lunge (wind-up, lunge with the direction locked, recover)")]
    [Tooltip("Only starts the attack once its body faces the player within this angle (turns toward them first)")]
    [Range(0f, 90f)] public float attackStartAngle = 20f;
    [Tooltip("Seconds of warning: stops and keeps turning toward the player, then the direction locks")]
    public float attackWindupTime = 0.8f;
    [Tooltip("Seconds the lunge lasts (longer = slower, heavier lunge)")]
    public float attackLungeTime = 0.9f;
    [Tooltip("Meters covered by the lunge (speeds up from standing, brakes at the end)")]
    public float attackLungeDistance = 0.8f;
    [Tooltip("Meters covered by the lunge while crawling")]
    public float crawlLungeDistance = 0.3f;
    [Tooltip("Part of the lunge (0-1) when it can hit")]
    [Range(0f, 1f)] public float attackHitStart = 0.5f;
    [Range(0f, 1f)] public float attackHitEnd = 1f;
    [Tooltip("Hits only a player this close (meters, flat) at that moment...")]
    public float attackReach = 1f;
    [Tooltip("...and within this angle of the locked lunge direction (stepping aside dodges it)")]
    [Range(0f, 90f)] public float attackHitAngle = 30f;
    [Tooltip("Seconds stuck in place after a hit")]
    public float attackRecoverTime = 0.8f;
    [Tooltip("Seconds stuck in place after a miss (the opening to punish it)")]
    public float attackMissRecoverTime = 1.4f;

    [Header("Doors")]
    [Tooltip("Damage dealt to a door per bash, separate from attack damage")]
    public float doorDamage = 10f;
    [Tooltip("Seconds between bashes")]
    public float bashCooldown = 1f;
    [Tooltip("Seconds bashing a door before giving up")]
    public float bashGiveUpTime = 10f;

    [Header("Attack: grab (a lunge that connects grabs instead of hitting)")]
    [Tooltip("Off = the lunge just deals attackDamage")]
    public bool grabOnHit = true;
    [Tooltip("Seconds into the hold when the teeth land (the damage). Pressing Interact before that escapes unhurt")]
    public float grabBiteDelay = 1.2f;
    public float grabBiteDamage = 35f;
    [Tooltip("The hold lasts until the bite animation ends; this caps it in case there is no animation")]
    public float grabMaxTime = 5f;
    [Tooltip("Meters in front of the enemy the player is held at")]
    public float grabHoldDistance = 0.7f;
    [Tooltip("Meters the player is shoved back when let go (after the bite or breaking free)")]
    public float grabReleasePush = 0.8f;

    [Header("Sounds")]
    [Tooltip("One is picked at random when an attack winds up (empty = silent)")]
    public AudioClip[] attackGrowls;
    [Range(0f, 1f)] public float growlVolume = 1f;
    [Tooltip("Growls are heard up to this far (meters)")]
    public float growlDistance = 15f;

    [Header("Capabilities")]
    public EnemyCapabilities capabilities;

    public bool Can(EnemyCapabilities capability)
    {
        return (capabilities & capability) == capability;
    }
}
