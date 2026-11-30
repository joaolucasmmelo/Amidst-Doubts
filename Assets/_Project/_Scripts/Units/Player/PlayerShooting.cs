using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

// Hitscan shooting: casts a ray from the shoot origin (the camera) and damages what it hits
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
    [SerializeField] int reserveAmmo = 48;
    [Tooltip("Seconds until the magazine is refilled; should match the reload animation length")]
    [SerializeField] float reloadDuration = 3.67f;   // Reload clip: 110 frames at 30 fps
    [Tooltip("Starts reloading automatically when trying to shoot with an empty magazine")]
    [SerializeField] bool autoReload = true;

    [Header("Animation")]
    [SerializeField] ViewmodelAnimator viewmodel;
    [Tooltip("Seconds the sprint stays off after a shot, even with the sprint key held")]
    [SerializeField] float sprintBlockAfterShot = 0.6f;

    const int MaxHits = 16;
    readonly RaycastHit[] hits = new RaycastHit[MaxHits];

    PlayerGrab grab;
    PlayerController player;
    bool isFiring;
    bool isReloading;
    float nextFireTime;
    int currentAmmo;

    public int CurrentAmmo => currentAmmo;
    public int ReserveAmmo => reserveAmmo;
    public bool IsReloading => isReloading;

    void Awake()
    {
        currentAmmo = magazineSize;
        if (viewmodel == null)
        {
            viewmodel = GetComponentInChildren<ViewmodelAnimator>();
        }
        player = GetComponentInParent<PlayerController>();
    }

    void Update()
    {
        if (automatic && isFiring)
        {
            TryShoot();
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
        if (Time.timeScale == 0f || isReloading || Time.time < nextFireTime)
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
        if (viewmodel != null)
        {
            viewmodel.PlayFire();
        }
    }

    // Casts the ray and applies damage to the first object hit, if it can take damage
    void Shoot()
    {
        Vector3 origin = shootOrigin.position;
        Vector3 direction = shootOrigin.forward;

        if (CastShot(origin, direction, out RaycastHit hit))
        {
            Debug.DrawLine(origin, hit.point, Color.red, 1f);

            if (hit.collider.TryGetComponent(out Hitbox hitbox))
            {
                hitbox.TakeShot(damage, hit.point, direction);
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
        if (target.GetComponent<Hitbox>() != null)
        {
            return true;
        }
        if (target.isTrigger)
        {
            return false;
        }
        EnemyHealth enemy = target.GetComponentInParent<EnemyHealth>();
        return enemy == null || !enemy.HasHitboxes;
    }

    // ========================================================
    // RELOADING
    // ========================================================

    // Starts a reload if not already reloading, the magazine is not full and there is reserve ammo
    void TryReload()
    {
        // A menu is open (game paused, or this component turned off by it): R belongs to the menu
        // (rotating an item in the inventory), not to the gun. PlayerInput still calls OnReload then
        if (Time.timeScale == 0f || !isActiveAndEnabled)
        {
            return;
        }
        if (isReloading || currentAmmo >= magazineSize || reserveAmmo <= 0)
        {
            return;
        }
        StartCoroutine(ReloadRoutine());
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

        yield return new WaitForSeconds(reloadDuration);

        int loaded = Mathf.Min(magazineSize - currentAmmo, reserveAmmo);
        currentAmmo += loaded;
        reserveAmmo -= loaded;
        isReloading = false;
    }

    // Cancels an ongoing reload if the component is disabled (e.g. weapon swap)
    void OnDisable()
    {
        StopAllCoroutines();
        isReloading = false;
        isFiring = false;
    }
}
