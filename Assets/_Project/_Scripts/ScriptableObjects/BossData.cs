using UnityEngine;

// Stats of one boss type (one asset per boss, e.g. FirstBossData). Kept apart from EnemyData: bosses have their own
// brain (BossBrain) and only share the world systems (rooms, passages, doors, noise, save) with the regular enemies
[CreateAssetMenu(fileName = "BossData", menuName = "Amidst Doubts/Boss Data")]
public class BossData : ScriptableObject
{
    // The boss's health itself is set on its BossHealth component (Inspector), per boss
    [Header("Damage")]
    [Tooltip("Damage multiplier of shots anywhere on the body. The weak point uses its own (BossHitZone on the WeakPoint object)")]
    public float bodyMultiplier = 1f;
    [Tooltip("Seconds it reels after a weak point hit: stops, and an attack still being aimed is lost. 0 = no reaction")]
    public float weakPointStagger = 0.8f;
    [Tooltip("Seconds before the next weak point hit can stagger it again (it can't be stun-locked)")]
    public float staggerCooldown = 3f;

    [Header("Hit zones (built on the model's bones at start; radius in meters)")]
    public float torsoZoneRadius = 0.32f;
    public float headZoneRadius = 0.2f;
    public float armZoneRadius = 0.12f;
    public float legZoneRadius = 0.15f;

    [Header("Death (BossRagdoll)")]
    [Tooltip("Speed the killing shot gives the body part it hit")]
    public float deathImpulse = 2.5f;
    [Tooltip("Ragdoll mass compared to a regular body (heavier = falls with more weight)")]
    public float ragdollMassScale = 2.5f;
    [Tooltip("Seconds the corpse stays. 0 = forever")]
    public float corpseLifetime = 0f;

    [Header("Movement (m/s, degrees/s)")]
    public float patrolSpeed = 1.1f;
    public float searchSpeed = 1.6f;
    public float chaseSpeed = 2.4f;
    [Tooltip("How fast it gets up to speed and slows down (m/s²)")]
    public float acceleration = 3f;
    [Tooltip("Turning while walking (degrees/s)")]
    public float turnSpeed = 140f;
    [Tooltip("Turning standing still (degrees/s): the turn clips step around at this pace. Lower = heavier")]
    public float turnInPlaceSpeed = 70f;
    [Tooltip("Degrees per second² to reach the turn speed (and to brake the turn)")]
    public float turnAcceleration = 300f;
    [Tooltip("Meters per second the walk clip covers at normal playback. Tune until the feet stop sliding")]
    public float walkClipSpeed = 1.2f;

    [Header("Turn clips (BossAnimator)")]
    [Tooltip("Degrees each turn clip turns the body over its length (FBossTurnLeft45 / Right45 = 45). " +
             "With it the clips play at the pace the body really turns, so the feet don't slide")]
    public float turnClipAngle = 45f;
    [Tooltip("Turning speed (degrees/s) at which the turn clip fully replaces the idle. Lower = steps sooner on small turns")]
    public float turnBlendRate = 25f;
    [Tooltip("Fastest the turn clips may play (x normal), so a quick turn doesn't look frantic")]
    public float maxTurnPlayback = 2.5f;

    [Header("Vision")]
    public float viewDistance = 28f;
    [Tooltip("Width of the vision cone in degrees")]
    public float viewAngle = 160f;
    [Tooltip("Height of the eyes above the feet")]
    public float eyeHeight = 1.85f;
    [Tooltip("Within this distance it notices the player in any direction, behind it too (still needs a clear line)")]
    public float senseRadius = 5f;

