using System.Collections.Generic;
using UnityEngine;

// Door that opens and closes by itself. The player opens it just by getting close.
// When closed it stays locked for enemies: they bash it until its health runs out,
// which forces it open. It never breaks, and its health is restored once it closes again
public class Door : Passage, IBashable
{
    [Header("Movement")]
    [SerializeField] Transform hinge;
    [SerializeField] float openAngle = 100f;
    [Tooltip("Degrees per second")]
    [SerializeField] float rotateSpeed = 240f;
    [Tooltip("Seconds the door stays open after nobody is using it")]
    [SerializeField] float closeDelay = 1.5f;

    [Header("Health")]
    [Tooltip("Bash damage needed to force the door open")]
    [SerializeField] float maxHealth = 30f;

    // Whoever is keeping the door open (player in range, enemy walking through)
    readonly HashSet<Object> holders = new();
    Quaternion closedRotation;
    Quaternion openRotation;
    float currentHealth;
    float closeTimer;
    bool wantsOpen;
    Object currentBasher;

    // Fully open, so it can be walked through
    public override bool IsOpen => wantsOpen && hinge != null && Quaternion.Angle(hinge.localRotation, openRotation) < 1f;
    public bool IsClosed => !wantsOpen && Quaternion.Angle(hinge.localRotation, closedRotation) < 1f;
    public float Health => currentHealth;
    public float MaxHealth => maxHealth;

    protected override void Awake()
    {
        base.Awake();
        closedRotation = hinge.localRotation;
        openRotation = closedRotation * Quaternion.Euler(0f, openAngle, 0f);
        currentHealth = maxHealth;
    }

    void Update()
    {
        // Holders destroyed while holding (e.g. enemy killed in the doorway) stop counting
        holders.RemoveWhere(holder => holder == null);

        if (wantsOpen && holders.Count == 0)
        {
            closeTimer -= Time.deltaTime;
            if (closeTimer <= 0f)
            {
                wantsOpen = false;
                currentHealth = maxHealth;
            }
        }

        Quaternion target = wantsOpen ? openRotation : closedRotation;
        hinge.localRotation = Quaternion.RotateTowards(hinge.localRotation, target, rotateSpeed * Time.deltaTime);
    }

    // Keeps the door open while held
    public void Hold(Object holder)
    {
        holders.Add(holder);
        Open();
    }

    public void Release(Object holder)
    {
        holders.Remove(holder);
    }

    void Open()
    {
        wantsOpen = true;
        closeTimer = closeDelay;
    }

    // ========================================================
    // BASHING
    // ========================================================

    public bool TryStartBashing(Object basher)
    {
        if (currentBasher != null && currentBasher != basher)
        {
            return false;
        }
        currentBasher = basher;
        return true;
    }

    public void StopBashing(Object basher)
    {
        if (currentBasher == basher)
        {
            currentBasher = null;
        }
    }

    public void Bash(Object basher, float damage)
    {
        if (currentBasher != basher || wantsOpen)
        {
            return;
        }

        currentHealth -= damage;
        Debug.Log($"{name} bashed for {damage} ({currentHealth}/{maxHealth})");

        if (currentHealth <= 0f)
        {
            currentBasher = null;
            Open();
        }
    }

    [ContextMenu("Debug: Bash 10")]
    void DebugBash()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("Debug Bash only works in Play mode");
            return;
        }

        if (TryStartBashing(this))
        {
            Bash(this, 10f);
            StopBashing(this);
        }
    }

    // ========================================================
    // PLAYER DETECTION
    // ========================================================

    void OnTriggerEnter(Collider other)
    {
        if (other.GetComponentInParent<PlayerController>() != null)
        {
            Hold(other);
        }
    }

    void OnTriggerExit(Collider other)
    {
        if (other.GetComponentInParent<PlayerController>() != null)
        {
            Release(other);
        }
    }
}
