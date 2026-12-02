using UnityEngine;

public class TestTarget : MonoBehaviour, IDamageable
{
    [SerializeField] float maxHealth = 30f;

    float currentHealth;

    void Start()
    {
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
