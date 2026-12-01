using UnityEngine;
using UnityEngine.Events;

// Fires once when an item first enters the inventory (e.g. taking the Padlock Key wakes the Act 4 Hollows).
// Saved like a puzzle: a scene loaded after it fired calls onRestored instead
[RequireComponent(typeof(UniqueId))]
public class ItemTrigger : MonoBehaviour
{
    const float CheckInterval = 0.25f;

    [SerializeField] ItemData item;
    [SerializeField] UnityEvent onTriggered;
    [Tooltip("Called when the scene loads after it already fired. Only put the scene in its final state")]
    [SerializeField] UnityEvent onRestored;

    Inventory inventory;
    string saveKey;
    bool fired;
    float nextCheck;

    void Awake()
    {
        saveKey = UniqueId.KeyOf(this);
        fired = GameSession.TryGetPuzzleProgress(saveKey, out bool[] saved) && saved.Length == 1 && saved[0];
    }

    void Start()
    {
        if (fired)
        {
            onRestored.Invoke();
        }
        inventory = FindFirstObjectByType<Inventory>();
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        UniqueId.EnsureOn(this);
    }
#endif

    void Update()
    {
        if (fired || item == null || inventory == null || Time.time < nextCheck)
        {
            return;
        }
        nextCheck = Time.time + CheckInterval;
        if (inventory.CountOf(item) > 0)
        {
            fired = true;
            GameSession.SetPuzzleProgress(saveKey, new[] { true });
            onTriggered.Invoke();
        }
    }
}
