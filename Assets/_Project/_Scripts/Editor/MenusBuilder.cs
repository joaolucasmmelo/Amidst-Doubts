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
    const string GameOverPrefabPath = "Assets/_Project/Prefabs/UI/GameOverCanvas.prefab";
    // Holds the in-game UI of every gameplay scene, so the game over screen is added there
    const string GameplayUIPrefabPath = "Assets/_Project/Prefabs/UI/UI.prefab";
    const string InventoryPrefabPath = "Assets/_Project/Prefabs/UI/InventoryCanvas.prefab";
    const string CellPrefabPath = "Assets/_Project/Prefabs/UI/Cell.prefab";
    const string ItemUIPrefabPath = "Assets/_Project/Prefabs/UI/ItemUI.prefab";
    const string UISpritesFolder = "Assets/_Project/Textures/UI";
    const string PlayerPrefabPath = "Assets/_Project/Prefabs/Units/Player.prefab";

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
        BuildGameOverPrefab();
        AddHealthMonitorToInventory();
        StyleInventory();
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
        Place(description.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 136f), new Vector2(1000f, 80f));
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

    // ---------------------------------------------------------------- game over prefab

    // Creates (or rebuilds in place, keeping the root so existing instances stay connected) the game over
    // canvas, then makes sure UI.prefab has an instance of it
    [MenuItem("Tools/Amidst Doubts/Menus/Build Game Over Prefab")]
    static void BuildGameOverPrefab()
    {
        BuildFonts();
        TMP_FontAsset titleFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TitleFontAssetPath);
        TMP_FontAsset menuFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(MenuFontAssetPath);
        InputActionReference[] refs = LoadActionReferences();

        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(GameOverPrefabPath) != null;
        GameObject root = exists ? PrefabUtility.LoadPrefabContents(GameOverPrefabPath) : CreateCanvas("GameOverCanvas", 110);
        try
        {
            // Rebuilt from scratch on every run
            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
            }
            foreach (MonoBehaviour old in root.GetComponents<MonoBehaviour>())
            {
                if (old is GameOverScreen || old is MenuAtmosphere)
                {
                    Object.DestroyImmediate(old);
                }
            }
            root.GetComponent<Canvas>().sortingOrder = 110;

            // Always active: the red flash when a life is lost
            RawImage flash = CreateRect("DamageFlash", root.transform).gameObject.AddComponent<RawImage>();
            Stretch(flash.rectTransform);
            flash.gameObject.AddComponent<DamageFlash>();

            RectTransform panel = CreateRect("GameOverPanel", root.transform);
            Stretch(panel);

            // Dark blood background with vignette and grain
            RectTransform backgroundRoot = CreateRect("Background", panel);
            Stretch(backgroundRoot);
            CanvasGroup background = backgroundRoot.gameObject.AddComponent<CanvasGroup>();
            Image tint = CreateRect("Tint", backgroundRoot).gameObject.AddComponent<Image>();
            Stretch(tint.rectTransform);
            tint.color = new Color(0.07f, 0.005f, 0.005f, 0.93f);
            tint.raycastTarget = false;
            RawImage vignette = CreateRect("Vignette", backgroundRoot).gameObject.AddComponent<RawImage>();
            Stretch(vignette.rectTransform);
            RawImage grain = CreateRect("Grain", backgroundRoot).gameObject.AddComponent<RawImage>();
            Stretch(grain.rectTransform);

            // Title block, left side like the main menu
            RectTransform titleRoot = CreateRect("TitleGroup", panel);
            Stretch(titleRoot);
            CanvasGroup titleGroup = titleRoot.gameObject.AddComponent<CanvasGroup>();
            TextMeshProUGUI title = CreateText("Title", titleRoot, "You Died", titleFont, 170f, TextAlignmentOptions.BottomLeft);
            Place(title.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(140f, 215f), new Vector2(1400f, 240f));
            title.color = Blood;
            TextMeshProUGUI subtitle = CreateText("Subtitle", titleRoot, "The doubts swallowed you whole.", menuFont, 40f, TextAlignmentOptions.BottomLeft);
            Place(subtitle.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(148f, 152f), new Vector2(1200f, 60f));
            subtitle.color = new Color(Bone.r, Bone.g, Bone.b, 0.75f);
            Image rule = CreateRect("TitleRule", titleRoot).gameObject.AddComponent<Image>();
            Place(rule.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(146f, 138f), new Vector2(520f, 3f));
            rule.color = Blood;
            rule.raycastTarget = false;

            // Options, description and hints appear last
            RectTransform optionsRoot = CreateRect("OptionsGroup", panel);
            Stretch(optionsRoot);
            CanvasGroup optionsGroup = optionsRoot.gameObject.AddComponent<CanvasGroup>();
            TextMeshProUGUI description = CreateText("Description", optionsRoot, "", menuFont, 34f, TextAlignmentOptions.Bottom);
            Place(description.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 136f), new Vector2(1000f, 80f));
            description.color = new Color(Bone.r, Bone.g, Bone.b, 0.7f);
            TextMeshProUGUI hints = CreateText("ControlHints", optionsRoot, "", menuFont, 28f, TextAlignmentOptions.BottomRight);
            Place(hints.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-60f, 60f), new Vector2(700f, 60f));
            hints.color = new Color(Bone.r, Bone.g, Bone.b, 0.85f);

            RectTransform options = CreateOptionsColumn(optionsRoot, new Vector2(150f, 100f), 260f);
            var labels = new[]
            {
                (GameOverScreen.RetryId, "Try Again", "Restart this area from the beginning."),
                (GameOverScreen.MainMenuId, "Main Menu", "Return to the main menu."),
                (GameOverScreen.QuitId, "Quit Game", "Close the game."),
            };
            TextMenu menu = CreateTextMenu(options.gameObject, refs, description, labels.Select(o =>
                (o.Item1, CreateOptionLabel(o.Item2.Replace(" ", ""), options, o.Item2, menuFont, 60f), o.Item3)));

            ScreenFader fader = CreateFader(root.transform, fadeInOnStart: false);

            // Mood effects start when the panel is shown (Awake runs on first activation)
            MenuAtmosphere atmosphere = panel.gameObject.AddComponent<MenuAtmosphere>();
            SetFields(atmosphere, ("grain", grain), ("vignette", vignette), ("title", title));

            GameOverScreen screen = root.AddComponent<GameOverScreen>();
            SerializedObject so = new SerializedObject(screen);
            so.FindProperty("panel").objectReferenceValue = panel.gameObject;
            so.FindProperty("background").objectReferenceValue = background;
            so.FindProperty("titleGroup").objectReferenceValue = titleGroup;
            so.FindProperty("optionsGroup").objectReferenceValue = optionsGroup;
            so.FindProperty("menu").objectReferenceValue = menu;
            so.FindProperty("controlHintsText").objectReferenceValue = hints;
            so.FindProperty("fader").objectReferenceValue = fader;
            so.FindProperty("hintKeyColor").colorValue = HintRed;
            so.FindProperty("mainMenuSceneName").stringValue = System.IO.Path.GetFileNameWithoutExtension(MainMenuScenePath);
            AssignAction(so, refs, "confirmAction", "Inventory/Confirm");
            so.ApplyModifiedPropertiesWithoutUndo();

            panel.gameObject.SetActive(false);
            PrefabUtility.SaveAsPrefabAsset(root, GameOverPrefabPath);
            Debug.Log($"Game over prefab saved at {GameOverPrefabPath}");
        }
        finally
        {
            if (exists) PrefabUtility.UnloadPrefabContents(root);
            else Object.DestroyImmediate(root);
        }

        AddGameOverToGameplayUI();
    }

    static void AddGameOverToGameplayUI()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GameOverPrefabPath);
        GameObject ui = PrefabUtility.LoadPrefabContents(GameplayUIPrefabPath);
        try
        {
            foreach (Transform child in ui.transform)
            {
                if (PrefabUtility.GetCorrespondingObjectFromSource(child.gameObject) == prefab)
                {
                    Debug.Log($"{GameplayUIPrefabPath} already has the game over screen.");
                    return;
                }
            }
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, ui.transform);
            instance.name = prefab.name;
            PrefabUtility.SaveAsPrefabAsset(ui, GameplayUIPrefabPath);
            Debug.Log($"Game over screen added to {GameplayUIPrefabPath}");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(ui);
        }
    }

    // ---------------------------------------------------------------- inventory health monitor

    // Adds the heart monitor at the top of the inventory's right column and moves the item info panel below it
    [MenuItem("Tools/Amidst Doubts/Menus/Add Health Monitor To Inventory")]
    static void AddHealthMonitorToInventory()
    {
        BuildFonts();
        TMP_FontAsset menuFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(MenuFontAssetPath);

        GameObject root = PrefabUtility.LoadPrefabContents(InventoryPrefabPath);
        try
        {
            Transform panel = FindDeep(root.transform, "InventoryPanel");
            RectTransform info = FindDeep(root.transform, "ItemInfoPanel") as RectTransform;
            if (panel == null || info == null)
            {
                throw new System.InvalidOperationException($"{InventoryPrefabPath} has no InventoryPanel/ItemInfoPanel");
            }
            Transform old = panel.Find("HealthMonitor");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            // Same column as the info panel (x 0.65-0.97); the info panel now starts below the monitor
            const float monitorBottom = 0.74f;
            info.anchorMax = new Vector2(info.anchorMax.x, 0.72f);

            RectTransform monitor = CreateRect("HealthMonitor", panel);
            monitor.anchorMin = new Vector2(info.anchorMin.x, monitorBottom);
            monitor.anchorMax = new Vector2(info.anchorMax.x, 0.95f);
            monitor.offsetMin = Vector2.zero;
            monitor.offsetMax = Vector2.zero;
            CanvasGroup group = monitor.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            // Bezel
            Image frame = monitor.gameObject.AddComponent<Image>();
            frame.color = new Color(0.06f, 0.06f, 0.055f, 0.97f);
            frame.raycastTarget = false;
            Outline bevel = monitor.gameObject.AddComponent<Outline>();
            bevel.effectColor = new Color(0f, 0f, 0f, 0.8f);
            bevel.effectDistance = new Vector2(3f, -3f);

            // Screen inset in the bezel
            RectTransform screen = CreateRect("Screen", monitor);
            Stretch(screen);
            screen.offsetMin = new Vector2(14f, 14f);
            screen.offsetMax = new Vector2(-14f, -14f);
            Image glass = screen.gameObject.AddComponent<Image>();
            glass.color = new Color(0.01f, 0.03f, 0.02f, 1f);
            glass.raycastTarget = false;
            screen.gameObject.AddComponent<RectMask2D>();

            RawImage grid = CreateRect("Grid", screen).gameObject.AddComponent<RawImage>();
            Stretch(grid.rectTransform);

            TextMeshProUGUI label = CreateText("Label", screen, "Condition", menuFont, 26f, TextAlignmentOptions.TopLeft);
            label.rectTransform.anchorMin = new Vector2(0f, 1f);
            label.rectTransform.anchorMax = new Vector2(1f, 1f);
            label.rectTransform.pivot = new Vector2(0.5f, 1f);
            label.rectTransform.anchoredPosition = new Vector2(0f, -8f);
            label.rectTransform.sizeDelta = new Vector2(-28f, 34f);

            TextMeshProUGUI status = CreateText("Status", screen, "Fine", menuFont, 44f, TextAlignmentOptions.TopRight);
            status.rectTransform.anchorMin = new Vector2(0f, 1f);
            status.rectTransform.anchorMax = new Vector2(1f, 1f);
            status.rectTransform.pivot = new Vector2(0.5f, 1f);
            status.rectTransform.anchoredPosition = new Vector2(0f, -4f);
            status.rectTransform.sizeDelta = new Vector2(-28f, 52f);

            // The trace fills the screen below the labels
            RectTransform traceRect = CreateRect("Trace", screen);
            Stretch(traceRect);
            traceRect.offsetMin = new Vector2(10f, 10f);
            traceRect.offsetMax = new Vector2(-10f, -56f);
            ECGTrace trace = traceRect.gameObject.AddComponent<ECGTrace>();
            trace.raycastTarget = false;

            RawImage scan = CreateRect("Scanlines", screen).gameObject.AddComponent<RawImage>();
            Stretch(scan.rectTransform);

            HealthMonitor healthMonitor = monitor.gameObject.AddComponent<HealthMonitor>();
            SetFields(healthMonitor, ("trace", trace), ("statusText", status), ("labelText", label),
                ("grid", grid), ("scanlines", scan), ("group", group));

            // Drawn under the inspect screen and hidden while it is open
            Transform inspect = FindDeep(root.transform, "InspectPanel");
            if (inspect != null)
            {
                if (inspect.parent == monitor.parent)
                {
                    monitor.SetSiblingIndex(inspect.GetSiblingIndex());
                }
                SerializedObject monitorSo = new SerializedObject(healthMonitor);
                SerializedProperty hide = monitorSo.FindProperty("hideWhileActive");
                hide.arraySize = 1;
                hide.GetArrayElementAtIndex(0).objectReferenceValue = inspect.gameObject;
                monitorSo.ApplyModifiedPropertiesWithoutUndo();
            }

            PrefabUtility.SaveAsPrefabAsset(root, InventoryPrefabPath);
            Debug.Log($"Health monitor added to {InventoryPrefabPath}");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // ---------------------------------------------------------------- inventory style

    // Visual pass only (sprites, colors, fonts): the same look as the menus. Logic and layout stay untouched
    [MenuItem("Tools/Amidst Doubts/Menus/Style Inventory")]
    static void StyleInventory()
    {
        BuildFonts();
        TMP_FontAsset menuFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(MenuFontAssetPath);
        // Long texts stay in a plain, readable font
        TMP_FontAsset bodyFont = TMP_Settings.defaultFontAsset;
        Sprite slot = CreateUISprite("Slot", DrawSlot);
        Sprite frame = CreateUISprite("Frame", DrawFrame);
        Sprite panelSprite = CreateUISprite("Panel", DrawPanel);

        // Grid cells
        GameObject cell = PrefabUtility.LoadPrefabContents(CellPrefabPath);
        try
        {
            SetSprite(cell.GetComponent<Image>(), slot, Color.white);
            PrefabUtility.SaveAsPrefabAsset(cell, CellPrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(cell); }

        // Item icons: keep their proportions and lift them off the slot with a shadow
        GameObject itemUI = PrefabUtility.LoadPrefabContents(ItemUIPrefabPath);
        try
        {
            Image icon = itemUI.GetComponent<Image>();
            icon.preserveAspect = true;
            Shadow shadow = itemUI.GetComponent<Shadow>();
            if (shadow == null) shadow = itemUI.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.7f);
            shadow.effectDistance = new Vector2(3f, -3f);
            // Earlier versions of this step made outline materials; an outline is too thick for the
            // decorative font, so the numbers get a soft drop shadow (underlay) instead
            AssetDatabase.DeleteAsset($"{FontsFolder}/{menuFont.name} Outline.mat");
            AssetDatabase.DeleteAsset($"{FontsFolder}/{bodyFont.name} Outline.mat");
            Material shadowed = CreateShadowMaterial(menuFont);
            foreach (TextMeshProUGUI text in itemUI.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (text.name == "QuantityText")
                {
                    // Menu font numbers with a dark shadow, tucked in the bottom-right corner of the item
                    text.font = menuFont;
                    text.fontSharedMaterial = shadowed;
                    text.fontStyle = FontStyles.Normal;
                    text.fontSize = 30f;
                    text.color = Bone;
                    text.alignment = TextAlignmentOptions.BottomRight;
                    text.textWrappingMode = TextWrappingModes.NoWrap;
                    text.rectTransform.anchorMin = new Vector2(1f, 0f);
                    text.rectTransform.anchorMax = new Vector2(1f, 0f);
                    text.rectTransform.pivot = new Vector2(1f, 0f);
                    text.rectTransform.anchoredPosition = new Vector2(-8f, 4f);
                    text.rectTransform.sizeDelta = new Vector2(120f, 32f);
                }
                else
                {
                    text.font = menuFont;
                    text.fontSharedMaterial = menuFont.material;
                    text.fontStyle = FontStyles.Normal;
                    text.fontSize = 22f;
                    text.color = Bone;
                }
            }
            PrefabUtility.SaveAsPrefabAsset(itemUI, ItemUIPrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(itemUI); }

        GameObject root = PrefabUtility.LoadPrefabContents(InventoryPrefabPath);
        try
        {
            Transform panel = FindDeep(root.transform, "InventoryPanel");
            if (panel == null)
            {
                throw new System.InvalidOperationException($"{InventoryPrefabPath} has no InventoryPanel");
            }
            panel.GetComponent<Image>().color = new Color(0.02f, 0.015f, 0.015f, 0.88f);

            // Grain + vignette behind everything (hidden in puzzle mode so the puzzle object stays clear)
            Transform oldMood = panel.Find("Atmosphere");
            if (oldMood != null) Object.DestroyImmediate(oldMood.gameObject);
            RectTransform mood = CreateRect("Atmosphere", panel);
            Stretch(mood);
            mood.SetAsFirstSibling();
            mood.gameObject.AddComponent<CanvasGroup>();
            mood.gameObject.AddComponent<HideInPuzzleMode>();
            RawImage vignette = CreateRect("Vignette", mood).gameObject.AddComponent<RawImage>();
            Stretch(vignette.rectTransform);
            RawImage grain = CreateRect("Grain", mood).gameObject.AddComponent<RawImage>();
            Stretch(grain.rectTransform);
            MenuAtmosphere atmosphere = mood.gameObject.AddComponent<MenuAtmosphere>();
            SetFields(atmosphere, ("grain", grain), ("vignette", vignette));
            // The game is visible behind the inventory, so the grain stays subtle
            SerializedObject moodSo = new SerializedObject(atmosphere);
            moodSo.FindProperty("grainOpacity").floatValue = 0.035f;
            moodSo.ApplyModifiedPropertiesWithoutUndo();

            // Selection cursor: blood red frame that breathes
            Transform cursor = FindDeep(root.transform, "CursorFrame");
            if (cursor != null)
            {
                SetSprite(cursor.GetComponent<Image>(), frame, new Color(0.85f, 0.1f, 0.08f, 1f));
                if (cursor.GetComponent<PulseGraphic>() == null) cursor.gameObject.AddComponent<PulseGraphic>();
            }

            // Side panels
            foreach (string name in new[] { "ItemInfoPanel", "ItemActionMenu" })
            {
                Transform side = FindDeep(root.transform, name);
                if (side != null) SetSprite(side.GetComponent<Image>(), panelSprite, Color.white);
            }

            StyleText(root.transform, "NameText", menuFont, Bone, 54f);
            StyleText(root.transform, "DescriptionText", menuFont, new Color(Bone.r, Bone.g, Bone.b, 0.85f), 34f);
            StyleText(root.transform, "ItemName", menuFont, Bone, 60f);
            StyleText(root.transform, "ItemDescription", menuFont, new Color(Bone.r, Bone.g, Bone.b, 0.85f), 36f);
            StyleText(root.transform, "ControlHints", menuFont, new Color(Bone.r, Bone.g, Bone.b, 0.85f), 30f);

            // Action menu rows use the menu font; colors go through the component (it recolors on selection)
            ItemActionMenu actionMenu = root.GetComponentInChildren<ItemActionMenu>(true);
            if (actionMenu != null)
            {
                foreach (TextMeshProUGUI row in actionMenu.GetComponentsInChildren<TextMeshProUGUI>(true))
                {
                    row.font = menuFont;
                    row.fontSize = 40f;
                }
                SerializedObject menuSo = new SerializedObject(actionMenu);
                menuSo.FindProperty("normalColor").colorValue = Dim;
                menuSo.FindProperty("selectedColor").colorValue = Bone;
                menuSo.ApplyModifiedPropertiesWithoutUndo();
            }

            // Inspect screen background matches the menus
            Transform inspect = FindDeep(root.transform, "InspectPanel");
            // Examine screen: blurred still of the game + dark veil covering the whole inventory,
            // so only the item, its name and description remain
            if (inspect != null)
            {
                inspect.GetComponent<Image>().color = Color.clear;
                foreach (string child in new[] { "Backdrop", "Veil", "TextFrame", "NameRule" })
                {
                    Transform old = inspect.Find(child);
                    if (old != null) Object.DestroyImmediate(old.gameObject);
                }
                InspectBackdrop oldBackdrop = inspect.GetComponent<InspectBackdrop>();
                if (oldBackdrop != null) Object.DestroyImmediate(oldBackdrop);

                RawImage still = CreateRect("Backdrop", inspect).gameObject.AddComponent<RawImage>();
                Stretch(still.rectTransform);
                still.raycastTarget = false;
                still.rectTransform.SetSiblingIndex(0);
                Image veil = CreateRect("Veil", inspect).gameObject.AddComponent<Image>();
                Stretch(veil.rectTransform);
                veil.color = new Color(0.03f, 0.02f, 0.02f, 0.6f);
                veil.raycastTarget = false;
                veil.rectTransform.SetSiblingIndex(1);

                // Framed card behind the name and description, right side
                Image card = CreateRect("TextFrame", inspect).gameObject.AddComponent<Image>();
                SetSprite(card, panelSprite, Color.white);
                card.raycastTarget = false;
                SetAnchors(card.rectTransform, new Vector2(0.6f, 0.5f), new Vector2(0.97f, 0.94f));
                card.rectTransform.SetSiblingIndex(2);

                Transform name = inspect.Find("ItemName");
                Transform description = inspect.Find("ItemDescription");
                if (name != null)
                {
                    SetAnchors((RectTransform)name, new Vector2(0.625f, 0.8f), new Vector2(0.955f, 0.92f));
                }
                Image nameRule = CreateRect("NameRule", inspect).gameObject.AddComponent<Image>();
                nameRule.color = Blood;
                nameRule.raycastTarget = false;
                nameRule.rectTransform.anchorMin = new Vector2(0.625f, 0.79f);
                nameRule.rectTransform.anchorMax = new Vector2(0.8f, 0.79f);
                nameRule.rectTransform.sizeDelta = new Vector2(0f, 3f);
                nameRule.rectTransform.anchoredPosition = Vector2.zero;
                if (description != null)
                {
                    SetAnchors((RectTransform)description, new Vector2(0.625f, 0.53f), new Vector2(0.955f, 0.77f));
                    TextMeshProUGUI descriptionText = description.GetComponent<TextMeshProUGUI>();
                    if (descriptionText != null)
                    {
                        // Long descriptions shrink a little, then get cut with "..." so they never leave the frame
                        descriptionText.textWrappingMode = TextWrappingModes.Normal;
                        descriptionText.enableAutoSizing = true;
                        descriptionText.fontSizeMin = 26f;
                        descriptionText.fontSizeMax = 36f;
                        descriptionText.overflowMode = TextOverflowModes.Ellipsis;
                        descriptionText.alignment = TextAlignmentOptions.TopLeft;
                    }
                }

                InspectBackdrop backdrop = inspect.gameObject.AddComponent<InspectBackdrop>();
                SetFields(backdrop, ("backdrop", still));
            }

            InventoryUI inventoryUI = root.GetComponent<InventoryUI>();
            if (inventoryUI != null)
            {
                SerializedObject so = new SerializedObject(inventoryUI);
                // A brighter red than the menus: the thin font sits on top of the game here
                so.FindProperty("hintKeyColor").colorValue = new Color(0.95f, 0.25f, 0.2f, 1f);
                // Held item feedback in the same muted palette
                so.FindProperty("validColor").colorValue = new Color(0.75f, 1f, 0.75f, 1f);
                so.FindProperty("invalidColor").colorValue = new Color(1f, 0.4f, 0.35f, 1f);
                so.FindProperty("combineSourceColor").colorValue = new Color(1f, 0.75f, 0.55f, 1f);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            StyleRuntimePieces(root, panel, menuFont, CreateShadowMaterial(menuFont), panelSprite, slot, frame);

            PrefabUtility.SaveAsPrefabAsset(root, InventoryPrefabPath);
            HideCrosshairDuringMenus();
            Debug.Log($"Inventory styled ({InventoryPrefabPath}, {CellPrefabPath}, {ItemUIPrefabPath})");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    // The item box list is built at runtime, so it reads its look from an InventoryStyle on the canvas.
    // Messages ("Select an item to combine with...") get a framed plate at the top center of the screen
    static void StyleRuntimePieces(GameObject root, Transform panel, TMP_FontAsset font, Material shadowed,
        Sprite panelSprite, Sprite slot, Sprite frame)
    {
        InventoryStyle style = root.GetComponent<InventoryStyle>();
        if (style == null) style = root.AddComponent<InventoryStyle>();
        style.font = font;
        style.shadowedFontMaterial = shadowed;
        style.panelSprite = panelSprite;
        style.slotSprite = slot;
        style.frameSprite = frame;
        style.textColor = Bone;
        style.dimTextColor = Dim;
        style.accentColor = Blood;
        style.selectionColor = new Color(0.85f, 0.1f, 0.08f, 1f);
        EditorUtility.SetDirty(style);

        Transform old = panel.Find("Message");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        RectTransform message = CreateRect("Message", panel);
        message.anchorMin = new Vector2(0.5f, 1f);
        message.anchorMax = new Vector2(0.5f, 1f);
        message.pivot = new Vector2(0.5f, 1f);
        message.anchoredPosition = new Vector2(0f, -4f);
        message.sizeDelta = new Vector2(1500f, 46f);

        Image plate = CreateRect("Plate", message).gameObject.AddComponent<Image>();
        SetSprite(plate, panelSprite, new Color(1f, 1f, 1f, 0.95f));
        plate.raycastTarget = false;
        plate.rectTransform.anchorMin = new Vector2(0.5f, 0f);
        plate.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        plate.rectTransform.sizeDelta = new Vector2(600f, 0f);
        plate.rectTransform.anchoredPosition = Vector2.zero;

        TextMeshProUGUI text = CreateRect("Text", message).gameObject.AddComponent<TextMeshProUGUI>();
        Stretch(text.rectTransform);
        text.font = font;
        text.fontSharedMaterial = shadowed;
        text.fontSize = 34f;
        text.color = Bone;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;
        text.text = string.Empty;
        text.gameObject.SetActive(false);

        MessagePlaque plaque = plate.gameObject.AddComponent<MessagePlaque>();
        SetFields(plaque, ("text", text));
        message.SetAsLastSibling();

        InventoryUI inventoryUI = root.GetComponent<InventoryUI>();
        if (inventoryUI != null)
        {
            SetFields(inventoryUI, ("messageText", text));
        }
    }

    // Copy of the font material with a soft black drop shadow, saved next to the font
    static Material CreateShadowMaterial(TMP_FontAsset font)
    {
        string path = $"{FontsFolder}/{font.name} Shadow.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(font.material) { name = font.name + " Shadow" };
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = font.material.shader;
        material.SetTexture(ShaderUtilities.ID_MainTex, font.atlasTexture);
        material.EnableKeyword(ShaderUtilities.Keyword_Underlay);
        material.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.95f));
        material.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.5f);
        material.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.5f);
        material.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.15f);
        material.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.35f);
        EditorUtility.SetDirty(material);
        return material;
    }

    // The crosshair lives in the player prefab; it is hidden while a menu covers the screen
    static void HideCrosshairDuringMenus()
    {
        GameObject player = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try
        {
            Transform crosshair = FindDeep(player.transform, "Crosshair");
            if (crosshair == null)
            {
                Debug.LogWarning($"No Crosshair found in {PlayerPrefabPath}, skipped.");
                return;
            }
            if (crosshair.GetComponent<HideDuringMenus>() == null)
            {
                crosshair.gameObject.AddComponent<HideDuringMenus>();
                PrefabUtility.SaveAsPrefabAsset(player, PlayerPrefabPath);
            }
        }
        finally { PrefabUtility.UnloadPrefabContents(player); }
    }

    static void StyleText(Transform root, string name, TMP_FontAsset font, Color color, float size)
    {
        Transform t = FindDeep(root, name);
        TextMeshProUGUI text = t != null ? t.GetComponent<TextMeshProUGUI>() : null;
        if (text == null)
        {
            Debug.LogWarning($"Inventory text '{name}' not found, skipped.");
            return;
        }
        text.font = font;
        text.color = color;
        text.fontSize = size;
    }

    // Stretches a rect between two anchors with no offsets
    static void SetAnchors(RectTransform rect, Vector2 min, Vector2 max)
    {
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    static void SetSprite(Image image, Sprite sprite, Color color)
    {
        if (image == null) return;
        image.sprite = sprite;
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = 1f;
        image.color = color;
    }

    // ---- generated UI sprites (64x64, 9-sliced with a 12px border)

    const int SpriteSize = 64;
    const int SpriteBorder = 12;

    static Sprite CreateUISprite(string name, System.Func<int, int, Color32> draw)
    {
        string path = $"{UISpritesFolder}/UI_{name}.png";
        System.IO.Directory.CreateDirectory(UISpritesFolder);
        Texture2D tex = new Texture2D(SpriteSize, SpriteSize, TextureFormat.RGBA32, false);
        Color32[] pixels = new Color32[SpriteSize * SpriteSize];
        for (int y = 0; y < SpriteSize; y++)
            for (int x = 0; x < SpriteSize; x++)
                pixels[y * SpriteSize + x] = draw(x, y);
        tex.SetPixels32(pixels);
        tex.Apply();
        System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spriteBorder = new Vector4(SpriteBorder, SpriteBorder, SpriteBorder, SpriteBorder);
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    // Distance in pixels to the nearest edge of the sprite
    static int Edge(int x, int y) => Mathf.Min(Mathf.Min(x, y), Mathf.Min(SpriteSize - 1 - x, SpriteSize - 1 - y));

    // Dark recessed slot: thin pale rim, inner shadow, slightly lighter towards the top
    static Color32 DrawSlot(int x, int y)
    {
        int e = Edge(x, y);
        if (e == 0) return new Color32(0, 0, 0, 0);
        if (e == 1) return new Color32(200, 190, 175, 70);
        float shadow = Mathf.Clamp01((e - 2) / 8f);
        float light = y / (float)SpriteSize;
        byte v = (byte)Mathf.Lerp(8f, 26f + 8f * light, shadow);
        return new Color32(v, (byte)(v * 0.92f), (byte)(v * 0.9f), 215);
    }

    // Frame only (transparent center) with a soft outer glow; tinted by the Image color
    static Color32 DrawFrame(int x, int y)
    {
        int e = Edge(x, y);
        if (e >= 2 && e <= 4) return new Color32(255, 255, 255, 255);
        if (e < 2) return new Color32(255, 255, 255, (byte)(60 + e * 50));
        float glow = Mathf.Clamp01(1f - (e - 5) / 6f);
        return new Color32(255, 255, 255, (byte)(glow * 70f));
    }

    // Side panels: near black with a faint bone border and a dark inner line
    static Color32 DrawPanel(int x, int y)
    {
        int e = Edge(x, y);
        if (e <= 1) return new Color32(190, 180, 165, 90);
        if (e == 2) return new Color32(0, 0, 0, 230);
        return new Color32(14, 12, 12, 225);
    }

    static Transform FindDeep(Transform parent, string name)
    {
        foreach (Transform child in parent)
        {
            if (child.name == name) return child;
            Transform found = FindDeep(child, name);
            if (found != null) return found;
        }
        return null;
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