    [Header("Hearing and memory")]
    [Tooltip("Hearing range multiplier: 1 = a regular enemy, higher hears from further away")]
    public float hearing = 1.8f;
    [Tooltip("Part of the hearing range that still carries through walls (0 = walls block all, 1 = walls don't matter)")]
    [Range(0f, 1f)] public float hearingThroughWalls = 0.6f;
    [Tooltip("Noises that only carry in their own room (steps, shots) still reach it this many rooms away. " +
             "0 = same room only (like the Hollow), 1 = also the rooms next to it")]
    [Min(0)] public int hearingRoomReach = 1;
    [Tooltip("A shot passing or landing this close to it (meters) gives the shooter away, however far they are")]
    public float shotNoticeRadius = 4f;
    [Tooltip("Seconds it keeps knowing where the player really is after losing sight (a little cheating)")]
    public float trackingTime = 4f;
    [Tooltip("Seconds without seeing the player before it stops the chase and starts searching")]
    public float loseInterestTime = 10f;

    [Header("Search (after losing the player)")]
    [Tooltip("Rooms it checks after the spot it lost the player at, before going back to its patrol")]
    public int searchRooms = 3;
    [Tooltip("Seconds it looks around at each search spot")]
    public float searchLookTime = 4f;
    [Tooltip("Seconds after losing the player in which their passage crossings still count as a trail")]
    public float trailTime = 4f;

    [Header("Patrol")]
    [Tooltip("Chance to look around on arriving in a room; otherwise it just stands still for a while")]
    [Range(0f, 1f)] public float lookAroundChance = 0.6f;
    [Tooltip("Seconds it looks around in a room (random between x and y)")]
    public Vector2 lookAroundTime = new Vector2(3f, 6f);
    [Tooltip("Seconds it stands still in a room (random between x and y)")]
    public Vector2 pauseTime = new Vector2(2f, 5f);
    [Tooltip("How far from the room's center the spot it walks to can be (a different spot each visit)")]
    public float roomSpotSpread = 3f;
    [Tooltip("Rooms visited lately that it avoids picking again (when there are other options)")]
    public int recentRoomMemory = 2;

    [Header("Attack: heavy blow (plays the Attack clip)")]
    [Tooltip("Starts an attack when the player is this close")]
    public float attackRange = 2.2f;
    [Tooltip("Hits if the player is within this distance when the blow lands")]
    public float attackReach = 2.6f;
    [Tooltip("Hits if the player is within this angle (each side) of where it faces when the blow lands")]
    public float attackHitAngle = 55f;
    [Tooltip("Playback speed of the attack clip. Times below are in clip seconds, so they follow it")]
    public float attackClipSpeed = 1f;
    [Tooltip("Clip seconds it keeps turning toward the player before the blow locks its direction")]
    public float attackAimTime = 0.9f;
    [Tooltip("Clip seconds when the blow can hit (window start and end). Tune to the clip")]
    public float attackHitStart = 1.1f;
    public float attackHitEnd = 1.5f;
    [Tooltip("Clip seconds the whole attack takes. 0 = the clip's own length")]
    public float attackDuration = 0f;
    [Tooltip("Meters it steps forward during the hit window")]
    public float attackLunge = 0.6f;
    [Tooltip("Seconds after an attack before the next one")]
    public float attackCooldown = 1.5f;
    [Tooltip("Lives the player loses per blow")]
    [Min(1)] public int livesPerHit = 2;
    [Tooltip("Meters the blow throws the player back, and over how many seconds")]
    public float hitPushDistance = 1.8f;
    public float hitPushTime = 0.25f;

    [Header("Doors")]
    [Tooltip("Damage per blow to a closed door (doors open when their health runs out)")]
    public float doorDamage = 50f;
    public float bashCooldown = 1.3f;
    [Tooltip("Seconds bashing a door before it gives up on it")]
    public float bashGiveUpTime = 15f;

    [Header("Sounds")]
    [Tooltip("Played when it spots the player after being calm")]
    public AudioClip[] roars;
    public AudioClip[] attackGrunts;
    [Range(0f, 1f)] public float voiceVolume = 1f;
    [Tooltip("Meters the voice carries")]
    public float voiceDistance = 25f;
}
