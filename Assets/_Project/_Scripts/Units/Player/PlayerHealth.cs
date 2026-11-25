using UnityEngine;

public class PlayerHealth : MonoBehaviour, IDamageable
{
    [SerializeField] float maxHealth = 100f;

    float currentHealth;

    public float Health => currentHealth;
    public float MaxHealth => maxHealth;

    void Start()
    {
        currentHealth = maxHealth;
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
