using DeadFlock.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UI;

// Builds (or rebuilds) the settings window inside the MainMenu canvas and wires it up.
public static class BuildSettingsMenu
{
    const string S = "Assets/Sprites/Settings/";
    const string CoreFont = "Assets/Fonts/VITRO_Font_TTF/VITRO CORE TTF.ttf";
    const string PrideFont = "Assets/Fonts/VITRO_Font_TTF/VITRO PRIDE TTF.ttf";
    static readonly Color Cream = new Color(0.94f, 0.86f, 0.78f);
    static readonly Color Dim = new Color(0.94f, 0.86f, 0.78f, 0.55f);

    static Font core, pride;

    static Sprite Sp(string p)
    {
        var s = AssetDatabase.LoadAssetAtPath<Sprite>(S + p + ".png");
        if (s == null) throw new System.Exception("Sprite not found: " + p);
        return s;
    }

    static RectTransform Rect(string name, Transform parent, Vector2 size, Vector2 pos)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;
        return rt;
    }

    static void Stretch(RectTransform rt, float l = 0, float b = 0, float r = 0, float t = 0)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(l, b); rt.offsetMax = new Vector2(-r, -t);
    }

    static Image Img(RectTransform rt, Sprite s, bool preserve = true)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = s; img.preserveAspect = preserve;
        return img;
    }

    static Text Txt(RectTransform rt, string text, Font font, int size, TextAnchor align, Color color)
    {
        var t = rt.gameObject.AddComponent<Text>();
        t.font = font; t.text = text; t.fontSize = size; t.alignment = align; t.color = color;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        var sh = rt.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0, 0, 0, 0.8f); sh.effectDistance = new Vector2(2, -2);
        return t;
    }

    static void Focus(GameObject go, float scale)
    {
        var f = go.AddComponent<MenuButtonFocus>();
        var so = new SerializedObject(f);
        so.FindProperty("selectedScale").floatValue = scale;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void ConfigureListSprite()
    {
        var imp = (TextureImporter)AssetImporter.GetAtPath(S + "Dropdown/Dropdown_List.png");
        imp.spriteBorder = new Vector4(90, 165, 90, 165);
        var ts = new TextureImporterSettings(); imp.ReadTextureSettings(ts); ts.spriteMeshType = SpriteMeshType.FullRect; imp.SetTextureSettings(ts); // L B R T, keeps the corner ornaments when stretched
        imp.SaveAndReimport();
    }

    public static string Main()
    {
        ConfigureListSprite();
        core = AssetDatabase.LoadAssetAtPath<Font>(CoreFont);
        pride = AssetDatabase.LoadAssetAtPath<Font>(PrideFont);
        if (core == null || pride == null) throw new System.Exception("Fonts not found");

        var scene = EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Single);
        var canvas = GameObject.Find("MainMenu");
        var old = canvas.transform.Find("SettingsMenu");
        if (old) Object.DestroyImmediate(old.gameObject);

        // Root: full screen, dark veil, faded out and hidden until opened.
        var root = Rect("SettingsMenu", canvas.transform, Vector2.zero, Vector2.zero);
        Stretch(root);
        var cg = root.gameObject.AddComponent<CanvasGroup>();
        cg.alpha = 0f; cg.interactable = false; cg.blocksRaycasts = false;
        var veil = Rect("Veil", root, Vector2.zero, Vector2.zero);
        Stretch(veil);
        veil.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.72f);

        var panel = Rect("Panel", root, new Vector2(1200, 772), Vector2.zero);
        Img(panel, Sp("Panel/Settings_Panel_BG"));

        var title = Rect("TitlePlate", panel, new Vector2(560, 106), new Vector2(0, 372));
        Img(title, Sp("Panel/Settings_TitlePlate"));
        Txt(Rect("Title", title, new Vector2(400, 80), new Vector2(0, 2)), "설정", core, 46, TextAnchor.MiddleCenter, Cream);

        const float labelX = -330f, controlLeft = -150f;
        float[] rowY = { 268, 194, 120, 46, -28, -102, -176 };

        Text RowLabel(int i, string text) =>
            Txt(Rect("Label", Row(i), new Vector2(300, 60), new Vector2(labelX, 0)), text, pride, 32, TextAnchor.MiddleLeft, Cream);

        RectTransform Row(int i)
        {
            var existing = panel.Find("Row" + i);
            return existing ? (RectTransform)existing : Rect("Row" + i, panel, new Vector2(1100, 70), new Vector2(0, rowY[i]));
        }

        // Volume sliders
        Slider MakeSlider(int i, string label, out Text value)
        {
            RowLabel(i, label);
            var row = Row(i);
            var srt = Rect("Slider", row, new Vector2(520, 36), new Vector2(controlLeft + 260, 0));
            var track = Rect("Track", srt, Vector2.zero, Vector2.zero); Stretch(track);
            Img(track, Sp("Slider/Slider_Track"), false);
            var fillArea = Rect("Fill Area", srt, Vector2.zero, Vector2.zero); Stretch(fillArea, 14, 10, 14, 10);
            var fill = Rect("Fill", fillArea, Vector2.zero, Vector2.zero); Stretch(fill);
            var fillImg = Img(fill, Sp("Slider/Slider_Fill"), false);
            fillImg.type = Image.Type.Filled; fillImg.fillMethod = Image.FillMethod.Horizontal; fillImg.fillOrigin = 0;
            var handleArea = Rect("Handle Slide Area", srt, Vector2.zero, Vector2.zero); Stretch(handleArea, 14, 0, 14, 0);
            var handle = Rect("Handle", handleArea, new Vector2(54, 54), Vector2.zero);
            var handleImg = Img(handle, Sp("Slider/Slider_Handle"));
            var slider = srt.gameObject.AddComponent<Slider>();
            slider.fillRect = fill; slider.handleRect = handle; slider.targetGraphic = handleImg;
            slider.direction = Slider.Direction.LeftToRight; slider.minValue = 0; slider.maxValue = 1; slider.value = 1;
            slider.transition = Selectable.Transition.None;
            Focus(srt.gameObject, 1.03f);
            value = Txt(Rect("Value", row, new Vector2(110, 60), new Vector2(controlLeft + 600, 0)), "100%", pride, 30, TextAnchor.MiddleCenter, Cream);
            return slider;
        }
        var master = MakeSlider(0, "전체 음량", out var masterVal);
        var bgm = MakeSlider(1, "배경음", out var bgmVal);
        var sfx = MakeSlider(2, "효과음", out var sfxVal);
        var voice = MakeSlider(3, "음성 채팅", out var voiceVal);

        // Fullscreen toggle
        RowLabel(4, "전체 화면");
        var trt = Rect("Toggle", Row(4), new Vector2(54, 68), new Vector2(controlLeft + 27, 0));
        var tbg = Img(trt, Sp("Toggle/Toggle_Off"));
        var check = Rect("Checkmark", trt, Vector2.zero, Vector2.zero); Stretch(check);
        var checkImg = Img(check, Sp("Toggle/Toggle_On"));
        var toggle = trt.gameObject.AddComponent<Toggle>();
        toggle.targetGraphic = tbg; toggle.graphic = checkImg; toggle.isOn = true;
        toggle.transition = Selectable.Transition.None;
        toggle.toggleTransition = Toggle.ToggleTransition.None;
        Focus(trt.gameObject, 1.08f);

        // Resolution dropdown
        RowLabel(5, "해상도");
        var dropdown = MakeDropdown(Row(5), new Vector2(controlLeft + 210, 0));

        // Head tilt key
        RowLabel(6, "고개 기울이기");
        var krt = Rect("KeySlot", Row(6), new Vector2(140, 77), new Vector2(controlLeft + 70, 0));
        var kimg = Img(krt, Sp("KeyBind/KeySlot_Normal"));
        var kbtn = krt.gameObject.AddComponent<Button>();
        kbtn.targetGraphic = kimg; kbtn.transition = Selectable.Transition.None;
        var klabel = Txt(Rect("Key", krt, new Vector2(130, 60), Vector2.zero), "Q", core, 30, TextAnchor.MiddleCenter, Cream);
        Focus(krt.gameObject, 1.06f);
        Txt(Rect("Hint", Row(6), new Vector2(420, 50), new Vector2(controlLeft + 370, 0)),
            "누른 뒤 원하는 키를 입력 (Esc 취소)", pride, 22, TextAnchor.MiddleLeft, Dim);

        // Bottom buttons
        Button SmallButton(string name, string label, float x)
        {
            var rt = Rect(name, panel, new Vector2(240, 83), new Vector2(x, -290));
            var img = Img(rt, Sp("Buttons/SmallBtn_Normal"));
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img; b.transition = Selectable.Transition.SpriteSwap;
            var sel = Sp("Buttons/SmallBtn_Selected");
            b.spriteState = new SpriteState { highlightedSprite = sel, selectedSprite = sel, pressedSprite = sel };
            Txt(Rect("Label", rt, new Vector2(220, 70), new Vector2(0, 2)), label, core, 30, TextAnchor.MiddleCenter, Cream);
            Focus(rt.gameObject, 1.05f);
            return b;
        }
        var reset = SmallButton("Btn_Reset", "기본값", -150);
        var close = SmallButton("Btn_Close", "닫기", 150);

        // Main menu buttons are blocked while the window is open.
        var buttons = canvas.transform.Find("Buttons").gameObject;
        var block = buttons.GetComponent<CanvasGroup>();
        if (block == null) block = buttons.AddComponent<CanvasGroup>();

        // Wire the SettingsMenu component.
        var menuAudio = canvas.GetComponent<MainMenuAudio>();
        var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>("Assets/Audio/DeadFlockMixer.mixer");
        var sm = root.gameObject.AddComponent<SettingsMenu>();
        var so = new SerializedObject(sm);
        void Set(string n, Object o) { var p = so.FindProperty(n); if (p == null) throw new System.Exception("No field " + n); p.objectReferenceValue = o; }
        Set("mixer", mixer); Set("menuAudio", menuAudio);
        Set("masterSlider", master); Set("bgmSlider", bgm); Set("sfxSlider", sfx); Set("voiceSlider", voice);
        Set("masterValue", masterVal); Set("bgmValue", bgmVal); Set("sfxValue", sfxVal); Set("voiceValue", voiceVal);
        Set("fullscreenToggle", toggle); Set("resolutionDropdown", dropdown);
        Set("headTiltButton", kbtn); Set("headTiltLabel", klabel);
        Set("keyNormal", Sp("KeyBind/KeySlot_Normal")); Set("keyWaiting", Sp("KeyBind/KeySlot_Waiting"));
        Set("resetButton", reset); Set("closeButton", close); Set("blockWhileOpen", block);
        so.ApplyModifiedPropertiesWithoutUndo();

        // Menu controller -> settings, audio -> click sound.
        var ctrl = canvas.GetComponent<MainMenuController>();
        var cso = new SerializedObject(ctrl);
        cso.FindProperty("settingsMenu").objectReferenceValue = sm;
        cso.ApplyModifiedPropertiesWithoutUndo();
        var aso = new SerializedObject(menuAudio);
        aso.FindProperty("click.clip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/MainMenu/SFX/SFX_Button_Click.wav");
        aso.FindProperty("click.volume").floatValue = 0.8f;
        aso.ApplyModifiedPropertiesWithoutUndo();

        root.SetAsLastSibling();
        root.gameObject.SetActive(false);
        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        return $"saved={saved} click={(aso.FindProperty("click.clip").objectReferenceValue != null)} mixer={(mixer != null)}";
    }

    static Dropdown MakeDropdown(Transform parent, Vector2 pos)
    {
        var res = new DefaultControls.Resources();
        var go = DefaultControls.CreateDropdown(res);
        go.layer = LayerMask.NameToLayer("UI");
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.sizeDelta = new Vector2(420, 97);
        rt.anchoredPosition = pos;
        go.name = "Dropdown";

        var dd = go.GetComponent<Dropdown>();
        var img = go.GetComponent<Image>();
        img.sprite = Sp("Dropdown/Dropdown_Box"); img.type = Image.Type.Simple; img.preserveAspect = true;
        dd.transition = Selectable.Transition.None;
        Focus(go, 1.03f);

        var label = (RectTransform)go.transform.Find("Label");
        label.offsetMin = new Vector2(34, 6); label.offsetMax = new Vector2(-96, -6);
        StyleText(label.GetComponent<Text>(), pride, 28, TextAnchor.MiddleLeft);
        go.transform.Find("Arrow").gameObject.SetActive(false);

        var template = (RectTransform)go.transform.Find("Template");
        template.sizeDelta = new Vector2(0, 320);
        template.anchoredPosition = new Vector2(0, 4);
        var timg = template.GetComponent<Image>();
        timg.sprite = Sp("Dropdown/Dropdown_List"); timg.type = Image.Type.Sliced; timg.pixelsPerUnitMultiplier = 3f; timg.color = Color.white;

        var viewport = (RectTransform)template.Find("Viewport");
        viewport.anchorMin = Vector2.zero; viewport.anchorMax = Vector2.one; viewport.pivot = new Vector2(0, 1);
        viewport.offsetMin = new Vector2(20, 54); viewport.offsetMax = new Vector2(-34, -54);
        Object.DestroyImmediate(viewport.GetComponent<Mask>());
        Object.DestroyImmediate(viewport.GetComponent<Image>());
        viewport.gameObject.AddComponent<RectMask2D>();
        // AutoHideAndExpandViewport would resize the viewport and undo the frame margins.
        template.GetComponent<ScrollRect>().verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

        var item = (RectTransform)viewport.Find("Content/Item");
        item.sizeDelta = new Vector2(0, 42);
        var itemToggle = item.GetComponent<Toggle>();
        var itemBg = item.Find("Item Background").GetComponent<Image>();
        itemBg.sprite = null; itemBg.color = Color.white;
        itemToggle.transition = Selectable.Transition.ColorTint;
        var cb = itemToggle.colors;
        cb.normalColor = new Color(1, 1, 1, 0);
        cb.highlightedColor = cb.selectedColor = new Color(0.55f, 0.08f, 0.08f, 0.85f);
        cb.pressedColor = new Color(0.7f, 0.1f, 0.1f, 1f);
        cb.colorMultiplier = 1f;
        itemToggle.colors = cb;
        var itemCheck = item.Find("Item Checkmark").GetComponent<Image>();
        itemCheck.sprite = null; itemCheck.color = new Color(0.94f, 0.86f, 0.78f, 1f);
        var icrt = (RectTransform)itemCheck.transform; icrt.sizeDelta = new Vector2(6, 22); icrt.anchoredPosition = new Vector2(10, 0);
        var itemLabel = (RectTransform)item.Find("Item Label");
        itemLabel.offsetMin = new Vector2(26, 1); itemLabel.offsetMax = new Vector2(-10, -2);
        StyleText(itemLabel.GetComponent<Text>(), pride, 24, TextAnchor.MiddleLeft);

        var content = (RectTransform)viewport.Find("Content");
        content.sizeDelta = new Vector2(0, 42);

        var sb = (RectTransform)template.Find("Scrollbar");
        sb.anchorMin = new Vector2(1, 0); sb.anchorMax = new Vector2(1, 1); sb.pivot = new Vector2(1, 1);
        sb.sizeDelta = new Vector2(8, -112); sb.anchoredPosition = new Vector2(-16, -56);
        var sbImg = sb.GetComponent<Image>(); sbImg.sprite = null; sbImg.color = new Color(0.08f, 0.05f, 0.04f, 0.9f);
        var handle = sb.Find("Sliding Area/Handle").GetComponent<Image>(); handle.sprite = null; handle.color = new Color(0.62f, 0.45f, 0.36f, 1f);
        return dd;
    }

    static void StyleText(Text t, Font f, int size, TextAnchor a)
    {
        t.font = f; t.fontSize = size; t.alignment = a; t.color = new Color(0.94f, 0.86f, 0.78f);
    }
}
