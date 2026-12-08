using UnityEngine;

// Aim shake driven by noise over time: the point the gun aims at drifts around the screen center following an fBm
// (several layers of Perlin noise at rising frequencies), so it wanders smoothly instead of jittering. How far it
// drifts depends on the player's state: hurt (fewer lives), out of breath (after running) and right after a shot
// (recoil). Aiming while standing still steadies the hand after a moment. The drift turns the whole view, gun
// included (PlayerCamera adds it on top of where the player looks): the crosshair stays centered and the shot goes
// straight out of the shaken view, so the player has to fight the sway or wait for it.
// PlayerShooting adds this on its own object
public class AimNoise : MonoBehaviour
{
    [Header("Noise")]
    [Tooltip("Swings per second of the slowest noise layer")]
    [SerializeField] float frequency = 0.45f;
    [Tooltip("Noise layers added together (fBm). More = finer tremor on top of the slow drift")]
    [Range(1, 5)]
    [SerializeField] int octaves = 3;
    [Tooltip("How much faster each layer is than the one before")]
    [SerializeField] float lacunarity = 2.2f;
    [Tooltip("How much weaker each layer is than the one before")]
    [Range(0f, 1f)]
    [SerializeField] float gain = 0.5f;
    [Tooltip("The drift speeds up this much when fully out of breath (1 = twice as fast)")]
    [SerializeField] float breathSpeedUp = 1.2f;

    [Header("How far the aim drifts (degrees)")]
    [Tooltip("Always there, even healthy and rested: a hand is never perfectly still")]
    [SerializeField] float baseSway = 0.35f;
    [Tooltip("Added at 1 life (scales up from hurtFromLives)")]
    [SerializeField] float hurtSway = 1.4f;
    [Tooltip("Lives at or below which the hurt shake starts")]
    [SerializeField] int hurtFromLives = 3;
    [Tooltip("Added when fully out of breath")]
    [SerializeField] float breathSway = 1.6f;
    [Tooltip("Added right after a shot, fading quickly")]
    [SerializeField] float recoilSway = 1.2f;

    [Header("Breath")]
    [Tooltip("Seconds of running to get fully out of breath")]
    [SerializeField] float breathBuildTime = 3f;
    [Tooltip("Seconds without running to catch the breath back")]
    [SerializeField] float breathRecoverTime = 4f;

    [Header("Recoil")]
    [Tooltip("Seconds the extra shake after a shot (Recoil Sway) takes to fade")]
    [SerializeField] float recoilRecoverTime = 0.5f;
    [Tooltip("Degrees the view jumps up on each shot (the gun's kick)")]
    [SerializeField] float recoilKickUp = 1.8f;
    [Tooltip("Up to this many degrees sideways on each shot, to a random side")]
    [SerializeField] float recoilKickSide = 0.4f;
    [Tooltip("Seconds the view takes to come back down after a kick (about two thirds of the way)")]
    [SerializeField] float recoilReturnTime = 0.18f;

    [Header("Steadying (aiming, standing still)")]
    [Tooltip("Seconds aiming still until the hand is as steady as it gets")]
    [SerializeField] float steadyTime = 1f;
    [Tooltip("What is left of the drift once steady (0.3 = 30%)")]
    [Range(0f, 1f)]
    [SerializeField] float steadyFactor = 0.3f;
    [Tooltip("Drift from the hip (not aiming), as a multiplier of the sway above")]
    [SerializeField] float hipFactor = 1.3f;
    [Tooltip("Drift while aiming, before the hand steadies, as a multiplier of the sway above (0.5 = half)")]
    [SerializeField] float aimFactor = 1f;

    PlayerShooting shooting;
    PlayerController player;
    PlayerHealth health;
    Vector2 seed;
    float time;
    // The gun's kick still to come back from (degrees, x right, y up)
    Vector2 kick;

    // Where the aim points now, off the screen center (degrees): x = right, y = up
    public Vector2 Offset { get; private set; }
    // 0-1 states, for debugging and tuning
    public float Breath { get; private set; }
    public float Recoil { get; private set; }
    public float Steadiness { get; private set; }
    public float Hurt { get; private set; }

