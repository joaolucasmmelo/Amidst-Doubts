using UnityEngine;

public enum BodyPart
{
    Torso,
    Head,
    LeftArm,
    RightArm,
    LeftLeg,
    RightLeg
}

// A trigger collider on one bone of an enemy: hits on it reach the EnemyHealth above it with the
// body part, so each part can take more or less damage. Triggers don't push the player or doors and
// are skipped by vision and ground casts; PlayerShooting hits them on purpose.
// Built by Tools > Amidst Doubts > Setup Hollow Hitboxes
public class Hitbox : MonoBehaviour, IDamageable
{
    [SerializeField] BodyPart part;

    EnemyHealth owner;

    public BodyPart Part => part;

    public void Setup(BodyPart bodyPart)
    {
        part = bodyPart;
    }

    void Awake()
    {
        owner = GetComponentInParent<EnemyHealth>();
    }

    public void TakeDamage(float amount)
    {
        if (owner != null)
        {
            owner.TakeHit(amount, part);
        }
    }

    // A shot: also where it hit and which way it was going, for the hit reaction
    public void TakeShot(float amount, Vector3 point, Vector3 direction)
    {
        if (owner != null)
        {
            owner.TakeHit(amount, part, point, direction);
        }
    }
}
