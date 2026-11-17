using DeadFlock.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class BuildMainMenu
{
    const string Root = "Assets/Sprites/MainMenu/";
    const string ScenePath = "Assets/Scenes/MainMenu.unity";

    static Sprite S(string p)
    {
        var s = AssetDatabase.LoadAssetAtPath<Sprite>(Root + p);
        if (s == null) throw new System.Exception("Sprite not found: " + p);
        return s;
    }

    static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    public static string Main()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Camera (UI is overlay; camera just clears to black)
        var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        camGo.tag = "MainCamera";
        var cam = camGo.GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;

        // EventSystem with the new Input System module
        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

        // Canvas
        var canvasGo = new GameObject("MainMenu", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.layer = LayerMask.NameToLayer("UI");
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // Background: fills the screen, keeps aspect (crops instead of stretching)
        var bgSprite = S("Background/DeadFlock_MainMenu_Background.png");
        var bg = Rect("Background", canvasGo.transform);
        bg.anchorMin = bg.anchorMax = new Vector2(0.5f, 0.5f);
        var bgImg = bg.gameObject.AddComponent<Image>();
        bgImg.sprite = bgSprite;
        bgImg.raycastTarget = false;
        var fit = bg.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        fit.aspectRatio = bgSprite.rect.width / bgSprite.rect.height;

        // Logo: top center
        var logo = Rect("Logo", canvasGo.transform);
        logo.anchorMin = logo.anchorMax = new Vector2(0.5f, 1f);
        logo.pivot = new Vector2(0.5f, 1f);
        logo.anchoredPosition = new Vector2(0, -30);
        logo.sizeDelta = new Vector2(780, 260);
        var logoImg = logo.gameObject.AddComponent<Image>();
        logoImg.sprite = S("Logo/DeadFlock_Title_Logo.png");
        logoImg.preserveAspect = true;
        logoImg.raycastTarget = false;

        // Buttons: bottom center, stacked
        var list = Rect("Buttons", canvasGo.transform);
        list.anchorMin = list.anchorMax = new Vector2(0.5f, 0f);
        list.pivot = new Vector2(0.5f, 0f);
        list.anchoredPosition = new Vector2(0, 16);
        list.sizeDelta = new Vector2(460, 4 * 115 - 3 * 30);
        var vlg = list.gameObject.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = -30;
        vlg.childAlignment = TextAnchor.MiddleCenter;
        vlg.childControlWidth = vlg.childControlHeight = true;
        vlg.childForceExpandWidth = vlg.childForceExpandHeight = false;

        Button Make(string name, string key)
        {
            var rt = Rect(name, list);
            var le = rt.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = 460; le.preferredHeight = 115;
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = S($"Buttons/Btn_{key}_Normal.png");
            img.preserveAspect = true;
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.SpriteSwap;
            var sel = S($"Buttons/Btn_{key}_Selected.png");
            btn.spriteState = new SpriteState { highlightedSprite = sel, pressedSprite = sel, selectedSprite = sel };
            btn.navigation = new Navigation { mode = Navigation.Mode.Vertical, wrapAround = true };
            rt.gameObject.AddComponent<MenuButtonFocus>();
            return btn;
        }

        var start = Make("Btn_Start", "Start");
        var settings = Make("Btn_Settings", "Settings");
        var credits = Make("Btn_Credits", "Credits");
        var quit = Make("Btn_Quit", "Quit");

        var ctrl = canvasGo.AddComponent<MainMenuController>();
        var so = new SerializedObject(ctrl);
        so.FindProperty("startButton").objectReferenceValue = start;
        so.FindProperty("settingsButton").objectReferenceValue = settings;
        so.FindProperty("creditsButton").objectReferenceValue = credits;
        so.FindProperty("quitButton").objectReferenceValue = quit;
        so.ApplyModifiedPropertiesWithoutUndo();

        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new System.Exception("Failed to save " + ScenePath);

        // Build list: MainMenu first, keep the rest
        var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ScenePath, true) };
        foreach (var s in EditorBuildSettings.scenes)
            if (s.path != ScenePath) scenes.Add(s);
        EditorBuildSettings.scenes = scenes.ToArray();

        var names = new System.Text.StringBuilder();
        foreach (var s in EditorBuildSettings.scenes) names.Append(s.path).Append(s.enabled ? "" : " (off)").Append("; ");
        return "saved " + ScenePath + " | build: " + names;
    }
}
