using UnityEngine;

// Interactables that show an on-screen prompt ([key] + label) while the player is aiming at them
public interface IInteractionPrompt
{
    // Text shown beside the key, e.g. the item name
    string PromptLabel { get; }

    // World point the arrowhead points at (usually just above the object)
    Vector3 PromptAnchor { get; }
}
