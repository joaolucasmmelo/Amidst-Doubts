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

// World object that opens the inventory in puzzle mode and is solved by using the required items on it
public class PuzzleObject : MonoBehaviour, IInteractable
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

    [Header("Events")]
    [Tooltip("Called every time a required item is used, except the last one")]
    [SerializeField] UnityEvent onItemAccepted;
    [Tooltip("Called once when the last required item is used")]
    [SerializeField] UnityEvent onSolved;

    bool[] fulfilled;

    public bool IsSolved { get; private set; }
    public Transform CameraPoint => cameraPoint;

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
    }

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
            consume = requiredItems[i].consume;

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
