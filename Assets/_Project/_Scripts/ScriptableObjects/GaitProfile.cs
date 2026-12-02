using UnityEngine;

public enum GaitSide
{
    None,
    Left,
    Right,
}

// How one kind of enemy walks: every number of the procedural walk (EnemyLegs + EnemyBody) plus the
// traits that make it its own (dragging a foot, limping, uneven rhythm, stumbling, posture, tremor).
// One asset per archetype (e.g. HollowGait). Defaults are a plain human walk; the context menu
// "Apply Hollow Preset" fills in the Hollow's zombie walk. Each enemy walks a CreateIndividual copy,
// so two of the same archetype never walk exactly alike
[CreateAssetMenu(fileName = "GaitProfile", menuName = "Amidst Doubts/Gait Profile")]
public class GaitProfile : ScriptableObject
{
    [Header("Stance")]
    [Tooltip("Extra distance each foot is set apart from the bind pose, in meters")]
    public float stanceWidth = 0f;
    [Tooltip("Moves both feet forward (or back, negative) from the bind pose, in meters")]
    public float stanceForward = 0f;

    [Header("Steps")]
    [Tooltip("A planted foot steps when the body is this far (m) from where the foot should be")]
    public float stepDistance = 0.3f;
    [Tooltip("A planted foot steps when the body has turned this many degrees away from it")]
    public float stepAngle = 35f;
    [Tooltip("Seconds a step takes at most (shorter when walking fast)")]
    public float stepDuration = 0.35f;
    [Tooltip("How high the foot lifts in the middle of a step, in meters")]
    public float stepHeight = 0.12f;
    [Tooltip("How far ahead the foot lands, in seconds of the body's velocity. Bigger = longer strides")]
    public float stepLead = 0.25f;
    [Tooltip("After stopping for this long, a foot that is a bit off steps back under the body")]
    public float settleDelay = 0.3f;
    [Tooltip("How far off (m) a foot has to be to settle")]
    public float settleDistance = 0.06f;

    [Header("Foot roll")]
    [Tooltip("Degrees the toes point down as the foot pushes off (heel lifts first)")]
    public float toeOffAngle = 25f;
    [Tooltip("Degrees the toes point up when the heel strikes the ground")]
    public float heelStrikeAngle = 15f;
    [Tooltip("Seconds the foot takes to go flat after the heel strikes")]
    public float landTime = 0.12f;

    [Header("Leg limits")]
    [Tooltip("Farthest (m) the ankle may get in front of its rest spot under the hip. Past it the foot is held in")]
    public float maxFootForward = 0.45f;
    [Tooltip("Farthest (m) the ankle may trail behind its rest spot. A planted foot that gets there steps right away")]
    public float maxFootBack = 0.4f;
    [Tooltip("Most the leg may straighten, as a fraction of its full length (thigh + shin). 1 = knee locked straight")]
    [Range(0.8f, 1f)] public float maxExtension = 0.97f;

    [Header("Hips")]
    [Tooltip("Speed (m/s) at which the body moves fully. Slower = everything scaled down")]
    public float fullMotionSpeed = 1f;
    [Tooltip("How far (m) the hips sink with both feet down")]
    public float bobHeight = 0.03f;
    [Tooltip("How far (m) the hips shift toward the planted foot")]
    public float swayWidth = 0.035f;
    [Tooltip("Seconds the sideways shift takes to follow (bigger = softer, more delayed)")]
    public float swaySmoothTime = 0.12f;
    [Tooltip("Degrees the hips turn with the leg going forward")]
    public float hipTwist = 6f;
    [Tooltip("Degrees the hips drop on the side of the lifted leg")]
    public float hipDrop = 4f;
    [Tooltip("How much the torso rocks with the hips' tilt: 0 = the chest stays upright, 1 = the whole body tilts with " +
             "the hips, 2 = twice that (a waddling, always-about-to-fall sway; the head swings side to side)")]
    [Range(0f, 2f)] public float bodyRock = 0f;

