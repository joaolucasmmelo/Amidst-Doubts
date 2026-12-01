using System;
using System.Collections.Generic;
using UnityEngine;

// Hides the first-person arms and gun (everything under "ViewmodelHolder") without touching the objects:
// the player camera is a child of the arms rig, so disabling or moving the holder would take the camera along
public static class ViewmodelMeshes
{
    // Turns off the visible viewmodel meshes of the player that owns 'anyPart'; returns them to turn back on
    public static Renderer[] Hide(Transform anyPart)
    {
        Transform holder = null;
        foreach (Transform child in anyPart.root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == "ViewmodelHolder")
            {
                holder = child;
                break;
            }
        }
        if (holder == null)
        {
            return Array.Empty<Renderer>();
        }
        var hidden = new List<Renderer>();
        foreach (Renderer renderer in holder.GetComponentsInChildren<Renderer>())
        {
            // Props shown on purpose next to the camera (the drink bottle, the diary) stay visible
            if (renderer.enabled && renderer.GetComponentInParent<DrinkAnimation>() == null)
            {
                renderer.enabled = false;
                hidden.Add(renderer);
            }
        }
        return hidden.ToArray();
    }
}
