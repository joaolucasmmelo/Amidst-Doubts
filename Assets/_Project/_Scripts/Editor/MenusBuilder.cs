using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

// Editor helper that (re)builds the menus: TMP font assets, the MainMenu scene and the pause menu prefab.
// Run from Tools/Amidst Doubts, or headless:
//   Unity -batchmode -projectPath . -executeMethod MenusBuilder.BuildAllBatch -logFile -
public static class MenusBuilder
{
    const string InputAssetPath = "Assets/_Project/Settings/InputSystem_Actions.inputactions";
    const string FontsFolder = "Assets/_Project/Fonts";
    const string TitleFontSource = FontsFolder + "/Ballad of Dwight Frye.ttf";
    const string MenuFontSource = FontsFolder + "/Hauntress.otf";
    const string TitleFontAssetPath = FontsFolder + "/TitleFont SDF.asset";
    const string MenuFontAssetPath = FontsFolder + "/MenuFont SDF.asset";
    const string MainMenuScenePath = "Assets/_Project/Scenes/MainMenu.unity";
    const string PausePrefabPath = "Assets/_Project/Prefabs/UI/PauseMenuCanvas.prefab";

    // ASCII + Latin-1 (accents), baked into a static atlas so play mode never dirties the font assets in git
    static readonly string Charset = BuildCharset();

    static readonly Color Bone = new Color(0.88f, 0.85f, 0.8f, 1f);
    static readonly Color Dim = new Color(0.78f, 0.74f, 0.7f, 0.45f);
    static readonly Color Blood = new Color(0.62f, 0.08f, 0.07f, 1f);
    static readonly Color HintRed = new Color(0.75f, 0.12f, 0.1f, 1f);

    [MenuItem("Tools/Amidst Doubts/Menus/Build Everything")]
    static void BuildAll()
    {
        BuildFonts();
        BuildMainMenuScene();
        UpgradePauseMenuPrefab();
        PutMainMenuFirstInBuild();
    }

    // Entry point for -executeMethod
    public static void BuildAllBatch()
    {
        try
        {
            BuildAll();
            AssetDatabase.SaveAssets();
            EditorApplication.Exit(0);
        }
        catch (System.Exception e)
        {
            Debug.LogException(e);
            EditorApplication.Exit(1);
        }
    }

    [MenuItem("Tools/Amidst Doubts/Menus/Rebuild Font Assets")]
    static void RebuildFonts()
    {
        AssetDatabase.DeleteAsset(TitleFontAssetPath);
        AssetDatabase.DeleteAsset(MenuFontAssetPath);
        BuildFonts();
    }

    // ---------------------------------------------------------------- fonts

    static void BuildFonts()
    {
        CreateFontAsset(TitleFontSource, TitleFontAssetPath, 96, 10);
        CreateFontAsset(MenuFontSource, MenuFontAssetPath, 72, 8);
    }

    static TMP_FontAsset CreateFontAsset(string sourcePath, string assetPath, int pointSize, int padding)
    {
        TMP_FontAsset existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
        if (existing != null)
        {
            // A finished asset is static and has glyphs; anything else is left over from a failed run
            if (existing.atlasPopulationMode == AtlasPopulationMode.Static && existing.glyphTable.Count > 0)
            {
                return existing;
            }
            AssetDatabase.DeleteAsset(assetPath);
        }
        Font font = AssetDatabase.LoadAssetAtPath<Font>(sourcePath);
        if (font == null)
        {
            throw new System.IO.FileNotFoundException($"Font not found at {sourcePath}");
        }

        TMP_FontAsset fontAsset = TMP_FontAsset.CreateFontAsset(font, pointSize, padding, GlyphRenderMode.SDFAA,
            2048, 2048, AtlasPopulationMode.Dynamic, true);
        string name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
        fontAsset.name = name;

        AssetDatabase.CreateAsset(fontAsset, assetPath);
        fontAsset.material.name = name + " Material";
        AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
        AddAtlasTextures(fontAsset, name);

        if (!fontAsset.TryAddCharacters(Charset, out string missing) && !string.IsNullOrEmpty(missing))
        {
            Debug.Log($"{name}: characters not in the font (they will use the TMP fallback): {missing}");
        }
        // Adding characters can replace the atlas or create extra pages; TMP stores some of them itself
        AddAtlasTextures(fontAsset, name);
        fontAsset.atlasPopulationMode = AtlasPopulationMode.Static;

        EditorUtility.SetDirty(fontAsset);
        AssetDatabase.SaveAssets();
        Debug.Log($"Font asset created at {assetPath}");
        return fontAsset;
    }

