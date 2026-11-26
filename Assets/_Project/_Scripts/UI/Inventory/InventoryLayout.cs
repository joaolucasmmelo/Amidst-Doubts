using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Switches the inventory UI between the normal layout and the puzzle layout (grid on the right, object visible)
public class InventoryLayout : MonoBehaviour
{
    // The inventory elements are stretched children of the full-screen panel, so anchors alone define their place
    [Serializable]
    class Entry
    {
        public RectTransform target;
        public Vector2 puzzleAnchorMin;
        public Vector2 puzzleAnchorMax;

        [NonSerialized] public Vector2 normalAnchorMin;
        [NonSerialized] public Vector2 normalAnchorMax;
    }

    [SerializeField] List<Entry> entries = new List<Entry>();

    [Header("Background")]
    [SerializeField] Image background;
    [SerializeField, Range(0f, 1f)] float puzzleBackgroundAlpha = 0f;

    [Header("Control hints")]
    [SerializeField] TextMeshProUGUI controlHints;
    [SerializeField] TextAlignmentOptions puzzleHintsAlignment = TextAlignmentOptions.Left;

    bool captured;
    float normalBackgroundAlpha;
    TextAlignmentOptions normalHintsAlignment;

    public bool IsPuzzleLayout { get; private set; }

    // Applies the puzzle layout or restores the layout the prefab was authored with
    public void Apply(bool puzzle)
    {
        CaptureNormal();
        IsPuzzleLayout = puzzle;

        foreach (Entry entry in entries)
        {
            if (entry.target == null)
            {
                continue;
            }
            entry.target.anchorMin = puzzle ? entry.puzzleAnchorMin : entry.normalAnchorMin;
            entry.target.anchorMax = puzzle ? entry.puzzleAnchorMax : entry.normalAnchorMax;
        }
        if (background != null)
        {
            Color color = background.color;
            color.a = puzzle ? puzzleBackgroundAlpha : normalBackgroundAlpha;
            background.color = color;
        }
        if (controlHints != null)
        {
            controlHints.alignment = puzzle ? puzzleHintsAlignment : normalHintsAlignment;
        }
    }

    // The normal layout is whatever the prefab has, read once before the first switch
    void CaptureNormal()
    {
        if (captured)
        {
            return;
        }
        captured = true;
        foreach (Entry entry in entries)
        {
            if (entry.target != null)
            {
                entry.normalAnchorMin = entry.target.anchorMin;
                entry.normalAnchorMax = entry.target.anchorMax;
            }
        }
        if (background != null)
        {
            normalBackgroundAlpha = background.color.a;
        }
        if (controlHints != null)
        {
            normalHintsAlignment = controlHints.alignment;
        }
    }

    // Fills the entries with the default puzzle layout, finding the inventory elements by name
    public void SetupDefaults(Transform panel)
    {
        entries.Clear();
        AddDefault(panel, "GridArea", new Vector2(0.55f, 0.40f), new Vector2(0.97f, 0.92f));
        AddDefault(panel, "ItemInfoPanel", new Vector2(0.55f, 0.12f), new Vector2(0.97f, 0.37f));
        AddDefault(panel, "ItemActionMenu", new Vector2(0.36f, 0.40f), new Vector2(0.53f, 0.68f));
        AddDefault(panel, "ControlHints", new Vector2(0.02f, 0.015f), new Vector2(0.60f, 0.075f));

        background = panel.GetComponent<Image>();
        Transform hints = FindDeep(panel, "ControlHints");
        controlHints = hints != null ? hints.GetComponent<TextMeshProUGUI>() : null;
    }

    void AddDefault(Transform panel, string childName, Vector2 anchorMin, Vector2 anchorMax)
    {
        Transform child = FindDeep(panel, childName);
        if (child == null)
        {
            Debug.LogWarning($"InventoryLayout: '{childName}' not found under {panel.name}.", this);
            return;
        }
        entries.Add(new Entry { target = (RectTransform)child, puzzleAnchorMin = anchorMin, puzzleAnchorMax = anchorMax });
    }

    static Transform FindDeep(Transform parent, string childName)
    {
        foreach (Transform child in parent)
        {
            if (child.name == childName)
            {
                return child;
            }
            Transform found = FindDeep(child, childName);
            if (found != null)
            {
                return found;
            }
        }
        return null;
    }

    // Editor: adding the component fills the defaults automatically
    void Reset()
    {
        Transform panel = FindDeep(transform, "InventoryPanel");
        if (panel != null)
        {
            SetupDefaults(panel);
        }
    }

    // Editor: arrange the elements where you want them in puzzle mode, then use this to save their anchors
    [ContextMenu("Capture current anchors as puzzle layout")]
    void CapturePuzzleLayout()
    {
        foreach (Entry entry in entries)
        {
            if (entry.target != null)
            {
                entry.puzzleAnchorMin = entry.target.anchorMin;
                entry.puzzleAnchorMax = entry.target.anchorMax;
            }
        }
#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
    }
}
