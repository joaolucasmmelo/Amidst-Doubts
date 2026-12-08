using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

// Hitscan shooting: casts a ray from the shoot origin (the camera) and damages what it hits. Shots go where the aim
// drifted to (AimNoise: noise over time, worse hurt, out of breath and after a shot) and stray inside a spread cone
// around it (wider from the hip, walking and right after shooting); holding Aim zooms in and narrows it
public class PlayerShooting : MonoBehaviour
{
    [SerializeField] Transform shootOrigin;
    [SerializeField] float range = 100f;
    [SerializeField] float damage = 10f;
    [Tooltip("Shots per second")]
    [SerializeField] float fireRate = 5f;
    [Tooltip("Keeps shooting while the button is held")]
    [SerializeField] bool automatic = false;
    [SerializeField] LayerMask hitLayers = ~0;

    [Header("Ammo")]
    [SerializeField] int magazineSize = 12;
    [Tooltip("Inventory item this weapon reloads with. The reserve is every unit of it in the inventory")]
    [SerializeField] ItemData ammoItem;
    [Tooltip("Optional: found automatically if left empty")]
    [SerializeField] Inventory inventory;
    [Tooltip("Seconds until the magazine is refilled; should match the reload animation length")]
    [SerializeField] float reloadDuration = 3.67f;   // Reload clip: 110 frames at 30 fps
    [Tooltip("Starts reloading automatically when trying to shoot with an empty magazine")]
    [SerializeField] bool autoReload = true;

    [Header("Animation")]
    [SerializeField] ViewmodelAnimator viewmodel;
    [Tooltip("Seconds the sprint stays off after a shot, even with the sprint key held")]
    [SerializeField] float sprintBlockAfterShot = 0.6f;
    [Tooltip("Meters a shot is heard from (enemies come to see)")]
    [SerializeField] float shotNoise = 25f;
    [Tooltip("Only enemies in the same room as the shot hear it (else every enemy in range, next rooms too, comes)")]
    [SerializeField] bool shotHeardInRoomOnly = true;

    [Header("Aim (right mouse button)")]
    [Tooltip("Field of view while aiming (the camera's own is the normal one)")]
    [SerializeField] float aimFieldOfView = 50f;
    [Tooltip("Seconds to zoom in or out")]
    [SerializeField] float aimTime = 0.15f;
    [Tooltip("Name of the aim action in the Player Input's actions")]
    [SerializeField] string aimActionName = "Aim";

    [Header("Accuracy (degrees off the center a shot can go)")]
    [Tooltip("Spread from the hip, standing still")]
    [SerializeField] float hipSpread = 2.5f;
    [Tooltip("Spread aiming, standing still. Never 0: even aimed it isn't dead on")]
    [SerializeField] float aimSpread = 0.6f;
    [Tooltip("Extra spread at full walking speed (halved while aiming)")]
    [SerializeField] float moveSpread = 1.5f;
    [Tooltip("Spread each shot adds (recoil), fading back")]
    [SerializeField] float shotSpread = 1.2f;
    [Tooltip("Most spread shots can add together")]
    [SerializeField] float maxShotSpread = 4f;
    [Tooltip("Degrees per second the added shot spread fades")]
    [SerializeField] float shotSpreadRecovery = 5f;
    [Tooltip("Walking speed (m/s) that counts as full movement spread")]
    [SerializeField] float fullMoveSpeed = 4f;

    const int MaxHits = 16;
    readonly RaycastHit[] hits = new RaycastHit[MaxHits];

    PlayerGrab grab;
    PlayerController player;
    bool isFiring;
    bool isReloading;
    float nextFireTime;
    int currentAmmo;

    public int CurrentAmmo => currentAmmo;
    // Read from the inventory every time, so picking up or combining ammo is reflected immediately
    public int ReserveAmmo => inventory != null && ammoItem != null ? inventory.CountOf(ammoItem) : 0;
    public bool IsReloading => isReloading;
    // Aiming (button held and allowed) and how far into the zoom it is (0-1)
    public bool IsAiming { get; private set; }
    public float AimAmount { get; private set; }
    // Half-angle (degrees) of the cone the next shot can go into: the crosshair opens and closes with it
    public float CurrentSpread { get; private set; }
    public Camera ViewCamera => viewCamera;
    // Where the aim drifted off the screen center (degrees, x right, y up): the crosshair and the gun follow it
    public Vector2 AimOffset => aimNoise != null ? aimNoise.Offset : Vector2.zero;