    static void AddAtlasTextures(TMP_FontAsset fontAsset, string name)
    {
        for (int i = 0; i < fontAsset.atlasTextures.Length; i++)
        {
            Texture2D atlas = fontAsset.atlasTextures[i];
            if (atlas != null && !AssetDatabase.Contains(atlas))
            {
                atlas.name = i == 0 ? $"{name} Atlas" : $"{name} Atlas {i}";
                AssetDatabase.AddObjectToAsset(atlas, fontAsset);
            }
        }
    }

    static string BuildCharset()
    {
        var chars = new System.Text.StringBuilder();
        for (int c = 0x20; c <= 0x7E; c++) chars.Append((char)c);
        for (int c = 0xA0; c <= 0xFF; c++) chars.Append((char)c);
        chars.Append("–—‘’“”…");
        return chars.ToString();
    }

    // ---------------------------------------------------------------- main menu scene

    [MenuItem("Tools/Amidst Doubts/Menus/Build Main Menu Scene")]
    static void BuildMainMenuScene()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }
        BuildFonts();
        TMP_FontAsset titleFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TitleFontAssetPath);
        TMP_FontAsset menuFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(MenuFontAssetPath);
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        // Loaded only after NewScene: opening a scene unloads unused assets, which leaves earlier references without their action
        InputActionReference[] refs = LoadActionReferences();

        // Camera only clears to black, everything else is UI
        GameObject cameraGO = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        cameraGO.tag = "MainCamera";
        Camera camera = cameraGO.GetComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;

        GameObject canvasGO = CreateCanvas("MainMenuCanvas", 0);
        Transform root = canvasGO.transform;

        // Background layers: near black base, vignette, film grain
        Image background = CreateRect("Background", root).gameObject.AddComponent<Image>();
        Stretch(background.rectTransform);
        background.color = new Color(0.035f, 0.03f, 0.03f, 1f);
        background.raycastTarget = false;

        RawImage vignette = CreateRect("Vignette", root).gameObject.AddComponent<RawImage>();
        Stretch(vignette.rectTransform);
        RawImage grain = CreateRect("Grain", root).gameObject.AddComponent<RawImage>();
        Stretch(grain.rectTransform);

        // Title, left side
        TextMeshProUGUI title = CreateText("Title", root, "Amidst Doubts", titleFont, 150f, TextAlignmentOptions.BottomLeft);
        Place(title.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(140f, 170f), new Vector2(1400f, 220f));
        title.color = Bone;

        // Thin red line under the title
        Image rule = CreateRect("TitleRule", root).gameObject.AddComponent<Image>();
        Place(rule.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(146f, 150f), new Vector2(520f, 3f));
        rule.color = Blood;
        rule.raycastTarget = false;

        // Description of the selected option, bottom center
        TextMeshProUGUI description = CreateText("Description", root, "", menuFont, 34f, TextAlignmentOptions.Bottom);
        Place(description.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(1000f, 80f));
        description.color = new Color(Bone.r, Bone.g, Bone.b, 0.7f);

        // Control hints, bottom right
        TextMeshProUGUI hints = CreateText("ControlHints", root, "", menuFont, 28f, TextAlignmentOptions.BottomRight);
        Place(hints.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-60f, 60f), new Vector2(700f, 60f));
        hints.color = new Color(Bone.r, Bone.g, Bone.b, 0.85f);

        // Build tag, bottom left
        TextMeshProUGUI version = CreateText("Version", root, "prototype", menuFont, 24f, TextAlignmentOptions.BottomLeft);
        Place(version.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(60f, 60f), new Vector2(400f, 40f));
        version.color = new Color(Bone.r, Bone.g, Bone.b, 0.3f);

        // Main page
        RectTransform mainPage = CreateRect("MainPage", root);
        Stretch(mainPage);
        RectTransform mainOptions = CreateOptionsColumn(mainPage, new Vector2(150f, 110f), 260f);
        var mainLabels = new[]
        {
            (MainMenuController.NewGameId, "New Game", "Begin a new game."),
            (MainMenuController.SelectSceneId, "Select Scene", "Choose any scene in the build (testing)."),
            (MainMenuController.QuitId, "Quit", "Close the game."),
        };
        TextMenu mainMenu = CreateTextMenu(mainOptions.gameObject, refs, description, mainLabels.Select(o =>
            (o.Item1, CreateOptionLabel(o.Item2, mainOptions, o.Item2, menuFont, 60f), o.Item3)));

        // Scene selection page, filled at runtime from the build profile
        RectTransform scenesPage = CreateRect("ScenesPage", root);
        Stretch(scenesPage);
        TextMeshProUGUI scenesHeader = CreateText("Header", scenesPage, "Select Scene", menuFont, 44f, TextAlignmentOptions.BottomLeft);
        Place(scenesHeader.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(150f, 90f), new Vector2(800f, 60f));
        scenesHeader.color = Blood;
        RectTransform sceneOptions = CreateOptionsColumn(scenesPage, new Vector2(150f, 70f), 520f);
        TextMeshProUGUI template = CreateOptionLabel("SceneLabelTemplate", sceneOptions, "Scene", menuFont, 48f);
        template.gameObject.SetActive(false);
        TextMenu scenesMenu = CreateTextMenu(sceneOptions.gameObject, refs, description,
            Enumerable.Empty<(string, TextMeshProUGUI, string)>());
        scenesPage.gameObject.SetActive(false);

        // Fade on top of everything
        ScreenFader fader = CreateFader(root, fadeInOnStart: true);

        MenuAtmosphere atmosphere = canvasGO.AddComponent<MenuAtmosphere>();
        SetFields(atmosphere, ("grain", grain), ("vignette", vignette), ("title", title));

        MainMenuController controller = canvasGO.AddComponent<MainMenuController>();
        SerializedObject so = new SerializedObject(controller);
        so.FindProperty("mainPage").objectReferenceValue = mainPage.gameObject;
        so.FindProperty("mainMenu").objectReferenceValue = mainMenu;
        so.FindProperty("scenesPage").objectReferenceValue = scenesPage.gameObject;
        so.FindProperty("scenesMenu").objectReferenceValue = scenesMenu;
        so.FindProperty("sceneLabelTemplate").objectReferenceValue = template;
        so.FindProperty("fader").objectReferenceValue = fader;
        so.FindProperty("controlHintsText").objectReferenceValue = hints;
        so.FindProperty("hintKeyColor").colorValue = HintRed;
        AssignAction(so, refs, "cancelAction", "Inventory/Cancel");
        AssignAction(so, refs, "pauseAction", "Inventory/Pause");
        AssignAction(so, refs, "confirmAction", "Inventory/Confirm");
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, MainMenuScenePath);
        Debug.Log($"Main menu scene saved at {MainMenuScenePath}");
    }

    // ---------------------------------------------------------------- pause menu prefab

    // Edits the existing prefab in place (instead of recreating it) so the instance nested in UI.prefab keeps working
    [MenuItem("Tools/Amidst Doubts/Menus/Upgrade Pause Menu Prefab")]
    static void UpgradePauseMenuPrefab()
    {
        BuildFonts();
        TMP_FontAsset menuFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(MenuFontAssetPath);
        InputActionReference[] refs = LoadActionReferences();

        GameObject root = PrefabUtility.LoadPrefabContents(PausePrefabPath);
        try
        {
            PauseMenu pauseMenu = root.GetComponent<PauseMenu>();
            Transform panel = root.transform.Find("PausePanel");
            if (pauseMenu == null || panel == null)
            {
                throw new System.InvalidOperationException($"{PausePrefabPath} has no PauseMenu/PausePanel");
            }

            // Old pieces are replaced, so running this twice gives the same result
            foreach (string child in new[] { "Options", "Title", "TitleRule" })
            {
                Transform old = panel.Find(child);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }
            Transform oldFader = root.transform.Find("Fader");
            if (oldFader != null) Object.DestroyImmediate(oldFader.gameObject);

            panel.GetComponent<Image>().color = new Color(0.02f, 0.015f, 0.015f, 0.8f);

            TextMeshProUGUI title = CreateText("Title", panel, "Paused", menuFont, 84f, TextAlignmentOptions.BottomLeft);
            Place(title.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(140f, 150f), new Vector2(800f, 110f));
            title.color = Bone;
            Image rule = CreateRect("TitleRule", panel).gameObject.AddComponent<Image>();
            Place(rule.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(144f, 136f), new Vector2(360f, 3f));
            rule.color = Blood;
            rule.raycastTarget = false;

            TextMeshProUGUI description = panel.Find("Description").GetComponent<TextMeshProUGUI>();
            TextMeshProUGUI hints = panel.Find("ControlHints").GetComponent<TextMeshProUGUI>();
            Restyle(description, menuFont, 34f, new Color(Bone.r, Bone.g, Bone.b, 0.7f));
            Restyle(hints, menuFont, 28f, new Color(Bone.r, Bone.g, Bone.b, 0.85f));
            description.rectTransform.sizeDelta = new Vector2(1000f, 80f);

            RectTransform options = CreateOptionsColumn(panel, new Vector2(140f, 100f), 260f);
            var labels = new[]
            {
                (PauseMenu.ContinueId, "Continue", "Close this menu and return to the game."),
                (PauseMenu.MainMenuId, "Main Menu", "Leave the game and return to the main menu. Unsaved progress is lost."),
                (PauseMenu.QuitId, "Quit Game", "Close the game. Unsaved progress is lost."),
            };
            TextMenu menu = CreateTextMenu(options.gameObject, refs, description, labels.Select(o =>
                (o.Item1, CreateOptionLabel(o.Item2.Replace(" ", ""), options, o.Item2, menuFont, 60f), o.Item3)));

            // On the canvas root (not the panel) so it keeps running after the panel is hidden
            ScreenFader fader = CreateFader(root.transform, fadeInOnStart: false);

            SerializedObject so = new SerializedObject(pauseMenu);
            so.FindProperty("menu").objectReferenceValue = menu;
            so.FindProperty("fader").objectReferenceValue = fader;
            so.FindProperty("controlHintsText").objectReferenceValue = hints;
            so.FindProperty("hintKeyColor").colorValue = HintRed;
            so.FindProperty("mainMenuSceneName").stringValue = System.IO.Path.GetFileNameWithoutExtension(MainMenuScenePath);
            AssignAction(so, refs, "pauseAction", "Inventory/Pause");
            AssignAction(so, refs, "navigateAction", "Inventory/Navigate");
            AssignAction(so, refs, "confirmAction", "Inventory/Confirm");
            AssignAction(so, refs, "cancelAction", "Inventory/Cancel");
            so.ApplyModifiedPropertiesWithoutUndo();

            panel.gameObject.SetActive(false);
            PrefabUtility.SaveAsPrefabAsset(root, PausePrefabPath);
            Debug.Log($"Pause menu prefab updated at {PausePrefabPath}");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // ---------------------------------------------------------------- build profile

    [MenuItem("Tools/Amidst Doubts/Menus/Put Main Menu First In Build")]
    static void PutMainMenuFirstInBuild()
    {
        List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.Where(s => s.path != MainMenuScenePath).ToList();
        scenes.Insert(0, new EditorBuildSettingsScene(MainMenuScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
        Debug.Log("Build scene list: " + string.Join(", ", scenes.Select(s => s.path)));
    }

    // ---------------------------------------------------------------- helpers

    static GameObject CreateCanvas(string name, int sortingOrder)
    {
        GameObject canvasGO = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGO.layer = LayerMask.NameToLayer("UI");
        Canvas canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        CanvasScaler scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        return canvasGO;
    }

    // Column anchored to the left middle of the screen; topLeft is where its first option starts
    static RectTransform CreateOptionsColumn(Transform parent, Vector2 topLeft, float height)
    {
        RectTransform column = CreateRect("Options", parent);
        Place(column, new Vector2(0f, 0.5f), new Vector2(0f, 1f), topLeft, new Vector2(700f, height));
        VerticalLayoutGroup layout = column.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 10f;
        layout.childAlignment = TextAnchor.UpperLeft;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        return column;
    }

    static TextMeshProUGUI CreateOptionLabel(string name, Transform parent, string text, TMP_FontAsset font, float size)
    {
        TextMeshProUGUI label = CreateText(name, parent, text, font, size, TextAlignmentOptions.Left);
        label.color = Dim;
        // Sized by the column layout to the text's preferred size, so the mouse hit area matches the visible word
        return label;
    }

    static TextMenu CreateTextMenu(GameObject host, InputActionReference[] refs, TextMeshProUGUI description,
        IEnumerable<(string id, TextMeshProUGUI label, string description)> options)
    {
        TextMenu menu = host.AddComponent<TextMenu>();
        SerializedObject so = new SerializedObject(menu);
        AssignAction(so, refs, "navigateAction", "Inventory/Navigate");
        AssignAction(so, refs, "confirmAction", "Inventory/Confirm");
        so.FindProperty("descriptionText").objectReferenceValue = description;
        so.FindProperty("normalColor").colorValue = Dim;
        so.FindProperty("selectedColor").colorValue = Bone;
        SerializedProperty list = so.FindProperty("options");
        list.ClearArray();
        foreach (var option in options)
        {
            int i = list.arraySize;
            list.InsertArrayElementAtIndex(i);
            SerializedProperty element = list.GetArrayElementAtIndex(i);
            element.FindPropertyRelative("id").stringValue = option.id;
            element.FindPropertyRelative("label").objectReferenceValue = option.label;
            element.FindPropertyRelative("description").stringValue = option.description;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        return menu;
    }

    static ScreenFader CreateFader(Transform parent, bool fadeInOnStart)
    {
        RectTransform rect = CreateRect("Fader", parent);
        Stretch(rect);
        rect.SetAsLastSibling();
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = new Color(0f, 0f, 0f, fadeInOnStart ? 1f : 0f);
        image.raycastTarget = false;
        ScreenFader fader = rect.gameObject.AddComponent<ScreenFader>();
        SetFields(fader, ("fadeInOnStart", fadeInOnStart));
        return fader;
    }

    static void Restyle(TextMeshProUGUI text, TMP_FontAsset font, float size, Color color)
    {
        text.font = font;
        text.fontSize = size;
        text.color = color;
    }

    static InputActionReference[] LoadActionReferences()
    {
        return AssetDatabase.LoadAllAssetsAtPath(InputAssetPath).OfType<InputActionReference>().ToArray();
    }

    static void AssignAction(SerializedObject so, InputActionReference[] refs, string property, string actionPath)
    {
        InputActionReference match = refs.FirstOrDefault(r => r.action != null
            && $"{r.action.actionMap.name}/{r.action.name}" == actionPath);
        if (match == null)
        {
            Debug.LogWarning($"Input action '{actionPath}' not found in {InputAssetPath}.");
        }
        so.FindProperty(property).objectReferenceValue = match;
        if (match == null)
        {
            throw new System.InvalidOperationException($"Input action '{actionPath}' could not be assigned to {so.targetObject.name}.{property}.");
        }
    }

    static void SetFields(Object target, params (string name, object value)[] fields)
    {
        SerializedObject so = new SerializedObject(target);
        foreach (var (name, value) in fields)
        {
            SerializedProperty property = so.FindProperty(name);
            switch (value)
            {
                case Object o: property.objectReferenceValue = o; break;
                case bool b: property.boolValue = b; break;
            }
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
    {
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    static TextMeshProUGUI CreateText(string name, Transform parent, string text, TMP_FontAsset font, float size, TextAlignmentOptions alignment)
    {
        TextMeshProUGUI tmp = CreateRect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        if (font != null) tmp.font = font;
        tmp.fontSize = size;
        tmp.alignment = alignment;
        tmp.raycastTarget = false;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        return tmp;
    }
}