    [Header("Spine")]
    [Tooltip("How much of the hip twist the spine turns back (1 = shoulders stay square)")]
    [Range(0f, 1.5f)] public float counterTwist = 0.8f;
    [Tooltip("Degrees of forward lean per m/s of speed")]
    public float leanPerSpeed = 4f;
    [Tooltip("Degrees of lean per m/s² (forward when speeding up, back when braking)")]
    public float leanPerAcceleration = 3f;
    [Tooltip("Max lean from acceleration, in degrees")]
    public float maxAccelerationLean = 6f;
    [Tooltip("Seconds the lean takes to follow")]
    public float leanSmoothTime = 0.25f;

    [Header("Arms")]
    [Tooltip("Degrees each arm swings forward and back")]
    public float armSwing = 15f;
    [Tooltip("Seconds the arms lag behind the legs (pendulum)")]
    public float armSmoothTime = 0.15f;
    [Tooltip("How much the forearm bends extra when the arm swings forward (fraction of the swing)")]
    [Range(0f, 1f)] public float elbowBend = 0.4f;
    [Tooltip("Swing of each arm (0 = hangs dead, 1 = full)")]
    [Range(0f, 1f)] public float leftArmSwing = 1f;
    [Range(0f, 1f)] public float rightArmSwing = 1f;

    [Header("Posture")]
    [Tooltip("Degrees the back is bent forward, always (on top of the base pose)")]
    public float hunch = 0f;
    [Tooltip("Meters the hips sit lower, always (the knees bend to reach the ground)")]
    public float crouch = 0f;
    [Tooltip("Degrees both arms hang forward, always")]
    public float armHang = 0f;
    [Tooltip("Degrees both arms hang away from the body, always")]
    public float armSpread = 0f;

    [Header("Drag (one foot barely lifts, toes scrape)")]
    public GaitSide dragSide = GaitSide.None;
    [Range(0f, 1f)] public float dragAmount = 0f;

    [Header("Limp (one leg can't hold the weight long)")]
    public GaitSide limpSide = GaitSide.None;
    [Range(0f, 1f)] public float limpAmount = 0f;
    [Tooltip("How far (m) the body dips when standing on the bad leg, at full limp")]
    public float limpDip = 0.05f;

    [Header("Irregular rhythm")]
    [Tooltip("0 = every step the same, 1 = steps vary a lot in time, height, length and placement")]
    [Range(0f, 1f)] public float irregularity = 0f;

    [Header("Stumble")]
    [Tooltip("Chance per step of a stumble (quick, long lurching step, body pitching forward)")]
    [Range(0f, 1f)] public float stumbleChance = 0f;
    [Tooltip("Turning faster than this (degrees/s) makes stumbling three times as likely")]
    public float stumbleTurnRate = 60f;
    [Tooltip("Degrees the body pitches forward in a stumble")]
    public float stumbleLean = 12f;

    [Header("Tremor")]
    [Tooltip("Degrees of shaking in the spine and arms")]
    public float tremor = 0f;
    [Tooltip("How fast it shakes")]
    public float tremorSpeed = 6f;