    InputAction aimAction;
    Camera viewCamera;
    float baseFieldOfView;
    float addedSpread;
    Vector3 lastPlayerPosition;
    AimNoise aimNoise;

    void Awake()
    {
        // Full magazine in the first scene; afterwards, the bullets that were loaded when leaving the last one
        PlayerSave save = GameSession.Player;
        currentAmmo = save.hasMagazine ? Mathf.Clamp(save.magazineAmmo, 0, magazineSize) : magazineSize;
        if (inventory == null)
        {
            inventory = GetComponentInParent<Inventory>();
        }
        if (inventory == null)
        {
            inventory = FindFirstObjectByType<Inventory>();
        }
        if (ammoItem == null)
        {
            Debug.LogWarning($"{name}: no ammo item assigned, the weapon can't be reloaded.", this);
        }
        if (viewmodel == null)
        {
            viewmodel = GetComponentInChildren<ViewmodelAnimator>();
        }
        player = GetComponentInParent<PlayerController>();

        viewCamera = shootOrigin != null ? shootOrigin.GetComponentInParent<Camera>() : null;
        if (viewCamera == null)
        {
            viewCamera = Camera.main;
        }
        if (viewCamera != null)
        {
            baseFieldOfView = viewCamera.fieldOfView;
        }
        PlayerInput input = GetComponentInParent<PlayerInput>();
        aimAction = input != null ? input.actions.FindAction(aimActionName) : null;
        if (player != null)
        {
            lastPlayerPosition = player.transform.position;
        }
        // The aim drift (before the crosshair, which reads it from here)
        aimNoise = GetComponent<AimNoise>();
        if (aimNoise == null)
        {
            aimNoise = gameObject.AddComponent<AimNoise>();
        }
        // The crosshair reads the spread from here
        if (GetComponent<Crosshair>() == null)
        {
            gameObject.AddComponent<Crosshair>();
        }
    }

    // Makes sure the ammo counter exists, so the HUD works without any scene setup
    void Start()
    {
        if (FindFirstObjectByType<AmmoHUD>(FindObjectsInactive.Include) == null)
        {
            new GameObject("AmmoHUD").AddComponent<AmmoHUD>();
        }
    }

    void Update()
    {
        // Grabbed mid-reload: the reload is lost
        if (isReloading && IsHeld())
        {
            CancelReload();
        }
        UpdateAim();
        UpdateSpread();
        if (automatic && isFiring)
        {
            TryShoot();
        }
    }

    // ========================================================
    // AIM AND ACCURACY
    // ========================================================

    // Right button held: zooms in (and the run stops). Not while reloading, held by an enemy or in a menu
    void UpdateAim()
    {
        if (Time.timeScale == 0f)
        {
            return;
        }
        IsAiming = aimAction != null && aimAction.IsPressed() && !isReloading && !IsHeld();
        if (IsAiming && player != null)
        {
            player.BlockSprint(0.15f);
        }
        float rate = aimTime > 0f ? Time.deltaTime / aimTime : 1f;
        AimAmount = Mathf.MoveTowards(AimAmount, IsAiming ? 1f : 0f, rate);
        if (viewCamera != null)
        {
            viewCamera.fieldOfView = Mathf.Lerp(baseFieldOfView, aimFieldOfView, Mathf.SmoothStep(0f, 1f, AimAmount));
        }
    }

