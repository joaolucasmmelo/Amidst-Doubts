using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Editor helper that builds the pause menu, wires the PauseMenu component and saves it as a prefab
public static class PauseMenuBuilder
{
    const string InputAssetPath = "Assets/_Project/Settings/InputSystem_Actions.inputactions";
    const string PrefabPath = "Assets/_Project/Prefabs/UI/PauseMenuCanvas.prefab";

    [MenuItem("Tools/Amidst Doubts/Create Pause Menu")]
    static void Create()
    {
        // Canvas on top of everything else
        GameObject canvasGO = new GameObject("PauseMenuCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Undo.RegisterCreatedObjectUndo(canvasGO, "Create Pause Menu");
        Canvas canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        CanvasScaler scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        // Translucent black overlay so the game stays visible behind it
        RectTransform panel = CreateRect("PausePanel", canvasGO.transform);
        Stretch(panel);
        Image overlay = panel.gameObject.AddComponent<Image>();
        overlay.color = new Color(0f, 0f, 0f, 0.65f);

        // Options stacked vertically on the left side
        RectTransform optionsRoot = CreateRect("Options", panel);
        optionsRoot.anchorMin = new Vector2(0f, 0.5f);
        optionsRoot.anchorMax = new Vector2(0f, 0.5f);
        optionsRoot.pivot = new Vector2(0f, 0.5f);
        optionsRoot.anchoredPosition = new Vector2(140f, 0f);
        optionsRoot.sizeDelta = new Vector2(500f, 200f);
        VerticalLayoutGroup layout = optionsRoot.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 24f;
        layout.childAlignment = TextAnchor.MiddleLeft;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        TextMeshProUGUI continueLabel = CreateText("Continue", optionsRoot, "Continue", 56f, TextAlignmentOptions.Left);
        TextMeshProUGUI quitLabel = CreateText("Quit", optionsRoot, "Quit", 56f, TextAlignmentOptions.Left);

        // Description of the selected option, bottom center
        TextMeshProUGUI description = CreateText("Description", panel, "", 28f, TextAlignmentOptions.Bottom);
        RectTransform descRect = description.rectTransform;
        descRect.anchorMin = new Vector2(0.5f, 0f);
        descRect.anchorMax = new Vector2(0.5f, 0f);
        descRect.pivot = new Vector2(0.5f, 0f);
        descRect.anchoredPosition = new Vector2(0f, 60f);
        descRect.sizeDelta = new Vector2(900f, 80f);
        description.color = new Color(1f, 1f, 1f, 0.8f);

        // Control hints, bottom right
        TextMeshProUGUI hints = CreateText("ControlHints", panel, "", 26f, TextAlignmentOptions.BottomRight);
        RectTransform hintsRect = hints.rectTransform;
        hintsRect.anchorMin = new Vector2(1f, 0f);
        hintsRect.anchorMax = new Vector2(1f, 0f);
        hintsRect.pivot = new Vector2(1f, 0f);
        hintsRect.anchoredPosition = new Vector2(-60f, 60f);
        hintsRect.sizeDelta = new Vector2(700f, 60f);

        // Wire the component
        PauseMenu menu = canvasGO.AddComponent<PauseMenu>();
        SerializedObject so = new SerializedObject(menu);
        so.FindProperty("pausePanel").objectReferenceValue = panel.gameObject;
        so.FindProperty("descriptionText").objectReferenceValue = description;
        so.FindProperty("controlHintsText").objectReferenceValue = hints;

        SerializedProperty options = so.FindProperty("options");
        options.GetArrayElementAtIndex(0).FindPropertyRelative("label").objectReferenceValue = continueLabel;
        options.GetArrayElementAtIndex(1).FindPropertyRelative("label").objectReferenceValue = quitLabel;

        InputActionReference[] refs = AssetDatabase.LoadAllAssetsAtPath(InputAssetPath).OfType<InputActionReference>().ToArray();
        AssignAction(so, refs, "pauseAction", "Inventory/Pause");
        AssignAction(so, refs, "navigateAction", "Inventory/Navigate");
        AssignAction(so, refs, "confirmAction", "Inventory/Confirm");
        AssignAction(so, refs, "cancelAction", "Inventory/Cancel");
        so.ApplyModifiedPropertiesWithoutUndo();

        panel.gameObject.SetActive(false);

        // Saves the hierarchy as a prefab and keeps the scene object as a connected instance
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null
            && !EditorUtility.DisplayDialog("Pause Menu", $"{PrefabPath} already exists. Overwrite it?", "Overwrite", "Cancel"))
        {
            Object.DestroyImmediate(canvasGO);
            return;
        }
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(PrefabPath));
        PrefabUtility.SaveAsPrefabAssetAndConnect(canvasGO, PrefabPath, InteractionMode.UserAction);

        Selection.activeGameObject = canvasGO;
        EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
        Debug.Log($"Pause menu prefab saved at {PrefabPath} and added to the open scene.");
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

    static TextMeshProUGUI CreateText(string name, Transform parent, string text, float size, TextAlignmentOptions alignment)
    {
        TextMeshProUGUI tmp = CreateRect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.alignment = alignment;
        tmp.raycastTarget = false;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        return tmp;
    }
}