    [Header("Hit reaction (a sharp jolt that wobbles out, plus a quick shiver)")]
    [Tooltip("Damage that gives the full reaction below (more = stronger, up to 2x)")]
    public float hitReferenceDamage = 10f;
    [Tooltip("Degrees the torso snaps away from a body shot")]
    public float torsoKick = 10f;
    [Tooltip("Degrees the upper body snaps back from a head shot")]
    public float headKick = 18f;
    [Tooltip("Degrees a shot arm turns around the shoulder-hand line (the elbow shakes side to side)")]
    public float elbowShake = 35f;
    [Tooltip("Meters a shot leg's knee is thrown sideways (it shakes side to side)")]
    public float kneeShake = 0.15f;
    [Tooltip("Legs (knee shake): wobbles per second after the jolt")]
    public float hitFrequency = 7f;
    [Tooltip("Legs: 0 = wobbles forever, 1 = no wobble. Low = more of a shake")]
    [Range(0.05f, 1f)] public float hitDamping = 0.25f;
    [Tooltip("Arms (elbow shake): wobbles per second. Lower = slower, wider swings")]
    public float armHitFrequency = 7f;
    [Tooltip("Arms: 0 = swings forever, 1 = no swing")]
    [Range(0.05f, 1f)] public float armHitDamping = 0.25f;
    [Tooltip("Torso and head (and the hips' push): wobbles per second. Lower = slower, heavier rocking")]
    public float torsoHitFrequency = 7f;
    [Tooltip("Torso and head: 0 = rocks forever, 1 = no rocking")]
    [Range(0.05f, 1f)] public float torsoHitDamping = 0.25f;
    [Tooltip("Degrees of fast shiver in the hit part, fading over hitShiverTime")]
    public float hitShiver = 4f;
    public float hitShiverTime = 0.35f;
    [Tooltip("Head shot: degrees the spine bends back (it felt it), on top of the jolt")]
    public float headRecoilLean = 20f;
    [Tooltip("Seconds the spine takes to come back from a head shot")]
    public float headRecoilTime = 0.7f;

    [Header("Attack rhythm and voice")]
    [Tooltip("How fast it attacks: divides the wind-up and lunge times and speeds up the attack clip (1.2 = 20% faster)")]
    public float attackTempo = 1f;
    [Tooltip("Each attack's timing varies up to this fraction, so the rhythm can't be learned (0.15 = ±15%)")]
    [Range(0f, 0.5f)] public float attackIrregularity = 0.15f;
    [Tooltip("Pitch of its growls (1 = as recorded)")]
    public float voicePitch = 1f;

    [Header("Movement")]
    [Tooltip("Multiplies the EnemyData move speed (the legs adapt, so the feet never slide)")]
    public float speedScale = 1f;

    [Header("Turning and reacting (EnemyMotor)")]
    [Tooltip("Max degrees per second the body turns")]
    public float turnSpeed = 90f;
    [Tooltip("Degrees per second squared: how fast it starts and stops turning")]
    public float turnAcceleration = 180f;
    [Tooltip("Seconds it takes to notice a new direction (higher = slower to react)")]
    public float reactionTime = 0.5f;
    [Tooltip("Meters per second squared to speed up and slow down")]
    public float acceleration = 2f;
    [Tooltip("Way to go within this angle of where the body faces: full speed")]
    [Range(0f, 180f)] public float fullSpeedAngle = 25f;
    [Tooltip("Way to go beyond this angle: stops and turns in place (scaled by turnSlowdown)")]
    [Range(0f, 180f)] public float stopAngle = 75f;
    [Tooltip("How much it slows down to turn toward where it's going. 0 = keeps walking straight ahead whatever way it " +
             "faces, turning little by little (a zombie that sees the player while facing a wall walks into the wall " +
             "looking at them); 1 = slows down past fullSpeedAngle and stops to turn in place past stopAngle")]
    [Range(0f, 1f)] public float turnSlowdown = 0f;

    [Header("Gaze (EnemyLook)")]
    [Tooltip("Player farther than this angle from where the body faces is not followed with the head")]
    [Range(0f, 180f)] public float lookMaxAngle = 80f;
    [Tooltip("Seconds to turn the head on or off")]
    public float lookBlendTime = 0.4f;
    [Tooltip("How fast the gaze follows a moving player. Lower = slower, heavier head")]
    public float lookFollowSpeed = 6f;

    [Header("Individual variation (each enemy draws its own from its seed)")]
    [Tooltip("Every number above varies up to this fraction, up or down (0.15 = ±15%)")]
    [Range(0f, 0.5f)] public float variation = 0.15f;
    [Tooltip("Speed varies up to this fraction, up or down")]
    [Range(0f, 0.5f)] public float speedVariation = 0.1f;
    [Tooltip("Chance the asymmetries (dragged foot, limp, dead arm) are on the other side")]
    [Range(0f, 1f)] public float mirrorChance = 0.5f;
    [Tooltip("Chance an enemy drags its foot at all")]
    [Range(0f, 1f)] public float dragChance = 0.6f;
    [Tooltip("Chance an enemy limps at all")]
    [Range(0f, 1f)] public float limpChance = 0.5f;

