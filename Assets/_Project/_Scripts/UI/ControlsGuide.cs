using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Controls / guide page, opened from the main menu and the pause menu. The menu it was opened from fades away
// (its background stays: the "no signal" screen, or the darkened game), then the page comes in piece by piece:
// title, red rule, three sections of keys drawn as keycaps, a few short tips. Closing plays it backwards.
// Back (Q), Esc or Confirm closes it. Builds itself the first time, with the font of the menu that opened it
public class ControlsGuide : MonoBehaviour
{
    struct Row
    {
        public string key;
        public string action;
        public Row(string key, string action)
        {
            this.key = key;
            this.action = action;
        }
    }

    // Section title, then its keys (all through Loc)
    static readonly (string title, Row[] rows)[] Sections =
    {
        ("Explore", new[]
        {
            new Row("WASD", "Walk"),
            new Row("Shift", "Run"),
            new Row("Mouse", "Look around"),
            new Row("E", "Interact: items, doors, notes"),
        }),
        ("Combat", new[]
        {
            new Row("Right click", "Aim"),
            new Row("Left click", "Shoot"),
            new Row("R", "Reload"),
        }),
        ("Items", new[]
        {
            new Row("Tab", "Open the inventory"),
            new Row("Space", "Item actions"),
            new Row("Q", "Back"),
            new Row("Esc", "Pause"),
        }),
    };

    static readonly string[] Tips =
    {
        "Combine items in the inventory to make them stronger (herbs, for example).",
        "Write in the diaries to save your progress. Each entry uses one Ink.",
        "The creatures never enter the safe rooms.",
        "Hurt or out of breath, your aim shakes. Stand still while aiming to steady your hand.",
    };

    // Names of the menu's background pieces, which stay visible behind the page
    static readonly string[] KeepVisible = { "Background", "Vignette", "Grain", "Fader", "Scanline", "Noise", "Atmosphere" };

    static readonly Color Bone = new Color(0.9f, 0.87f, 0.82f);
    static readonly Color Blood = new Color(0.62f, 0.08f, 0.07f);
    static readonly Color DimBone = new Color(0.78f, 0.74f, 0.7f, 0.8f);

    const float MenuFade = 0.35f;
    const float PieceFade = 0.45f;
    const float Stagger = 0.06f;
    const float CloseFade = 0.3f;

    static ControlsGuide instance;
    static int closedFrame = -1;

