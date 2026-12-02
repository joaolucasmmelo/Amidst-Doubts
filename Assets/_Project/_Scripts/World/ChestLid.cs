using UnityEngine;

// Opens the chest's lid while the item box screen is up and the player is next to this chest, closes it
// afterwards. Purely visual: ItemBox does the work. Runs on real time because the inventory freezes the game
public class ChestLid : MonoBehaviour
{
    [Tooltip("Pivot on the hinge line; rotated around its local X axis")]
    [SerializeField] Transform hinge;
    [Tooltip("Degrees around the hinge's X axis when fully open (the sign picks the direction)")]
    [SerializeField] float openAngle = -100f;
    [SerializeField] float openTime = 0.35f;
    [Tooltip("Only the chest the player is standing at opens, even with several in the scene")]
    [SerializeField] float playerDistance = 3f;

    Quaternion closedRotation;
    Transform player;
    float amount;

    void Awake()
    {
        if (hinge != null)
        {
            closedRotation = hinge.localRotation;
        }
    }

    void Update()
    {
        if (hinge == null)
        {
            return;
        }
        float target = ShouldBeOpen() ? 1f : 0f;
        // Creaks open as it starts lifting, thuds when it's down again
        if (target > 0f && amount <= 0f)
        {
            SoundBank.Play(Sounds.ChestOpen, transform.position, 0.9f);
        }
        bool wasOpen = amount > 0f;
        amount = Mathf.MoveTowards(amount, target, Time.unscaledDeltaTime / Mathf.Max(0.01f, openTime));
        // Ease out on the way up, so the lid swings and settles
        float eased = 1f - (1f - amount) * (1f - amount);
        hinge.localRotation = closedRotation * Quaternion.Euler(openAngle * eased, 0f, 0f);
        if (wasOpen && amount <= 0f)
        {
            SoundBank.Play(Sounds.ChestClose, transform.position, 0.9f);
        }
    }

    bool ShouldBeOpen()
    {
        if (!ItemBoxPanel.IsShowing)
        {
            return false;
        }
        if (player == null)
        {
            PlayerHealth health = FindFirstObjectByType<PlayerHealth>();
            player = health != null ? health.transform : null;
        }
        return player == null || (player.position - transform.position).sqrMagnitude <= playerDistance * playerDistance;
    }
}