    // Is this foot/leg (-1 left, +1 right) the given side
    public static bool IsSide(GaitSide side, float footSide)
    {
        return side == GaitSide.Left ? footSide < 0f : side == GaitSide.Right && footSide > 0f;
    }

    // A copy of this profile with this enemy's own numbers: everything varied within `variation`,
    // traits kept or dropped by their chances, asymmetries maybe mirrored. Same random state = same
    // individual. Runtime only (the copy is not an asset; destroy it with the enemy)
    public GaitProfile CreateIndividual(System.Random random)
    {
        GaitProfile g = Instantiate(this);
        g.name = name + " (individual)";
        float Vary(float value) => value * (1f + variation * Spread(random));
        float Vary01(float value) => Mathf.Clamp01(Vary(value));

        g.stanceWidth = Vary(stanceWidth);
        g.stanceForward = Vary(stanceForward);
        g.stepDistance = Vary(stepDistance);
        g.stepAngle = Vary(stepAngle);
        g.stepDuration = Vary(stepDuration);
        g.stepHeight = Vary(stepHeight);
        g.stepLead = Vary(stepLead);
        g.toeOffAngle = Vary(toeOffAngle);
        g.heelStrikeAngle = Vary(heelStrikeAngle);
        g.bobHeight = Vary(bobHeight);
        g.swayWidth = Vary(swayWidth);
        g.swaySmoothTime = Vary(swaySmoothTime);
        g.hipTwist = Vary(hipTwist);
        g.hipDrop = Vary(hipDrop);
        g.counterTwist = Mathf.Clamp(Vary(counterTwist), 0f, 1.5f);
        g.leanPerSpeed = Vary(leanPerSpeed);
        g.armSwing = Vary(armSwing);
        g.armSmoothTime = Vary(armSmoothTime);
        g.elbowBend = Vary01(elbowBend);
        g.leftArmSwing = Vary01(leftArmSwing);
        g.rightArmSwing = Vary01(rightArmSwing);
        g.hunch = Vary(hunch);
        g.crouch = Vary(crouch);
        g.armHang = Vary(armHang);
        g.armSpread = Vary(armSpread);
        g.irregularity = Vary01(irregularity);
        g.stumbleChance = Vary01(stumbleChance);
        g.stumbleLean = Vary(stumbleLean);
        g.tremor = Vary(tremor);
        g.tremorSpeed = Vary(tremorSpeed);
        g.speedScale = speedScale * (1f + speedVariation * Spread(random));

        // Traits: present or not, how strong
        if (random.NextDouble() >= dragChance)
        {
            g.dragSide = GaitSide.None;
            g.dragAmount = 0f;
        }
        else
        {
            g.dragAmount = Vary01(dragAmount);
        }
        if (random.NextDouble() >= limpChance)
        {
            g.limpSide = GaitSide.None;
            g.limpAmount = 0f;
        }
        else
        {
            g.limpAmount = Vary01(limpAmount);
        }

        // The whole asymmetry on the other side
        if (random.NextDouble() < mirrorChance)
        {
            g.dragSide = Mirror(g.dragSide);
            g.limpSide = Mirror(g.limpSide);
            (g.leftArmSwing, g.rightArmSwing) = (g.rightArmSwing, g.leftArmSwing);
        }

        // Drawn last so individuals made before these existed stay the same
        g.torsoKick = Vary(torsoKick);
        g.headKick = Vary(headKick);
        g.elbowShake = Vary(elbowShake);
        g.kneeShake = Vary(kneeShake);
        g.hitFrequency = Vary(hitFrequency);
        g.hitDamping = Mathf.Clamp(Vary(hitDamping), 0.05f, 1f);
        g.hitShiver = Vary(hitShiver);
        g.attackTempo = Vary(attackTempo);
        g.attackIrregularity = Mathf.Clamp(Vary(attackIrregularity), 0f, 0.5f);
        g.voicePitch = Vary(voicePitch);
        // Moved here from EnemyMotor/EnemyLook, drawn after everything else for the same reason
        g.turnSpeed = Vary(turnSpeed);
        g.turnAcceleration = Vary(turnAcceleration);
        g.reactionTime = Vary(reactionTime);
        g.acceleration = Vary(acceleration);
        g.lookFollowSpeed = Vary(lookFollowSpeed);
        g.bodyRock = Mathf.Clamp(Vary(bodyRock), 0f, 2f);
        g.armHitFrequency = Vary(armHitFrequency);
        g.armHitDamping = Mathf.Clamp(Vary(armHitDamping), 0.05f, 1f);
        g.torsoHitFrequency = Vary(torsoHitFrequency);
        g.torsoHitDamping = Mathf.Clamp(Vary(torsoHitDamping), 0.05f, 1f);
        g.headRecoilLean = Vary(headRecoilLean);
        g.headRecoilTime = Vary(headRecoilTime);
        return g;
    }