    public static bool IsOpen { get; private set; }
    public static bool BlocksInput => IsOpen || busy || Time.frameCount == closedFrame;
    static bool busy;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        instance = null;
        IsOpen = false;
        busy = false;
        closedFrame = -1;
    }

    InputAction[] closeActions;
    CanvasGroup page;
    TMP_FontAsset font;
    Material fontMaterial;
    TMP_FontAsset titleFont;
    readonly List<(RectTransform rect, CanvasGroup group, Vector2 home)> pieces = new();
    readonly List<CanvasGroup> hiddenMenu = new();
    RectTransform rule;
    Action onClosed;
    int openedFrame;
    bool built;

    // Opens the guide over the menu under 'menuRoot' (its pieces fade away, its background stays)
    public static void Open(Transform menuRoot, Action closed = null)
    {
        if (IsOpen || busy)
        {
            return;
        }
        if (instance == null)
        {
            instance = new GameObject("ControlsGuide").AddComponent<ControlsGuide>();
            DontDestroyOnLoad(instance.gameObject);
        }
        // Built and switched on before the transition starts: a coroutine stops if its object is switched off
        instance.PickFonts(menuRoot);
        if (!instance.built)
        {
            instance.Build();
        }
        instance.gameObject.SetActive(true);
        instance.StartCoroutine(instance.Show(menuRoot, closed));
    }

    IEnumerator Show(Transform menuRoot, Action closed)
    {
        busy = true;
        onClosed = closed;
        Refresh();
        page.alpha = 0f;

        // The menu goes first
        CollectMenu(menuRoot);
        yield return FadeMenu(1f, 0f, MenuFade);

        // Then the page, piece by piece
        IsOpen = true;
        openedFrame = Time.frameCount;
        page.alpha = 1f;
        foreach (var piece in pieces)
        {
            piece.group.alpha = 0f;
        }
        float start = Time.unscaledTime;
        float total = PieceFade + Stagger * pieces.Count;
        while (Time.unscaledTime - start < total)
        {
            float elapsed = Time.unscaledTime - start;
            for (int i = 0; i < pieces.Count; i++)
            {
                float t = Mathf.Clamp01((elapsed - i * Stagger) / PieceFade);
                float eased = 1f - Mathf.Pow(1f - t, 3f);
                var piece = pieces[i];
                piece.group.alpha = eased;
                piece.rect.anchoredPosition = piece.home + new Vector2(0f, -18f * (1f - eased));
            }
            // The rule draws itself under the title
            rule.sizeDelta = new Vector2(Mathf.Lerp(0f, 460f, Mathf.Clamp01(elapsed / 0.6f)), rule.sizeDelta.y);
            yield return null;
        }
        foreach (var piece in pieces)
        {
            piece.group.alpha = 1f;
            piece.rect.anchoredPosition = piece.home;
        }
        rule.sizeDelta = new Vector2(460f, rule.sizeDelta.y);
        busy = false;
    }

    void Update()
    {
        if (!IsOpen || busy || Time.frameCount == openedFrame)
        {
            return;
        }
        foreach (InputAction action in closeActions)
        {
            if (action != null && action.WasPressedThisFrame())
            {
                StartCoroutine(Close());
                return;
            }
        }
    }

    IEnumerator Close()
    {
        busy = true;
        for (float t = 0f; t < CloseFade; t += Time.unscaledDeltaTime)
        {
            page.alpha = 1f - t / CloseFade;
            yield return null;
        }
        page.alpha = 0f;
        IsOpen = false;
        yield return FadeMenu(0f, 1f, MenuFade);
        foreach (CanvasGroup group in hiddenMenu)
        {
            if (group != null) group.alpha = 1f;
        }
        hiddenMenu.Clear();
        busy = false;
        closedFrame = Time.frameCount;
        Action closed = onClosed;
        onClosed = null;
        closed?.Invoke();
        // Last: switching the object off ends this coroutine
        gameObject.SetActive(false);
    }

    // Every piece of the menu but its background
    void CollectMenu(Transform menuRoot)
    {
        hiddenMenu.Clear();
        if (menuRoot == null)
        {
            return;
        }
        foreach (Transform child in menuRoot)
        {
            if (!child.gameObject.activeSelf || Array.Exists(KeepVisible, keep => child.name.Contains(keep)))
            {
                continue;
            }
            CanvasGroup group = child.GetComponent<CanvasGroup>();
            if (group == null) group = child.gameObject.AddComponent<CanvasGroup>();
            hiddenMenu.Add(group);
        }
    }

    IEnumerator FadeMenu(float from, float to, float duration)
    {
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            float a = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / duration));
            foreach (CanvasGroup group in hiddenMenu)
            {
                if (group != null) group.alpha = a;
            }
            yield return null;
        }
        foreach (CanvasGroup group in hiddenMenu)
        {
            if (group != null) group.alpha = to;
        }
    }

    // ---------- Content ----------

    TextMeshProUGUI titleText;
    readonly List<TextMeshProUGUI> sectionTitles = new();
    readonly List<(TextMeshProUGUI key, RectTransform cap, TextMeshProUGUI action)> rows = new();
    readonly List<TextMeshProUGUI> tipTexts = new();
    TextMeshProUGUI hints;

    // Texts in the current language; keycaps resized to their label
    void Refresh()
    {
        titleText.text = Loc.T("Controls");
        int r = 0;
        for (int s = 0; s < Sections.Length; s++)
        {
            sectionTitles[s].text = Loc.T(Sections[s].title).ToUpperInvariant();
            foreach (Row row in Sections[s].rows)
            {
                var item = rows[r++];
                item.key.text = Loc.T(row.key);
                item.action.text = Loc.T(row.action);
                float width = Mathf.Max(64f, item.key.GetPreferredValues(item.key.text).x + 34f);
                item.cap.sizeDelta = new Vector2(width, item.cap.sizeDelta.y);
                RectTransform actionRect = item.action.rectTransform;
                actionRect.anchoredPosition = new Vector2(width + 22f, actionRect.anchoredPosition.y);
            }
        }
        for (int i = 0; i < Tips.Length; i++)
        {
            tipTexts[i].text = $"<color=#9E1412>-</color>  {Loc.T(Tips[i])}";
        }
        hints.text = $"<color=#BF1F1A>[Q]</color> {Loc.T("Back")}";
    }

    void Build()
    {
        built = true;
        closeActions = new[]
        {
            InputSystem.actions?.FindAction("Inventory/Cancel"),
            InputSystem.actions?.FindAction("Inventory/Pause"),
            InputSystem.actions?.FindAction("Inventory/Confirm"),
        };
        foreach (InputAction action in closeActions)
        {
            action?.Enable();
        }

        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // Over the pause menu (100) and the main menu
        canvas.sortingOrder = 150;
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        page = gameObject.AddComponent<CanvasGroup>();
        page.blocksRaycasts = false;

        // A soft dark band behind the content, so the background never fights with the text
        Image shade = new GameObject("Shade").AddComponent<Image>();
        shade.transform.SetParent(transform, false);
        shade.color = new Color(0f, 0f, 0f, 0.55f);
        shade.raycastTarget = false;
        shade.rectTransform.anchorMin = Vector2.zero;
        shade.rectTransform.anchorMax = Vector2.one;
        shade.rectTransform.sizeDelta = Vector2.zero;

        // Title and its rule
        RectTransform titleBlock = Piece("TitleBlock", new Vector2(150f, -80f), new Vector2(1200f, 160f));
        titleText = Text("Title", titleBlock, 110f, TextAlignmentOptions.BottomLeft, Bone, titleFont);
        Stretch(titleText.rectTransform, 0f, 30f);
        Image ruleImage = new GameObject("Rule").AddComponent<Image>();
        ruleImage.transform.SetParent(titleBlock, false);
        ruleImage.color = Blood;
        ruleImage.raycastTarget = false;
        rule = ruleImage.rectTransform;
        rule.anchorMin = rule.anchorMax = new Vector2(0f, 0f);
        rule.pivot = new Vector2(0f, 0.5f);
        rule.anchoredPosition = new Vector2(4f, 14f);
        rule.sizeDelta = new Vector2(0f, 3f);

        // Three sections side by side
        float[] columns = { 150f, 720f, 1290f };
        for (int s = 0; s < Sections.Length; s++)
        {
            (string title, Row[] list) = Sections[s];
            RectTransform section = Piece($"Section_{title}", new Vector2(columns[s], -300f), new Vector2(520f, 440f));

            TextMeshProUGUI header = Text("Header", section, 40f, TextAlignmentOptions.TopLeft, new Color(0.85f, 0.2f, 0.16f), font);
            header.characterSpacing = 6f;
            Place(header.rectTransform, new Vector2(0f, 0f), new Vector2(520f, 50f));
            sectionTitles.Add(header);
            Image underline = new GameObject("Underline").AddComponent<Image>();
            underline.transform.SetParent(section, false);
            underline.color = new Color(Blood.r, Blood.g, Blood.b, 0.5f);
            underline.raycastTarget = false;
            Place(underline.rectTransform, new Vector2(0f, -56f), new Vector2(380f, 2f));

            for (int i = 0; i < list.Length; i++)
            {
                float y = -84f - i * 82f;
                RectTransform cap = Keycap(section, new Vector2(0f, y), out TextMeshProUGUI keyText);
                TextMeshProUGUI action = Text("Action", section, 32f, TextAlignmentOptions.MidlineLeft, Bone, font);
                action.textWrappingMode = TextWrappingModes.Normal;
                Place(action.rectTransform, new Vector2(90f, y), new Vector2(330f, 58f));
                action.enableAutoSizing = true;
                action.fontSizeMin = 22f;
                action.fontSizeMax = 32f;
                rows.Add((keyText, cap, action));
            }
        }

        // Tips across the bottom
        RectTransform tipsBlock = Piece("Tips", new Vector2(150f, -790f), new Vector2(1620f, 194f));
        for (int i = 0; i < Tips.Length; i++)
        {
            TextMeshProUGUI tip = Text($"Tip{i}", tipsBlock, 28f, TextAlignmentOptions.TopLeft, DimBone, font);
            Place(tip.rectTransform, new Vector2(0f, -i * 44f), new Vector2(1620f, 44f));
            tipTexts.Add(tip);
        }

        hints = Text("Hints", transform, 30f, TextAlignmentOptions.BottomRight, Bone, font);
        hints.rectTransform.anchorMin = hints.rectTransform.anchorMax = new Vector2(1f, 0f);
        hints.rectTransform.pivot = new Vector2(1f, 0f);
        hints.rectTransform.anchoredPosition = new Vector2(-60f, 50f);
        hints.rectTransform.sizeDelta = new Vector2(600f, 50f);

        gameObject.SetActive(false);
    }

    // A part of the page that fades and rises in on its own turn
    RectTransform Piece(string name, Vector2 position, Vector2 size)
    {
        RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(transform, false);
        Place(rect, position, size);
        CanvasGroup group = rect.gameObject.AddComponent<CanvasGroup>();
        pieces.Add((rect, group, position));
        return rect;
    }

    // A dark key with a thin red border and its label
    RectTransform Keycap(RectTransform parent, Vector2 position, out TextMeshProUGUI label)
    {
        Image border = new GameObject("Keycap").AddComponent<Image>();
        border.transform.SetParent(parent, false);
        border.color = new Color(Blood.r, Blood.g, Blood.b, 0.85f);
        border.raycastTarget = false;
        RectTransform rect = border.rectTransform;
        Place(rect, position, new Vector2(64f, 56f));

        Image face = new GameObject("Face").AddComponent<Image>();
        face.transform.SetParent(rect, false);
        face.color = new Color(0.07f, 0.05f, 0.05f, 0.95f);
        face.raycastTarget = false;
        Stretch(face.rectTransform, 2f, 2f);

        label = Text("Key", rect, 30f, TextAlignmentOptions.Center, Bone, font);
        Stretch(label.rectTransform, 6f, 2f);
        label.textWrappingMode = TextWrappingModes.NoWrap;
        return rect;
    }

    TextMeshProUGUI Text(string name, Transform parent, float size, TextAlignmentOptions alignment, Color color, TMP_FontAsset withFont)
    {
        TextMeshProUGUI text = new GameObject(name).AddComponent<TextMeshProUGUI>();
        text.transform.SetParent(parent, false);
        if (withFont != null)
        {
            text.font = withFont;
            if (withFont == font && fontMaterial != null) text.fontSharedMaterial = fontMaterial;
        }
        text.fontSize = size;
        text.alignment = alignment;
        text.color = color;
        text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        return text;
    }

    // The menu's own fonts: its option labels for the text, its title (if any) for the page title
    void PickFonts(Transform menuRoot)
    {
        if (font != null)
        {
            return;
        }
        TextMenu menu = menuRoot != null ? menuRoot.GetComponentInChildren<TextMenu>(true) : null;
        if (menu == null) menu = FindFirstObjectByType<TextMenu>(FindObjectsInactive.Include);
        if (menu != null && menu.Options.Count > 0 && menu.Options[0].label != null)
        {
            font = menu.Options[0].label.font;
            fontMaterial = menu.Options[0].label.fontSharedMaterial;
        }
        titleFont = font;
        if (menuRoot != null)
        {
            foreach (TMP_Text text in menuRoot.GetComponentsInChildren<TMP_Text>(true))
            {
                if (text.name == "Title" && text.font != null)
                {
                    titleFont = text.font;
                    break;
                }
            }
        }
    }

    // Anchored to the top left corner of its parent
    static void Place(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    static void Stretch(RectTransform rect, float horizontal, float vertical)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(horizontal, vertical);
        rect.offsetMax = new Vector2(-horizontal, -vertical);
    }
}
