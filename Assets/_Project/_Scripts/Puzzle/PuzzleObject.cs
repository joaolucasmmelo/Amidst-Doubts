using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

public enum PuzzleUseResult
{
    // The item is not needed here
    Rejected,
    // The item was one of the required ones, but others are still missing
    Accepted,
    // The last required item was used and the puzzle is solved
    Solved
}

// World object that opens the inventory in puzzle mode and is solved by using the required items on it.
// Its UniqueId lets the session remember the progress, so a solved puzzle stays solved when the scene is loaded again
[RequireComponent(typeof(UniqueId))]
public class PuzzleObject : MonoBehaviour, IInteractable, IInteractionPrompt
{
    [Serializable]
    class Requirement
    {
        public ItemData item;
        [Tooltip("Removes one unit of the item from the inventory when it is used here")]
        public bool consume = true;
    }

    [Tooltip("Items needed to solve the puzzle, in any order. Add the same item twice to require two units")]
    [SerializeField] List<Requirement> requiredItems = new List<Requirement>();

    [Tooltip("Where the puzzle camera goes. If empty, a point in front of the object is used")]
    [SerializeField] Transform cameraPoint;

    [Header("Interaction prompt")]
    [Tooltip("Optional: where the prompt's arrowhead points. If empty, just above the top of the object")]
    [SerializeField] Transform promptPoint;
    [Tooltip("Height of the arrowhead above the top of the object, in meters (when Prompt Point is empty)")]
    [SerializeField] float promptHeight = 0.15f;

    [Header("Events")]
    [Tooltip("Called every time a required item is used, except the last one")]
    [SerializeField] UnityEvent onItemAccepted;
    [Tooltip("Called once when the last required item is used")]
    [SerializeField] UnityEvent onSolved;
    [Tooltip("Called when the scene loads with this puzzle already solved earlier in the session. " +
             "Use it only to put the scene in its final state (door open, object moved), without sounds or rewards")]
    [SerializeField] UnityEvent onRestoredSolved;

    bool[] fulfilled;
    // "SceneName/id", null if the object has no id (then the progress is not remembered)
    string saveKey;

    public bool IsSolved { get; private set; }
    public Transform CameraPoint => cameraPoint;

    // Only the key is shown, without a name; a solved puzzle no longer shows the prompt
    public string PromptLabel => null;
    public Vector3 PromptAnchor => promptPoint != null ? promptPoint.position : PromptAnchors.Above(this, promptHeight);
    public bool PromptVisible => !IsSolved;

    void Awake()
    {
        fulfilled = new bool[requiredItems.Count];
        if (requiredItems.Count == 0)
        {
            Debug.LogWarning($"Puzzle '{name}' has no required items and can never be solved.", this);
        }
        if (cameraPoint == null)
        {
            cameraPoint = CreateDefaultCameraPoint();
        }

        // Also restores a partial progress: items already used here were consumed and must not be asked again
        saveKey = UniqueId.KeyOf(this);
        if (GameSession.TryGetPuzzleProgress(saveKey, out bool[] saved) && saved.Length == fulfilled.Length)
        {
            fulfilled = saved;
            IsSolved = fulfilled.Length > 0 && AllFulfilled();
        }
    }

    // In Start, so the objects the event points to have already run their own Awake
    void Start()
    {
        if (IsSolved)
        {
            onRestoredSolved.Invoke();
        }
    }

#if UNITY_EDITOR
    // Adds the UniqueId to puzzles that were placed in the scenes before it existed
    void OnValidate()
    {
        UniqueId.EnsureOn(this);
    }
#endif

    // Called by the PlayerInteractor; a solved puzzle no longer reacts
    public void Interact()
    {
        if (IsSolved)
        {
            return;
        }
        InventoryUI inventoryUI = FindFirstObjectByType<InventoryUI>();
        if (inventoryUI == null || inventoryUI.IsOpen)
        {
            return;
        }
        inventoryUI.OpenForPuzzle(this);
    }

    // The items this puzzle asks for (e.g. the key of a door lock)
    public IEnumerable<ItemData> RequiredItems
    {
        get
        {
            foreach (Requirement requirement in requiredItems)
            {
                yield return requirement.item;
            }
        }
    }

    // Checks the item against the requirements still missing; 'consume' tells the inventory whether to remove it
    public PuzzleUseResult TryUseItem(ItemData item, out bool consume)
    {
        consume = false;
        if (IsSolved)
        {
            return PuzzleUseResult.Rejected;
        }

        for (int i = 0; i < requiredItems.Count; i++)
        {
            if (fulfilled[i] || requiredItems[i].item != item)
            {
                continue;
            }

            fulfilled[i] = true;
            // Keys are kept after use (the player may want to look at them again)
            consume = requiredItems[i].consume && !item.IsKey;
            // Saved right away: the item is consumed now, so the progress can't wait for the scene to unload
            GameSession.SetPuzzleProgress(saveKey, fulfilled);

            if (AllFulfilled())
            {
                IsSolved = true;
                onSolved.Invoke();
                return PuzzleUseResult.Solved;
            }
            onItemAccepted.Invoke();
            return PuzzleUseResult.Accepted;
        }
        return PuzzleUseResult.Rejected;
    }

    bool AllFulfilled()
    {
        foreach (bool done in fulfilled)
        {
            if (!done)
            {
                return false;
            }
        }
        return true;
    }

    // Fallback camera point: 1.5m in front of the object, slightly above, looking at it
    Transform CreateDefaultCameraPoint()
    {
        Transform point = new GameObject("CameraPoint (auto)").transform;
        point.SetParent(transform, false);
        Vector3 position = transform.position + transform.forward * 1.5f + Vector3.up * 0.5f;
        point.SetPositionAndRotation(position, Quaternion.LookRotation(transform.position - position));
        return point;
    }

    // Shows where the camera will be when the puzzle is selected in the editor
    void OnDrawGizmosSelected()
    {
        if (cameraPoint == null)
        {
            return;
        }
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(cameraPoint.position, 0.1f);
        Gizmos.DrawRay(cameraPoint.position, cameraPoint.forward * 0.6f);
    }
}
