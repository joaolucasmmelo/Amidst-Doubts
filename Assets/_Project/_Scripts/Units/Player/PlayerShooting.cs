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
    [SerializeField] float reloadDuration = 2.3f;
    [Tooltip("Starts reloading automatically when trying to shoot with an empty magazine")]
    [SerializeField] bool autoReload = true;

    [Header("Animation")]
    [Tooltip("Animators that receive the Reload trigger (gun, arms)")]
    [SerializeField] Animator[] animators;

    static readonly int ReloadHash = Animator.StringToHash("Reload");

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
    }

    // Casts the ray and applies damage to the first object hit, if it can take damage
    void Shoot()
    {
        Vector3 origin = shootOrigin.position;
        Vector3 direction = shootOrigin.forward;

        if (Physics.Raycast(origin, direction, out RaycastHit hit, range, hitLayers, QueryTriggerInteraction.Ignore))
        {
            Debug.DrawLine(origin, hit.point, Color.red, 1f);

            IDamageable damageable = hit.collider.GetComponentInParent<IDamageable>();
            if (damageable != null)
            {
                damageable.TakeDamage(damage);
            }
        }
        else
        {
            Debug.DrawRay(origin, direction * range, Color.yellow, 1f);
        }
    }

    // ========================================================
    // RELOADING
    // ========================================================

    // Starts a reload if not already reloading, the magazine is not full and there is reserve ammo
    void TryReload()
    {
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

        foreach (Animator animator in animators)
        {
            if (animator != null)
            {
                animator.SetTrigger(ReloadHash);
            }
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
