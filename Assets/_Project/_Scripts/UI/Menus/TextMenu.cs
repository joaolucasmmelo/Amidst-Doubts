using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

// Vertical list of text-only options, shared by the main menu and the pause menu.
// Navigated with the Inventory/Navigate + Confirm actions (W/S, arrows, gamepad) or by hovering and clicking with the mouse.
// Everything runs on unscaled time so it keeps working while the game is paused.
public class TextMenu : MonoBehaviour
{
    [Serializable]
    public class Option
    {
        public string id;
        public TextMeshProUGUI label;
        [TextArea] public string description;
    }

    [Header("Input")]
    [SerializeField] InputActionReference navigateAction;
    [SerializeField] InputActionReference confirmAction;
    [SerializeField] bool mouseInput = true;

    [Header("Options")]
    [SerializeField] List<Option> options = new List<Option>();
    // Optional: shows the description of the selected option
    [SerializeField] TextMeshProUGUI descriptionText;

    [Header("Selection feedback")]
    [SerializeField] float selectedOffset = 28f;
    [SerializeField] float slideSpeed = 14f;
    [SerializeField] Color normalColor = new Color(0.78f, 0.74f, 0.7f, 0.45f);
    [SerializeField] Color selectedColor = new Color(0.93f, 0.9f, 0.86f, 1f);
    // Subtle random alpha drop on the selected option, like a failing light bulb
    [SerializeField, Range(0f, 1f)] float flickerStrength = 0.35f;
    [SerializeField] Vector2 flickerInterval = new Vector2(1.5f, 5f);

    // Fired with the id of the option confirmed by keyboard, gamepad or mouse
    public event Action<string> Confirmed;

    public IReadOnlyList<Option> Options => options;
    public int SelectedIndex { get; private set; }

    // When false the menu is visible but ignores input (e.g. while a scene is loading)
    public bool Interactable { get; set; } = true;

    int lastDirection;
    float[] offsets = Array.Empty<float>();
    float nextFlicker;
    float flickerTimer;
    int enabledFrame = -1;

    bool HasInput => navigateAction != null && confirmAction != null;

    bool layoutFixed;

    // The description sat on the same line as the control hints (both at the bottom), and a long one ran
    // into them: it goes just above the hints, and wraps or shrinks instead of spilling sideways
    void FixDescriptionLayout()
    {
        if (layoutFixed || descriptionText == null)
        {
            return;
        }
        layoutFixed = true;
        RectTransform description = descriptionText.rectTransform;
        Transform hints = description.parent != null ? description.parent.Find("ControlHints") : null;
        if (hints is RectTransform hintsRect && Mathf.Approximately(description.anchorMin.y, 0f) && Mathf.Approximately(hintsRect.anchorMin.y, 0f))
        {
            float top = hintsRect.anchoredPosition.y + hintsRect.sizeDelta.y * (1f - hintsRect.pivot.y);
            Vector2 position = description.anchoredPosition;
            position.y = Mathf.Max(position.y, top + 16f);
            description.anchoredPosition = position;
        }
        descriptionText.textWrappingMode = TextWrappingModes.Normal;
        descriptionText.enableAutoSizing = true;
        descriptionText.fontSizeMax = descriptionText.fontSize;
        descriptionText.fontSizeMin = descriptionText.fontSize * 0.7f;
    }

    void OnEnable()
    {
        FixDescriptionLayout();
        enabledFrame = Time.frameCount;
        if (!HasInput)
        {
            Debug.LogError($"TextMenu on '{name}' has no navigate/confirm action assigned.", this);
            enabled = false;
            return;
        }
        // Not disabled in OnDisable: these actions are shared with the inventory
        navigateAction.action.Enable();
        confirmAction.action.Enable();
        ResetSelection();
    }

    void Update()
    {
        if (options.Count == 0)
        {
            return;
        }
        // Skips the frame the menu appears, so the press that opened it (e.g. confirming "Back" on another page) is not reused
        if (Interactable && Time.frameCount != enabledFrame)
        {
            HandleKeyboard();
            if (mouseInput)
            {
                HandleMouse();
            }
        }
        Animate(Time.unscaledDeltaTime);
    }

    // Selects the first option and places every label at its final position, so the menu never opens mid-animation
    public void ResetSelection(int index = 0)
    {
        if (!HasInput)
        {
            return;
        }
        // Consumes a direction already held (e.g. walking) so it does not count as a menu step
        ReadNavStep();
        EnsureOffsets();
        if (options.Count == 0)
        {
            return;
        }
        Select(Mathf.Clamp(index, 0, options.Count - 1));
        for (int i = 0; i < options.Count; i++)
        {
            offsets[i] = i == SelectedIndex ? selectedOffset : 0f;
            ApplyOffset(i);
        }
    }

    // Used for lists built at runtime, like the scene selection
    public void AddOption(string id, TextMeshProUGUI label, string description)
    {
        options.Add(new Option { id = id, label = label, description = description });
        EnsureOffsets();
    }

