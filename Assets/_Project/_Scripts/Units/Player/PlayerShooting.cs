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
    [Tooltip("Inventory item this weapon reloads with. The reserve is every unit of it in the inventory")]
    [SerializeField] ItemData ammoItem;
    [Tooltip("Optional: found automatically if left empty")]
    [SerializeField] Inventory inventory;
    [Tooltip("Seconds until the magazine is refilled; should match the reload animation length")]
    [SerializeField] float reloadDuration = 2.3f;
    [Tooltip("Starts reloading automatically when trying to shoot with an empty magazine")]
    [SerializeField] bool autoReload = true;

    [Header("Animation")]
    [SerializeField] ViewmodelAnimator viewmodel;

    const int MaxHits = 16;
    readonly RaycastHit[] hits = new RaycastHit[MaxHits];

    PlayerGrab grab;
    bool isFiring;
    bool isReloading;
    float nextFireTime;
    int currentAmmo;

    public int CurrentAmmo => currentAmmo;
    // Read from the inventory every time, so picking up or combining ammo is reflected immediately
    public int ReserveAmmo => inventory != null && ammoItem != null ? inventory.CountOf(ammoItem) : 0;
    public bool IsReloading => isReloading;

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
        if (Time.timeScale == 0f || isReloading || Time.time < nextFireTime || DrinkAnimation.IsPlaying)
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
        if (Time.timeScale == 0f || !isActiveAndEnabled || DrinkAnimation.IsPlaying)
        {
            return;
        }
        if (isReloading || currentAmmo >= magazineSize || ReserveAmmo <= 0)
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

        if (viewmodel != null)
        {
            viewmodel.PlayReload();
        }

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
