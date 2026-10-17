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

    bool isFiring;
    float nextFireTime;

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

    // Shoots if the game is not paused and the fire rate allows it
    void TryShoot()
    {
        if (Time.timeScale == 0f || Time.time < nextFireTime)
        {
            return;
        }
        nextFireTime = Time.time + 1f / fireRate;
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
}
