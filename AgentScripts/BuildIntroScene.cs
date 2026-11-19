using System.Linq;
using DeadFlock.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UI;

// Builds Assets/Scenes/Intro.unity (host welcome broadcast) and makes it the first scene; drops the old Login scene.
public static class BuildIntroScene
{
    const string ScenePath = "Assets/Scenes/Intro.unity";
    static readonly Color Cream = new Color(0.94f, 0.86f, 0.78f);

    static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform)); go.layer = LayerMask.NameToLayer("UI");
        var rt = (RectTransform)go.transform; rt.SetParent(parent, false); return rt;
    }
    static void Stretch(RectTransform rt) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; }
    static Text Txt(RectTransform rt, string s, Font f, int size, Color c, TextAnchor a)
    {
        var t = rt.gameObject.AddComponent<Text>(); t.font = f; t.text = s; t.fontSize = size; t.color = c; t.alignment = a;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false;
        var sh = rt.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.9f); sh.effectDistance = new Vector2(2, -2);
        return t;
    }

    public static string Main()
    {
        var core = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/VITRO_Font_TTF/VITRO CORE TTF.ttf");
        var pride = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/VITRO_Font_TTF/VITRO PRIDE TTF.ttf");

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var cam = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
        cam.tag = "MainCamera"; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;

        var cgo = new GameObject("Intro", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        cgo.layer = LayerMask.NameToLayer("UI");
        cgo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var sc = cgo.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 0.5f;

        var screen = Rect("Screen", cgo.transform); Stretch(screen);
        var group = screen.gameObject.AddComponent<CanvasGroup>(); group.alpha = 0;
        var bg = Rect("Background", screen); Stretch(bg); bg.gameObject.AddComponent<Image>().color = new Color(0.025f, 0.03f, 0.035f);
        var noise = Rect("Noise", screen); Stretch(noise); var ri = noise.gameObject.AddComponent<RawImage>(); ri.raycastTarget = false;

        var dot = Rect("OnAirDot", screen); dot.anchorMin = dot.anchorMax = new Vector2(0, 1); dot.sizeDelta = new Vector2(22, 22); dot.anchoredPosition = new Vector2(70, -64);
        var dotImg = dot.gameObject.AddComponent<Image>(); dotImg.color = new Color(0.9f, 0.1f, 0.08f);
        var onAir = Rect("OnAir", screen); onAir.anchorMin = onAir.anchorMax = new Vector2(0, 1); onAir.pivot = new Vector2(0, 0.5f); onAir.sizeDelta = new Vector2(400, 40); onAir.anchoredPosition = new Vector2(94, -64);
        var onAirText = Txt(onAir, "방송 중", pride, 26, new Color(0.9f, 0.3f, 0.25f), TextAnchor.MiddleLeft);

        var line = Rect("Line", screen); line.anchorMin = line.anchorMax = new Vector2(0.5f, 0.5f); line.sizeDelta = new Vector2(1600, 120); line.anchoredPosition = new Vector2(0, 20);
        var lineText = Txt(line, "", core, 58, Cream, TextAnchor.MiddleCenter);

        var hint = Rect("SkipHint", screen); hint.anchorMin = hint.anchorMax = new Vector2(0.5f, 0); hint.sizeDelta = new Vector2(800, 40); hint.anchoredPosition = new Vector2(0, 70);
        var hintText = Txt(hint, "아무 키나 누르면 넘어갑니다", pride, 24, Cream, TextAnchor.MiddleCenter);

        var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>("Assets/Audio/DeadFlockMixer.mixer");
        var ib = cgo.AddComponent<IntroBroadcast>();
        var so = new SerializedObject(ib);
        so.FindProperty("lineText").objectReferenceValue = lineText;
        so.FindProperty("onAirText").objectReferenceValue = onAirText;
        so.FindProperty("onAirDot").objectReferenceValue = dotImg;
        so.FindProperty("screen").objectReferenceValue = group;
        so.FindProperty("noise").objectReferenceValue = ri;
        so.FindProperty("skipHint").objectReferenceValue = hintText;
        if (mixer) so.FindProperty("sfxGroup").objectReferenceValue = mixer.FindMatchingGroups("Master/SFX")[0];
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, ScenePath);

        var list = EditorBuildSettings.scenes.Where(s => s.path != ScenePath && s.path != "Assets/Scenes/Login.unity" && System.IO.File.Exists(s.path)).ToList();
        list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();
        return "build=" + string.Join(",", EditorBuildSettings.scenes.Select(s => System.IO.Path.GetFileNameWithoutExtension(s.path)));
    }
}