    public string Describe()
    {
        return $"speed x{speedScale:0.00}, step {stepDistance:0.00} m / {stepDuration:0.00} s, hunch {hunch:0}°, "
            + $"drag {dragSide} {dragAmount:0.00}, limp {limpSide} {limpAmount:0.00}, arms L{leftArmSwing:0.00} R{rightArmSwing:0.00}, "
            + $"irregularity {irregularity:0.00}, stumble {stumbleChance:0.00}, tremor {tremor:0.0}";
    }

    static GaitSide Mirror(GaitSide side)
    {
        return side == GaitSide.Left ? GaitSide.Right : side == GaitSide.Right ? GaitSide.Left : GaitSide.None;
    }

    // -1..1
    static float Spread(System.Random random)
    {
        return (float)random.NextDouble() * 2f - 1f;
    }

    [ContextMenu("Apply Hollow Preset")]
    void ApplyHollowPreset()
    {
        // Shambling corpse: short, slow, flat-footed shuffling steps on bent knees and a wide base;
        // the whole body lurches side to side with the steps (big sway and hip drop, shoulders
        // following the hips instead of countering them); bent forward, heavy arms hanging forward
        // and out, the right one almost dead; the right foot drags a bit and the right leg limps;
        // very uneven rhythm, stumbles often (more when turning), a slow shake
        stanceWidth = 0.07f;
        stanceForward = 0.02f;
        stepDistance = 0.24f;
        stepAngle = 28f;
        stepDuration = 0.55f;
        stepHeight = 0.05f;
        stepLead = 0.18f;
        settleDelay = 0.8f;
        settleDistance = 0.12f;
        toeOffAngle = 6f;
        heelStrikeAngle = 3f;
        landTime = 0.06f;
        fullMotionSpeed = 0.7f;
        bobHeight = 0.05f;
        swayWidth = 0.09f;
        swaySmoothTime = 0.22f;
        hipTwist = 5f;
        hipDrop = 9f;
        counterTwist = 0.3f;
        leanPerSpeed = 8f;
        leanPerAcceleration = 6f;
        maxAccelerationLean = 10f;
        leanSmoothTime = 0.4f;
        armSwing = 8f;
        armSmoothTime = 0.35f;
        elbowBend = 0.3f;
        leftArmSwing = 0.8f;
        rightArmSwing = 0.4f;
        hunch = 22f;
        crouch = 0.06f;
        armHang = 18f;
        armSpread = 10f;
        dragSide = GaitSide.Right;
        dragAmount = 0.4f;
        limpSide = GaitSide.Right;
        limpAmount = 0.3f;
        limpDip = 0.06f;
        irregularity = 0.75f;
        stumbleChance = 0.12f;
        stumbleTurnRate = 45f;
        stumbleLean = 16f;
        tremor = 0.8f;
        tremorSpeed = 4f;
        speedScale = 1f;
        variation = 0.2f;
        speedVariation = 0.15f;
        mirrorChance = 0.5f;
        dragChance = 0.6f;
        limpChance = 0.5f;
#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
    }
}