    void Awake()
    {
        shooting = GetComponent<PlayerShooting>();
        player = GetComponentInParent<PlayerController>();
        health = GetComponentInParent<PlayerHealth>();
        if (health == null && player != null)
        {
            health = player.GetComponentInChildren<PlayerHealth>();
        }
        // Each axis reads its own stretch of the noise
        seed = new Vector2(Random.value * 100f, 100f + Random.value * 100f);
    }

    // A shot: the hand jumps, then settles
    public void Kick()
    {
        Recoil = 1f;
        Steadiness = 0f;
        // Always up (a little to one side), whatever the noise is doing: stacks when firing fast
        kick += new Vector2(Random.Range(-recoilKickSide, recoilKickSide), recoilKickUp);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        // Paused: everything holds still
        if (dt <= 0f)
        {
            return;
        }

        bool running = player != null && player.IsSprinting;
        Breath = running
            ? Mathf.MoveTowards(Breath, 1f, dt / Mathf.Max(0.01f, breathBuildTime))
            : Mathf.MoveTowards(Breath, 0f, dt / Mathf.Max(0.01f, breathRecoverTime));
        Recoil = Mathf.MoveTowards(Recoil, 0f, dt / Mathf.Max(0.01f, recoilRecoverTime));

        bool aiming = shooting != null && shooting.IsAiming;
        bool still = player == null || !player.IsMoving;
        Steadiness = aiming && still
            ? Mathf.MoveTowards(Steadiness, 1f, dt / Mathf.Max(0.01f, steadyTime))
            : Mathf.MoveTowards(Steadiness, 0f, dt * 3f);

        // 0 above hurtFromLives, 1 at one life left
        Hurt = 0f;
        if (health != null && hurtFromLives > 0 && health.Lives <= hurtFromLives)
        {
            Hurt = hurtFromLives > 1 ? Mathf.Clamp01((float)(hurtFromLives - health.Lives) / (hurtFromLives - 1)) : 1f;
            // At the first hurt life it already shakes a little
            Hurt = Mathf.Lerp(0.25f, 1f, Hurt);
        }

        float amplitude = baseSway + hurtSway * Hurt + breathSway * Breath + recoilSway * Recoil;
        float aimAmount = shooting != null ? shooting.AimAmount : 0f;
        amplitude *= Mathf.Lerp(hipFactor, aimFactor, aimAmount) *Mathf.Lerp(1f, steadyFactor, Mathf.SmoothStep(0f, 1f, Steadiness));

        // Panting makes it drift faster, not only farther
        time += dt * frequency * (1f + breathSpeedUp * Breath);
        // The kick comes back down on its own; the noise keeps going on top of it
        kick *= Mathf.Exp(-dt / Mathf.Max(0.01f, recoilReturnTime));
        Offset = new Vector2(Fbm(time, seed.x), Fbm(time, seed.y)) * amplitude + kick;
    }

    // Fractal Brownian motion: Perlin layers, each faster and weaker than the last. Result in about -1..1
    float Fbm(float t, float row)
    {
        float sum = 0f;
        float weight = 1f;
        float total = 0f;
        float f = 1f;
        for (int i = 0; i < octaves; i++)
        {
            sum += (Mathf.PerlinNoise(t * f, row + i * 17.3f) * 2f - 1f) * weight;
            total += weight;
            weight *= gain;
            f *= lacunarity;
        }
        // Perlin rarely reaches its ends: stretched a little so the amplitude is the real reach
        return Mathf.Clamp(sum / total * 1.6f, -1f, 1f);
    }

    // A direction turned by the drift (right and up are the view's own axes). Not used by the shot anymore
    // (the view itself is turned), kept for tools that need the aimed direction without the camera
    public Vector3 Apply(Vector3 forward, Vector3 right, Vector3 up)
    {
        Quaternion turn = Quaternion.AngleAxis(Offset.x, up) * Quaternion.AngleAxis(-Offset.y, right);
        return turn * forward;
    }
}
