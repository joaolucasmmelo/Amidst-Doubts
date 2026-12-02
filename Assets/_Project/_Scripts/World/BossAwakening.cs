using UnityEngine;

// The boss waking up: its roar sounds through the house as soon as the pickup screen of the key closes, whether
// the key was taken or left there. Once per run of the scene. Goes on the Act 4 group (Tools > Amidst Doubts > House > Add Boss)
public class BossAwakening : MonoBehaviour
{
    [Tooltip("Item whose pickup wakes the boss (the Padlock Key)")]
    [SerializeField] ItemData key;
    [SerializeField, Range(0f, 1f)] float volume = 1f;

    // Once per run of the scene (a retry or a loaded save can wake it again)
    bool roared;

    void OnEnable()
    {
        InventoryUI.PickupScreenClosed += OnPickupClosed;
    }

    void OnDisable()
    {
        InventoryUI.PickupScreenClosed -= OnPickupClosed;
    }

    void OnPickupClosed(ItemData item)
    {
        if (roared || item == null || item != key)
        {
            return;
        }
        roared = true;
        // Flat: heard the same wherever the player is
        Camera view = Camera.main;
        SoundBank.Play(Sounds.BossRoar, view != null ? view.transform.position : transform.position, volume, 0f, 0.3f, 0f);
    }
}
