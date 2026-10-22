using UnityEngine;

public class EnemyHealth : MonoBehaviour, IDamageable
{
    float currentHealth;
    float maxHealth;

    public void Setup(EnemyData data)
    {
        maxHealth = data.maxHealth;
        currentHealth = maxHealth;
    }

    public void TakeDamage(float amount)
    {
        currentHealth -= amount;
        Debug.Log($"{name} took {amount} damage ({currentHealth}/{maxHealth})");

        if (currentHealth <= 0f)
        {
            Destroy(gameObject);
        }
    }
}
