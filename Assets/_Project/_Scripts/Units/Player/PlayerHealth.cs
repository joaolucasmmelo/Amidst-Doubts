using System;
using UnityEngine;

// The player has a few whole lives instead of hit points (Resident Evil style): an enemy that connects grabs
// the player and bites, which costs one life whatever its damage. While held the player can't lose another one;
// only a new grab after being released can. Hits without a grab (a crawling enemy) also cost one life.
// Healing items give lives back.
public class PlayerHealth : MonoBehaviour, IDamageable, IHealable
{
    [SerializeField, Min(1)] int maxLives = 5;

    int lives;
    PlayerGrab grab;
    // GrabCount of the hold that already cost a life (-1 = none)
    int damagedGrab = -1;

    public int Lives => lives;
    public int MaxLives => maxLives;
    public bool IsDead => lives <= 0;

    // (current lives, max lives); also raised once in Start so a HUD can draw the initial state
    public event Action<int, int> LivesChanged;
    // Raised once per instance, when the last life is lost
    public event Action Died;

    // Static mirror of Died, for UI that lives in another prefab (game over screen, pause menu)
    public static event Action<PlayerHealth> PlayerDied;
    public static bool PlayerIsDead { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        PlayerDied = null;
        PlayerIsDead = false;
    }

    // Full lives in the first scene; afterwards, the lives the player had when leaving the last one
    void Start()
    {
        PlayerIsDead = false;
        // May be added by an enemy at runtime, so it is looked up again when needed
        grab = GetComponent<PlayerGrab>();
        PlayerSave save = GameSession.Player;
        lives = save.hasLives ? Mathf.Clamp(save.lives, 1, maxLives) : maxLives;
        LivesChanged?.Invoke(lives, maxLives);
    }

    void OnDestroy()
    {
        // A dead player never carries 0 lives into the next scene (retry and main menu reset the session anyway)
        if (GameSession.SavesOnUnload(gameObject) && !IsDead)
        {
            WriteTo(GameSession.Player);
        }
    }

    // Also called when saving to a file, while the scene is still running
    public void WriteTo(PlayerSave save)
    {
        save.hasLives = true;
        save.lives = lives;
    }

    // The amount is ignored on purpose: any hit is one life
    public void TakeDamage(float amount)
    {
        if (IsDead || amount <= 0f)
        {
            return;
        }
        if (grab == null)
        {
            grab = GetComponent<PlayerGrab>();
        }
        if (grab != null && grab.IsGrabbed)
        {
            // One life per grab, however long the bite lasts
            if (damagedGrab == grab.GrabCount)
            {
                return;
            }
            damagedGrab = grab.GrabCount;
        }

        lives--;
        Debug.Log($"Player lost a life ({lives}/{maxLives})");
        // The flesh torn by the bite, then the scream
        SoundBank.Play(Sounds.HollowBite, transform.position, 1f, 0f);
        SoundBank.Play(Sounds.PlayerHurt, transform.position, 1f, 0f, 0.3f);
        LivesChanged?.Invoke(lives, maxLives);

        if (IsDead)
        {
            PlayerIsDead = true;
            Debug.Log("Player died");
            Died?.Invoke();
            PlayerDied?.Invoke(this);
        }
    }

    // Gives back whole lives (an amount below 1 still counts as one; infinity = all of them).
    // Fails when dead or already full, so the item is not consumed
    public bool CanHeal => !IsDead && lives < maxLives;

    public bool TryHeal(float amount)
    {
        if (IsDead || lives >= maxLives)
        {
            return false;
        }

        int before = lives;
        int restore = float.IsPositiveInfinity(amount) ? maxLives : Mathf.Max(1, Mathf.FloorToInt(amount));
        lives = Mathf.Min(lives + restore, maxLives);
        Debug.Log($"Player recovered {lives - before} life(s) ({lives}/{maxLives})");
        LivesChanged?.Invoke(lives, maxLives);
        return true;
    }
}