    // How wide the next shot can stray: hip or aimed, plus walking, plus recent shots (fading)
    void UpdateSpread()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f)
        {
            return;
        }
        addedSpread = Mathf.MoveTowards(addedSpread, 0f, shotSpreadRecovery * dt);

        float move = 0f;
        if (player != null)
        {
            Vector3 delta = player.transform.position - lastPlayerPosition;
            lastPlayerPosition = player.transform.position;
            delta.y = 0f;
            move = Mathf.Clamp01(delta.magnitude / dt / Mathf.Max(0.1f, fullMoveSpeed));
        }
        float aim = AimAmount;
        CurrentSpread = Mathf.Lerp(hipSpread, aimSpread, aim) + move * moveSpread * Mathf.Lerp(1f, 0.5f, aim) + addedSpread;
    }

    // A direction inside the spread cone around where the view points (any point of the cone equally likely)
    Vector3 SpreadDirection(Vector3 forward)
    {
        Vector2 offset = Random.insideUnitCircle * Mathf.Tan(CurrentSpread * Mathf.Deg2Rad);
        Vector3 right = shootOrigin.right;
        Vector3 up = shootOrigin.up;
        return (forward + right * offset.x + up * offset.y).normalized;
    }

    // Held by an enemy: the gun does nothing (an enemy may add PlayerGrab after Awake)
    bool IsHeld()
    {
        if (grab == null)
        {
            grab = GetComponentInParent<PlayerGrab>();
        }
        return grab != null && grab.IsGrabbed;
    }

    void CancelReload()
    {
        StopAllCoroutines();
        isReloading = false;
        if (viewmodel != null)
        {
            viewmodel.CancelReload();
        }
    }

    // ========================================================
    // INPUT SYSTEM CALLBACKS
    // ========================================================

    public void OnFire(InputAction.CallbackContext context)
    {
        if (context.performed)
        {
            isFiring = true;
            TryShoot();
        }

        if (context.canceled)
        {
            isFiring = false;
        }
    }

    public void OnReload(InputAction.CallbackContext context)
    {
        if (context.performed)
        {
            TryReload();
        }
    }

    // ========================================================
    // SHOOTING
    // ========================================================

    // Shoots if the game is not paused, not reloading, the fire rate allows it and there is ammo
    void TryShoot()
    {
        if (Time.timeScale == 0f || isReloading || Time.time < nextFireTime || DrinkAnimation.IsPlaying || IntroCutscene.IsPlaying)
        {
            return;
        }
        // Held by an enemy: can't aim or shoot (an enemy may add PlayerGrab after Awake)
        if (grab == null)
        {
            grab = GetComponentInParent<PlayerGrab>();
        }
        if (grab != null && grab.IsGrabbed)
        {
            return;
        }

        if (currentAmmo <= 0)
        {
            if (autoReload)
            {
                TryReload();
            }
            return;
        }

        nextFireTime = Time.time + 1f / fireRate;
        currentAmmo--;
        // Shooting takes the player out of the sprint (the run holds the gun up)
        if (player != null)
        {
            player.BlockSprint(sprintBlockAfterShot);
        }
        Shoot();
        SoundBank.Play(Sounds.PistolShot, shootOrigin.position, 1f, 0f, 0f, 0.04f);
        Noise.Emit(shootOrigin.position, shotNoise, shotHeardInRoomOnly);
        // The casing hits the floor a moment later
        SoundBank.Play(Sounds.PistolCasing, transform.position, 0.3f, 0f, Random.Range(0.45f, 0.65f));
        if (viewmodel != null)
        {
            viewmodel.PlayFire();
        }
    }

    // Casts the ray and applies damage to the first object hit, if it can take damage
    void Shoot()
    {
        Vector3 origin = shootOrigin.position;
        // Where the shaking hand points, then somewhere inside the current spread around it; the shot widens the
        // spread and jolts the hand
        Vector3 aimed = aimNoise != null ? aimNoise.Apply(shootOrigin.forward, shootOrigin.right, shootOrigin.up) : shootOrigin.forward;
        Vector3 direction = SpreadDirection(aimed);
        addedSpread = Mathf.Min(addedSpread + shotSpread, maxShotSpread);
        if (aimNoise != null)
        {
            aimNoise.Kick();
        }

        bool landed = CastShot(origin, direction, out RaycastHit hit);
        // A boss the shot passes or lands close to notices it
        BossBrain.NoticeShot(origin, landed ? hit.point : origin + direction * range);

        if (landed)
        {
            Debug.DrawLine(origin, hit.point, Color.red, 1f);

            if (hit.collider.TryGetComponent(out Hitbox hitbox))
            {
                hitbox.TakeShot(damage, hit.point, direction);
            }
            else if (hit.collider.TryGetComponent(out BossHitZone bossZone))
            {
                bossZone.TakeShot(damage, hit.point, direction);
            }
            else
            {
                IDamageable damageable = hit.collider.GetComponentInParent<IDamageable>();
                if (damageable != null)
                {
                    damageable.TakeDamage(damage);
                }
            }
        }
        else
        {
            Debug.DrawRay(origin, direction * range, Color.yellow, 1f);
        }
    }

    // Nearest thing the shot can hit: solid colliders and enemy hitboxes (triggers). Other triggers
    // (room volumes, door areas) and the movement capsule of an enemy with hitboxes are passed through
    bool CastShot(Vector3 origin, Vector3 direction, out RaycastHit hit)
    {
        // Hitboxes ride on animated bones: move their colliders to the pose on screen first
        Physics.SyncTransforms();
        int count = Physics.RaycastNonAlloc(origin, direction, hits, range, hitLayers, QueryTriggerInteraction.Collide);

        hit = default;
        float nearest = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            if (hits[i].distance < nearest && CanBeShot(hits[i].collider))
            {
                nearest = hits[i].distance;
                hit = hits[i];
            }
        }
        return nearest < float.MaxValue;
    }

    static bool CanBeShot(Collider target)
    {
        if (target.GetComponent<Hitbox>() != null || target.GetComponent<BossHitZone>() != null)
        {
            return true;
        }
        if (target.isTrigger)
        {
            return false;
        }
        EnemyHealth enemy = target.GetComponentInParent<EnemyHealth>();
        if (enemy != null && enemy.HasHitboxes)
        {
            return false;
        }
        // A boss with hit zones: its root capsule only blocks movement, shots go to the zones
        BossHealth boss = target.GetComponentInParent<BossHealth>();
        return boss == null || !boss.HasHitZones;
    }

    // ========================================================
    // RELOADING
    // ========================================================

    // Starts a reload if not already reloading, the magazine is not full and there is reserve ammo
    void TryReload()
    {
        // A menu is open (game paused, or this component turned off by it): R belongs to the menu
        // (rotating an item in the inventory), not to the gun. PlayerInput still calls OnReload then
        if (Time.timeScale == 0f || !isActiveAndEnabled || DrinkAnimation.IsPlaying || IntroCutscene.IsPlaying)
        {
            return;
        }
        if (isReloading || currentAmmo >= magazineSize || ReserveAmmo <= 0 || IsHeld())
        {
            return;
        }
        StartCoroutine(ReloadRoutine());
    }

    // The three beats of the reload (empty magazine out, new one in, slapped home), alternating the two
    // recorded sounds: A B A or B A B
    void PlayReloadSounds()
    {
        bool startWithA = Random.value < 0.5f;
        string first = startWithA ? Sounds.PistolReloadA : Sounds.PistolReloadB;
        string second = startWithA ? Sounds.PistolReloadB : Sounds.PistolReloadA;
        Vector3 at = transform.position;
        SoundBank.Play(first, at, 0.8f, 0f, reloadDuration * 0.18f, 0.03f);
        SoundBank.Play(second, at, 0.8f, 0f, reloadDuration * 0.48f, 0.03f);
        SoundBank.Play(first, at, 0.8f, 0f, reloadDuration * 0.72f, 0.03f);
    }

    // Plays the reload animation and refills the magazine once it ends
    IEnumerator ReloadRoutine()
    {
        isReloading = true;
        isFiring = false;
        // No running while reloading (the run would cut the reload animation)
        if (player != null)
        {
            player.BlockSprint(reloadDuration);
        }

        if (viewmodel != null)
        {
            viewmodel.PlayReload();
        }
        PlayReloadSounds();

        yield return new WaitForSeconds(reloadDuration);

        // Takes the bullets from the inventory only at the end, so a cancelled reload costs nothing.
        // Consume returns what was really available, in case the reserve changed during the reload
        currentAmmo += inventory.Consume(ammoItem, magazineSize - currentAmmo);
        isReloading = false;
    }

    // Leaving the scene: keeps the loaded bullets. A reload in progress is lost, but costs nothing,
    // since the reserve is only taken from the inventory when a reload finishes
    void OnDestroy()
    {
        if (GameSession.SavesOnUnload(gameObject))
        {
            WriteTo(GameSession.Player);
        }
    }

    // Also called when saving to a file, while the scene is still running
    public void WriteTo(PlayerSave save)
    {
        save.hasMagazine = true;
        save.magazineAmmo = currentAmmo;
    }

    // Cancels an ongoing reload if the component is disabled (e.g. weapon swap)
    void OnDisable()
    {
        StopAllCoroutines();
        isReloading = false;
        isFiring = false;
    }
}
