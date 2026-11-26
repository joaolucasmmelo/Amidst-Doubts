using UnityEngine;

public class PlayerHealth : MonoBehaviour, IDamageable, IHealable
{
    [SerializeField] float maxHealth = 100f;

    float currentHealth;

    public float Health => currentHealth;
    public float MaxHealth => maxHealth;

    void Start()
    {
        currentHealth = maxHealth;
    }

    // Heals up to the max health; fails when dead or already at full health, so the item is kept
    public bool TryHeal(float amount)
    {
        if (currentHealth <= 0f || currentHealth >= maxHealth)
        {
            return false;
        }

        float before = currentHealth;
        currentHealth = Mathf.Min(currentHealth + amount, maxHealth);
        Debug.Log($"Player healed {currentHealth - before} ({currentHealth}/{maxHealth})");
        return true;
    }

    public void TakeDamage(float amount)
    {
        if (currentHealth <= 0f)
        {
            return;
        }

        currentHealth = Mathf.Max(currentHealth - amount, 0f);
        Debug.Log($"Player took {amount} damage ({currentHealth}/{maxHealth})");

        if (currentHealth <= 0f)
        {
            // No game over yet
            Debug.Log("Player died");
        }
    }
}