    // Same, at a given place in the list
    public void InsertOption(int index, string id, TextMeshProUGUI label, string description)
    {
        options.Insert(Mathf.Clamp(index, 0, options.Count), new Option { id = id, label = label, description = description });
        EnsureOffsets();
    }

    // Takes an option out of the menu and hides its label (e.g. a page not offered in this build)
    public void RemoveOption(string id)
    {
        int index = IndexOf(id);
        if (index < 0)
        {
            return;
        }
        if (options[index].label != null)
        {
            options[index].label.gameObject.SetActive(false);
        }
        options.RemoveAt(index);
        EnsureOffsets();
    }

    public int IndexOf(string id)
    {
        return options.FindIndex(option => option.id == id);
    }

    // Removes every option and destroys their labels (pages whose list changes, like the options page)
    public void ClearOptions()
    {
        foreach (Option option in options)
        {
            if (option.label != null)
            {
                Destroy(option.label.gameObject);
            }
        }
        options.Clear();
        EnsureOffsets();
    }

    // Shows the selected option's description again (after the language changed)
    public void RefreshDescription()
    {
        if (descriptionText != null && options.Count > 0)
        {
            descriptionText.text = Loc.T(options[SelectedIndex].description);
        }
    }

    void HandleKeyboard()
    {
        int step = ReadNavStep();
        if (step != 0)
        {
            Select((SelectedIndex + step + options.Count) % options.Count);
        }
        if (confirmAction.action.WasPressedThisFrame())
        {
            Confirm(SelectedIndex);
        }
    }

    void HandleMouse()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null || Cursor.lockState == CursorLockMode.Locked)
        {
            return;
        }
        Vector2 position = mouse.position.ReadValue();
        int hovered = -1;
        for (int i = 0; i < options.Count; i++)
        {
            // Overlay canvases use a null camera
            if (options[i].label.isActiveAndEnabled
                && RectTransformUtility.RectangleContainsScreenPoint(options[i].label.rectTransform, position, null))
            {
                hovered = i;
                break;
            }
        }
        if (hovered < 0)
        {
            return;
        }
        // Only steals the selection when the mouse actually moves, so a resting cursor does not fight the keyboard
        if (hovered != SelectedIndex && mouse.delta.ReadValue().sqrMagnitude > 0f)
        {
            Select(hovered);
        }
        if (mouse.leftButton.wasPressedThisFrame)
        {
            Select(hovered);
            Confirm(hovered);
        }
    }

    void Confirm(int index)
    {
        Confirmed?.Invoke(options[index].id);
    }

    void Select(int index)
    {
        SelectedIndex = index;
        for (int i = 0; i < options.Count; i++)
        {
            options[i].label.color = i == SelectedIndex ? selectedColor : normalColor;
        }
        if (descriptionText != null)
        {
            descriptionText.text = Loc.T(options[SelectedIndex].description);
        }
        flickerTimer = 0f;
        nextFlicker = UnityEngine.Random.Range(flickerInterval.x, flickerInterval.y);
    }

    // Smoothly pushes the selected label to the right and brings the others back
    void Animate(float deltaTime)
    {
        EnsureOffsets();
        float t = 1f - Mathf.Exp(-slideSpeed * deltaTime);
        for (int i = 0; i < options.Count; i++)
        {
            float target = i == SelectedIndex ? selectedOffset : 0f;
            offsets[i] = Mathf.Lerp(offsets[i], target, t);
            ApplyOffset(i);
        }

        if (flickerStrength <= 0f)
        {
            return;
        }
        flickerTimer += deltaTime;
        Color color = selectedColor;
        if (flickerTimer >= nextFlicker)
        {
            // Two quick dips, then wait for the next one
            float f = flickerTimer - nextFlicker;
            if (f < 0.18f)
            {
                color.a *= (f < 0.05f || (f > 0.1f && f < 0.14f)) ? 1f - flickerStrength : 1f;
            }
            else
            {
                flickerTimer = 0f;
                nextFlicker = UnityEngine.Random.Range(flickerInterval.x, flickerInterval.y);
            }
        }
        options[SelectedIndex].label.color = color;
    }

    // The offset goes into the text margin so it also works when the labels are inside a layout group
    void ApplyOffset(int i)
    {
        Vector4 margin = options[i].label.margin;
        margin.x = offsets[i];
        options[i].label.margin = margin;
    }

    void EnsureOffsets()
    {
        if (offsets.Length != options.Count)
        {
            Array.Resize(ref offsets, options.Count);
        }
    }

    // Reads vertical navigation, returning one step per press (-1 up, 1 down)
    int ReadNavStep()
    {
        float y = navigateAction.action.ReadValue<Vector2>().y;
        int direction = y > 0.5f ? -1 : y < -0.5f ? 1 : 0;

        if (direction == lastDirection)
        {
            return 0;
        }
        lastDirection = direction;
        return direction;
    }
}
