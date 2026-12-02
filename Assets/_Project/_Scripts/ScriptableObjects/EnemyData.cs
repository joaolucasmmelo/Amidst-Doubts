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
    // Each body part has its own health, in damage after its multiplier.
    // Shots to empty a part = health / (weapon damage x multiplier). Together they're the enemy's whole health
    [Header("Head")]
    [Tooltip("Damage the head takes before it bursts, killing on the spot")]
    public float headHealth = 40f;
    [Tooltip("Weapon damage x this on a head hit")]
    public float headMultiplier = 3f;

    [Header("Torso")]
    [Tooltip("Damage the torso takes before the enemy dies")]
    public float torsoHealth = 50f;
    [Tooltip("Weapon damage x this on a torso hit")]
    public float torsoMultiplier = 1f;

    [Header("Arms")]
    [Tooltip("Damage an arm takes before it comes off")]
    public float armHealth = 20f;
    [Tooltip("Weapon damage x this on an arm hit")]
    public float armMultiplier = 0.5f;
    [Tooltip("Attack damage multiplier for each arm lost")]
    [Range(0f, 1f)] public float crippledArmDamage = 0.6f;

    [Header("Legs")]
    [Tooltip("Damage a leg takes before it comes off (the enemy falls and crawls)")]
    public float legHealth = 20f;
    [Tooltip("Weapon damage x this on a leg hit")]
    public float legMultiplier = 0.5f;

    [Header("Arms and legs")]
    [Tooltip("Part of the damage on an arm or leg that also hurts the torso. 0 = shooting limbs never kills, 1 = full damage")]
    [Range(0f, 1f)] public float limbDamageToTorso = 0.25f;

    // The whole of it: torso + head + each arm and leg
    public float TotalHealth => torsoHealth + headHealth + 2f * armHealth + 2f * legHealth;

    [Header("Death (EnemyRagdoll)")]
    [Tooltip("Speed (m/s) the killing shot gives the body part it hit, along the shot")]
    public float deathImpulse = 4f;
    [Tooltip("Seconds before a corpse is removed. 0 = stays")]
    public float corpseLifetime = 0f;
    [Tooltip("Pieces a bursting head flies apart into")]
    public int headGibCount = 10;

    [Header("Hit slow and knockback")]
    [Tooltip("Fraction of its speed lost on a leg hit (stacks)")]
    [Range(0f, 1f)] public float legHitSlow = 0.5f;
    [Tooltip("Fraction of its speed lost on a torso hit (stacks)")]
    [Range(0f, 1f)] public float torsoHitSlow = 0.15f;
    [Tooltip("Fraction of its speed lost on a head hit (the head shot throws it back instead)")]
    [Range(0f, 1f)] public float headHitSlow = 0f;
    [Tooltip("Fraction of its speed lost on an arm hit")]
    [Range(0f, 1f)] public float armHitSlow = 0f;
    [Tooltip("Most of its speed hits can take away together")]
    [Range(0f, 1f)] public float hitSlowMax = 0.8f;
    [Tooltip("Fraction of speed won back per second")]
    public float hitSlowRecovery = 0.8f;
    [Tooltip("Head shot: speed (m/s) it's thrown back with, along the shot. 0 = no knockback")]
    public float headKnockback = 1.5f;
    [Tooltip("Seconds the knockback lasts, slowing down to a stop (distance = speed x time / 2)")]
    public float headKnockbackTime = 0.4f;
    [Tooltip("Leg shot: speed (m/s) it staggers back with, along the shot. 0 = no knockback")]
    public float legKnockback = 0.8f;
    [Tooltip("Seconds the leg knockback lasts (it can't start an attack meanwhile)")]
    public float legKnockbackTime = 0.35f;

    [Header("Crawling (after a leg gives out)")]
    [Tooltip("Crawling speed in m/s with three limbs left (scaled by the individual's gait speed). " +
             "Each other limb lost takes a third of it away: with none left it can't crawl at all")]
    public float crawlSpeed = 0.35f;
    [Tooltip("Seconds from standing to lying on the floor. The body speeds up as it goes down, like a real fall")]
    public float fallTime = 0.8f;
    [Tooltip("Seconds lying still after hitting the floor, before it starts crawling")]
    public float fallLieTime = 0.5f;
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

    [Header("Hearing and memory")]
    [Tooltip("Seconds it keeps knowing where the player really is after losing sight of them (or after hearing or being shot by them)")]
    public float trackingTime = 1.5f;
    [Tooltip("Multiplies how far it hears every noise (1 = normal)")]
    public float hearing = 1f;
    [Tooltip("Part of a noise's range left through walls")]
    [Range(0f, 1f)] public float hearingThroughWalls = 0.5f;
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
    [Tooltip("The lunge stops this far (meters, center to center) from a player standing on its line, so it never runs into them")]
    public float attackStopGap = 0.6f;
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
    [Tooltip("Meters per second a door leaf slides this enemy out of its way (instead of teleporting it)")]
    public float doorShoveSpeed = 2.5f;

    [Header("Clip speeds (EnemyAnimator)")]
    [Tooltip("Meters per second the crawl clip covers at normal playback. Tune until the hands stop sliding")]
    public float crawlClipSpeed = 0.4f;
    [Tooltip("Crawl playback rate while not moving (slow squirming instead of freezing)")]
    public float crawlIdleRate = 0.15f;
    [Tooltip("Playback speed of the attack clip. Tune so the hands strike during the lunge's hit window")]
    public float attackClipSpeed = 1f;
    [Tooltip("Playback speed of the bite clip while holding the player. Tune so the bite lands when the damage does (grabBiteDelay)")]
    public float biteClipSpeed = 1f;
    [Tooltip("Playback speed of the crawling attack clip. Tune so the bite lands in the lunge's hit window")]
    public float crawlAttackClipSpeed = 1f;

    [Header("Dismember (EnemyDismember)")]
    [Tooltip("Speed (m/s) a piece flies off with, along the shot")]
    public float pieceSpeed = 2.5f;
    [Tooltip("Seconds before a fallen piece is removed. 0 = stays")]
    public float pieceLifetime = 60f;
    public float armMass = 3f;
    public float legMass = 8f;
    public float headMass = 5f;
    [Tooltip("Blood drops in the burst when a piece comes off")]
    public int bloodBurstCount = 45;
    [Tooltip("Seconds the stump keeps dripping")]
    public float bloodDripTime = 3f;
    [Tooltip("Blood drops a bullet hit sprays out (more for bigger hits, up to double). 0 = none")]
    public int bloodHitCount = 14;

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
    [Tooltip("Crawling: meters in front of it the player is held at (the head is far ahead of the body on the floor)")]
    public float crawlGrabHoldDistance = 0.9f;
    [Tooltip("Crawling (no bite clip): seconds it keeps holding after the teeth land")]
    public float crawlBiteHoldTime = 0.8f;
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
