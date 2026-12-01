using UnityEngine;

// Interactables that show an on-screen prompt ([key] + label) while the player is aiming at them
public interface IInteractionPrompt
{
    // Text shown beside the key, e.g. the item name. Null or empty shows only the key
    string PromptLabel { get; }

    // World point the arrowhead points at (usually just above the object)
    Vector3 PromptAnchor { get; }

    // Checked every frame: false hides the prompt while interacting would do nothing
    // (e.g. a solved puzzle, a door the player is too far from)
    bool PromptVisible => true;
}

// Anchor points shared by the interactables
public static class PromptAnchors
{
    // Just above the visible top of the object (renderer bounds, or collider bounds without a renderer)
    public static Vector3 Above(Component owner, float height)
    {
        Renderer visual = owner.GetComponentInChildren<Renderer>();
        Collider body = owner.GetComponentInChildren<Collider>();
        Bounds bounds;
        if (visual != null)
        {
            bounds = visual.bounds;
        }
        else if (body != null)
        {
            bounds = body.bounds;
        }
        else
        {
            return owner.transform.position + Vector3.up * height;
        }
        return new Vector3(bounds.center.x, bounds.max.y + height, bounds.center.z);
    }
}
