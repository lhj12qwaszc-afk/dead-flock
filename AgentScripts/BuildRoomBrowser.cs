using DeadFlock.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Builds the "방 찾기" (room browser) window in the MainMenu scene and hooks it to the 게임 시작 button.
public static class BuildRoomBrowser
{
    const string S = "Assets/Sprites/Settings/";
    static readonly Color Cream = new Color(0.94f, 0.86f, 0.78f);
    static readonly Color Dim = new Color(0.94f, 0.86f, 0.78f, 0.55f);
    static readonly Color Red = new Color(0.85f, 0.2f, 0.17f);
    static Font core, pride;
    static Sprite btnN, btnS;

    static RectTransform Rect(string name, Transform parent, Vector2 size, Vector2 pos)
    {
        var go = new GameObject(name, typeof(RectTransform)); go.layer = LayerMask.NameToLayer("UI");
        var rt = (RectTransform)go.transform; rt.SetParent(parent, false); rt.sizeDelta = size; rt.anchoredPosition = pos; return rt;
    }
    static void Stretch(RectTransform rt) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; }
    static Image Box(RectTransform rt, Color c) { var i = rt.gameObject.AddComponent<Image>(); i.color = c; return i; }
    static Text Txt(RectTransform rt, string s, Font f, int size, Color c, TextAnchor a = TextAnchor.MiddleCenter)
    {
        var t = rt.gameObject.AddComponent<Text>(); t.font = f; t.text = s; t.fontSize = size; t.color = c; t.alignment = a;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false;
        var sh = rt.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.85f); sh.effectDistance = new Vector2(2, -2);
        return t;
    }
    static Button Btn(string name, Transform parent, Vector2 size, Vector2 pos, string label, int fs = 28)
    {
        var rt = Rect(name, parent, size, pos);
        var img = rt.gameObject.AddComponent<Image>(); img.sprite = btnN; img.preserveAspect = false; img.type = Image.Type.Simple;
        var b = rt.gameObject.AddComponent<Button>(); b.targetGraphic = img; b.transition = Selectable.Transition.SpriteSwap;
        b.spriteState = new SpriteState { highlightedSprite = btnS, selectedSprite = btnS, pressedSprite = btnS };
        Txt(Rect("Label", rt, size, new Vector2(0, 2)), label, core, fs, Cream);
        var f = rt.gameObject.AddComponent<MenuButtonFocus>();
        var so = new SerializedObject(f); so.FindProperty("selectedScale").floatValue = 1.04f; so.ApplyModifiedPropertiesWithoutUndo();
        return b;
    }
    static InputField Input(string name, Transform parent, Vector2 size, Vector2 pos, string placeholder, bool password = false)
    {
        var go = DefaultControls.CreateInputField(new DefaultControls.Resources());
        go.name = name; go.layer = LayerMask.NameToLayer("UI");
        var rt = (RectTransform)go.transform; rt.SetParent(parent, false); rt.sizeDelta = size; rt.anchoredPosition = pos;
        var img = go.GetComponent<Image>(); img.sprite = null; img.color = new Color(0.05f, 0.035f, 0.03f, 0.9f);
        var outline = go.AddComponent<Outline>(); outline.effectColor = new Color(0.62f, 0.45f, 0.36f, 0.8f); outline.effectDistance = new Vector2(2, -2);
        var f = go.GetComponent<InputField>();
        var t = f.textComponent; t.font = pride; t.fontSize = 28; t.color = Cream; t.alignment = TextAnchor.MiddleLeft;
        var ph = (Text)f.placeholder; ph.font = pride; ph.fontSize = 26; ph.color = Dim; ph.text = placeholder; ph.fontStyle = FontStyle.Normal; ph.alignment = TextAnchor.MiddleLeft;
        foreach (RectTransform c in rt) { c.offsetMin = new Vector2(16, 4); c.offsetMax = new Vector2(-16, -4); }
        if (password) f.contentType = InputField.ContentType.Password;
        f.caretColor = Cream; f.selectionColor = new Color(0.6f, 0.1f, 0.1f, 0.6f);
        return f;
    }

    public static string Main()
    {
        core = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/VITRO_Font_TTF/VITRO CORE TTF.ttf");
        pride = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/VITRO_Font_TTF/VITRO PRIDE TTF.ttf");
        btnN = AssetDatabase.LoadAssetAtPath<Sprite>(S + "Buttons/SmallBtn_Normal.png");
        btnS = AssetDatabase.LoadAssetAtPath<Sprite>(S + "Buttons/SmallBtn_Selected.png");

        var scene = EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Single);
        var canvas = GameObject.Find("MainMenu");
        var old = canvas.transform.Find("RoomBrowser"); if (old) Object.DestroyImmediate(old.gameObject);

        var root = Rect("RoomBrowser", canvas.transform, Vector2.zero, Vector2.zero); Stretch(root);
        var cg = root.gameObject.AddComponent<CanvasGroup>(); cg.alpha = 0; cg.interactable = false; cg.blocksRaycasts = false;
        var veil = Rect("Veil", root, Vector2.zero, Vector2.zero); Stretch(veil); Box(veil, new Color(0, 0, 0, 0.78f));
        var panel = Rect("Panel", root, new Vector2(1200, 772), Vector2.zero);
        var pimg = panel.gameObject.AddComponent<Image>(); pimg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(S + "Panel/Settings_Panel_BG.png"); pimg.preserveAspect = true;
        var title = Rect("TitlePlate", panel, new Vector2(560, 106), new Vector2(0, 372));
        var timg = title.gameObject.AddComponent<Image>(); timg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(S + "Panel/Settings_TitlePlate.png"); timg.preserveAspect = true;
        var winTitle = Txt(Rect("Title", title, new Vector2(400, 80), new Vector2(0, 2)), "방 찾기", core, 46, Cream);

        // --- list ---
        var listBg = Rect("List", panel, new Vector2(690, 490), new Vector2(-175, 45)); Box(listBg, new Color(0.03f, 0.02f, 0.015f, 0.6f));
        { var ec = new Color(0.72f, 0.5f, 0.38f, 0.35f);
          Box(Rect("EdgeT", listBg, new Vector2(690, 2), new Vector2(0, 244)), ec); Box(Rect("EdgeB", listBg, new Vector2(690, 2), new Vector2(0, -244)), ec);
          Box(Rect("EdgeL", listBg, new Vector2(2, 490), new Vector2(-344, 0)), ec); Box(Rect("EdgeR", listBg, new Vector2(2, 490), new Vector2(344, 0)), ec); }
        { var band = Rect("HeadBand", listBg, new Vector2(690, 48), new Vector2(0, 218)); Box(band, new Color(0.3f, 0.06f, 0.05f, 0.35f)); }
        Txt(Rect("HeadName", listBg, new Vector2(300, 40), new Vector2(-160, 218)), "방 이름", core, 24, Cream, TextAnchor.MiddleLeft);
        Txt(Rect("HeadCount", listBg, new Vector2(120, 40), new Vector2(270, 218)), "인원", core, 24, Cream);
        var view = Rect("Viewport", listBg, new Vector2(670, 420), new Vector2(0, -25)); view.gameObject.AddComponent<RectMask2D>();
        var content = Rect("Content", view, new Vector2(670, 0), Vector2.zero);
        content.anchorMin = content.anchorMax = new Vector2(0.5f, 1); content.pivot = new Vector2(0.5f, 1);
        var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>(); vlg.spacing = 6; vlg.childControlHeight = false; vlg.childControlWidth = true; vlg.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var sr = view.gameObject.AddComponent<ScrollRect>(); sr.content = content; sr.horizontal = false; sr.movementType = ScrollRect.MovementType.Clamped; sr.scrollSensitivity = 30;

        var row = Rect("RowTemplate", content, new Vector2(670, 62), Vector2.zero);
        var rimg = Box(row, new Color(0.14f, 0.09f, 0.075f, 0.85f));
        var rb = row.gameObject.AddComponent<Button>(); rb.targetGraphic = rimg;
        var cb = rb.colors; cb.normalColor = Color.white; cb.highlightedColor = cb.selectedColor = new Color(1.6f, 0.6f, 0.55f); cb.pressedColor = new Color(2f, 0.6f, 0.5f); cb.colorMultiplier = 1.5f; rb.colors = cb;
        Txt(Rect("Name", row, new Vector2(380, 50), new Vector2(-125, 0)), "방 이름", pride, 28, Cream, TextAnchor.MiddleLeft);
        Txt(Rect("Lock", row, new Vector2(110, 50), new Vector2(150, 0)), "", pride, 20, Dim);
        Txt(Rect("Count", row, new Vector2(110, 50), new Vector2(270, 0)), "1 / 4", pride, 28, Cream);
        var empty = Txt(Rect("Empty", listBg, new Vector2(640, 60), new Vector2(0, 0)), "열린 방이 없습니다\n방을 만들어 보세요", pride, 28, Dim);

        // --- right column ---
        var create = Btn("Btn_Create", panel, new Vector2(270, 90), new Vector2(330, 200), "방 만들기", 30);
        var refresh = Btn("Btn_Refresh", panel, new Vector2(270, 80), new Vector2(330, 110), "새로고침", 28);
        var codeLabel = Txt(Rect("CodeLabel", panel, new Vector2(270, 40), new Vector2(330, 30)), "참가 코드", core, 26, Red);
        var code = Input("CodeInput", panel, new Vector2(270, 62), new Vector2(330, -20), "코드 입력");
        var joinCode = Btn("Btn_JoinCode", panel, new Vector2(270, 80), new Vector2(330, -105), "코드로 참가", 28);

        var status = Txt(Rect("Status", panel, new Vector2(1000, 40), new Vector2(0, -230)), "", pride, 24, new Color(1f, 0.55f, 0.45f));
        var close = Btn("Btn_Close", panel, new Vector2(240, 83), new Vector2(0, -290), "닫기", 30);

        // --- create page ---
        var cp = Rect("CreatePage", panel, new Vector2(1010, 580), new Vector2(0, 25)); Box(cp, new Color(0, 0, 0, 0));

        var roomName = Txt(Rect("RoomName", cp, new Vector2(800, 80), new Vector2(0, 210)), "", core, 66, Cream);

        Txt(Rect("CountLabel", cp, new Vector2(240, 60), new Vector2(-330, 80)), "인원", core, 38, Cream, TextAnchor.MiddleLeft);
        var counts = new Button[3];
        for (int i = 0; i < 3; i++) counts[i] = Btn($"Btn_Count{i + 2}", cp, new Vector2(190, 86), new Vector2(-95 + i * 215, 80), $"{i + 2}명", 34);
        Txt(Rect("PwLabel", cp, new Vector2(240, 60), new Vector2(-330, -40)), "비밀번호", core, 38, Cream, TextAnchor.MiddleLeft);
        var pwIn = Input("PasswordInput", cp, new Vector2(620, 80), new Vector2(120, -40), "선택 사항 · 숫자 4자리", true); pwIn.textComponent.fontSize = 34; ((Text)pwIn.placeholder).fontSize = 30;
        var createOk = Btn("Btn_CreateOk", cp, new Vector2(290, 100), new Vector2(-165, -175), "만들기", 36);
        var createNo = Btn("Btn_CreateCancel", cp, new Vector2(290, 100), new Vector2(165, -175), "취소", 36);

        // --- password page ---
        var pp = Rect("PasswordPage", panel, new Vector2(1010, 500), new Vector2(0, 30)); Box(pp, new Color(0, 0, 0, 0));
        var ptitle = Txt(Rect("Head", pp, new Vector2(800, 50), new Vector2(0, 120)), "비밀번호", core, 34, Red);
        var joinPw = Input("JoinPasswordInput", pp, new Vector2(560, 62), new Vector2(0, 20), "비밀번호 입력", true);
        var pwOk = Btn("Btn_PwOk", pp, new Vector2(240, 83), new Vector2(-140, -110), "들어가기", 30);
        var pwNo = Btn("Btn_PwCancel", pp, new Vector2(240, 83), new Vector2(140, -110), "취소", 30);
        cp.gameObject.SetActive(false); pp.gameObject.SetActive(false);

        // --- wire ---
        var buttons = canvas.transform.Find("Buttons").gameObject;
        var block = buttons.GetComponent<CanvasGroup>() ?? buttons.AddComponent<CanvasGroup>();
        var rbz = root.gameObject.AddComponent<RoomBrowser>();
        var so = new SerializedObject(rbz);
        void Set(string n, Object o) { var p = so.FindProperty(n); if (p == null) throw new System.Exception("No field " + n); p.objectReferenceValue = o; }
        Set("menuAudio", canvas.GetComponent<MainMenuAudio>()); Set("blockWhileOpen", block);
        Set("listContent", content); Set("rowTemplate", rb); Set("emptyText", empty); Set("refreshButton", refresh); Set("createButton", create);
        Set("codeInput", code); Set("joinCodeButton", joinCode); Set("closeButton", close); Set("statusText", status);
        Set("createPage", cp.gameObject); Set("windowTitle", winTitle);
        { var bo = so.FindProperty("browseOnly"); var arr2 = new GameObject[] { listBg.gameObject, create.gameObject, refresh.gameObject, codeLabel.gameObject, code.gameObject, joinCode.gameObject }; bo.arraySize = arr2.Length; for (int k = 0; k < arr2.Length; k++) bo.GetArrayElementAtIndex(k).objectReferenceValue = arr2[k]; }
        Set("roomNameText", roomName); Set("passwordInput", pwIn); Set("createConfirm", createOk); Set("createCancel", createNo);
        Set("passwordPage", pp.gameObject); Set("passwordTitle", ptitle); Set("joinPasswordInput", joinPw); Set("passwordConfirm", pwOk); Set("passwordCancel", pwNo);
        var arr = so.FindProperty("countButtons"); arr.arraySize = 3; for (int i = 0; i < 3; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = counts[i];
        so.ApplyModifiedPropertiesWithoutUndo();

        var ctrl = canvas.GetComponent<MainMenuController>();
        var cso = new SerializedObject(ctrl); cso.FindProperty("roomBrowser").objectReferenceValue = rbz; cso.ApplyModifiedPropertiesWithoutUndo();

        root.SetAsLastSibling(); root.gameObject.SetActive(false);
        EditorSceneManager.MarkSceneDirty(scene);
        return "saved=" + EditorSceneManager.SaveScene(scene);
    }
}
