using DeadFlock.Lobby;
using DeadFlock.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Adds the online-room UI to the Lobby scene: room name + join code, player list with kick buttons,
// and the host panel (start, capacity 2/3/4, password). Re-runnable.
public static class BuildLobbyOnline
{
    const string S = "Assets/Sprites/Settings/";
    static readonly Color Cream = new Color(0.94f, 0.86f, 0.78f);
    static readonly Color Dim = new Color(0.94f, 0.86f, 0.78f, 0.55f);
    static readonly Color Red = new Color(0.85f, 0.2f, 0.17f);
    static Font core, pride;
    static Sprite btnN, btnS;

    static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 size, Vector2 pos)
    {
        var go = new GameObject(name, typeof(RectTransform)); go.layer = LayerMask.NameToLayer("UI");
        var rt = (RectTransform)go.transform; rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = anchor; rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = size; rt.anchoredPosition = pos; return rt;
    }
    static Text Txt(RectTransform rt, string s, Font f, int size, Color c, TextAnchor a = TextAnchor.MiddleCenter)
    {
        var t = rt.gameObject.AddComponent<Text>(); t.font = f; t.text = s; t.fontSize = size; t.color = c; t.alignment = a;
        t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false; t.lineSpacing = 1.15f;
        var sh = rt.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.9f); sh.effectDistance = new Vector2(2, -2);
        return t;
    }
    static Button Btn(string name, Transform parent, Vector2 anchor, Vector2 size, Vector2 pos, string label, int fs)
    {
        var rt = Rect(name, parent, anchor, size, pos);
        var img = rt.gameObject.AddComponent<Image>(); img.sprite = btnN;
        var b = rt.gameObject.AddComponent<Button>(); b.targetGraphic = img; b.transition = Selectable.Transition.SpriteSwap;
        b.spriteState = new SpriteState { highlightedSprite = btnS, selectedSprite = btnS, pressedSprite = btnS, disabledSprite = btnN };
        Txt(Rect("Label", rt, new Vector2(0.5f, 0.5f), size, new Vector2(0, 2)), label, core, fs, Cream);
        var f = rt.gameObject.AddComponent<MenuButtonFocus>();
        var so = new SerializedObject(f); so.FindProperty("selectedScale").floatValue = 1.04f; so.ApplyModifiedPropertiesWithoutUndo();
        return b;
    }

    public static string Main()
    {
        core = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/VITRO_Font_TTF/VITRO CORE TTF.ttf");
        pride = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/VITRO_Font_TTF/VITRO PRIDE TTF.ttf");
        btnN = AssetDatabase.LoadAssetAtPath<Sprite>(S + "Buttons/SmallBtn_Normal.png");
        btnS = AssetDatabase.LoadAssetAtPath<Sprite>(S + "Buttons/SmallBtn_Selected.png");

        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Lobby.unity", OpenSceneMode.Single);
        var ui = GameObject.Find("LobbyUI").transform;
        foreach (var n in new[] { "RoomInfo", "PlayerList", "HostPanel" }) { var o = ui.Find(n); if (o) Object.DestroyImmediate(o.gameObject); }

        // Room name + join code (top-left).
        var info = Txt(Rect("RoomInfo", ui, new Vector2(0, 1), new Vector2(700, 110), new Vector2(380, -80)), "", pride, 32, Cream, TextAnchor.UpperLeft);

        // Player list (right side).
        var list = Rect("PlayerList", ui, new Vector2(1, 0.5f), new Vector2(430, 330), new Vector2(-250, 120));
        list.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.55f);
        Txt(Rect("Head", list, new Vector2(0.5f, 1), new Vector2(400, 44), new Vector2(0, -28)), "참가자", core, 28, Red);
        var rowsRoot = Rect("Rows", list, new Vector2(0.5f, 1), new Vector2(410, 260), new Vector2(0, -190));
        var vlg = rowsRoot.gameObject.AddComponent<VerticalLayoutGroup>(); vlg.spacing = 6; vlg.childControlHeight = false; vlg.childControlWidth = true; vlg.childForceExpandHeight = false; vlg.childAlignment = TextAnchor.UpperCenter;
        var row = Rect("RowTemplate", rowsRoot, new Vector2(0.5f, 1), new Vector2(410, 58), Vector2.zero);
        row.gameObject.AddComponent<Image>().color = new Color(0.12f, 0.08f, 0.07f, 0.85f);
        Txt(Rect("Seat", row, new Vector2(0, 0.5f), new Vector2(200, 50), new Vector2(112, 0)), "1번 자리", pride, 26, Cream, TextAnchor.MiddleLeft);
        Txt(Rect("State", row, new Vector2(0, 0.5f), new Vector2(110, 50), new Vector2(260, 0)), "대기 중", pride, 22, Dim);
        Btn("Kick", row, new Vector2(1, 0.5f), new Vector2(96, 46), new Vector2(-56, 0), "내보내기", 18);

        // Host panel (bottom-right).
        var hp = Rect("HostPanel", ui, new Vector2(1, 0), new Vector2(430, 360), new Vector2(-250, 220));
        hp.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.55f);
        Txt(Rect("Head", hp, new Vector2(0.5f, 1), new Vector2(400, 40), new Vector2(0, -26)), "방장 설정", core, 26, Red);
        Txt(Rect("CapLabel", hp, new Vector2(0, 1), new Vector2(90, 40), new Vector2(60, -82)), "인원", core, 24, Cream);
        var caps = new Button[3];
        for (int i = 0; i < 3; i++) caps[i] = Btn($"Cap{i + 2}", hp, new Vector2(0, 1), new Vector2(92, 52), new Vector2(160 + i * 100, -82), $"{i + 2}명", 22);
        Txt(Rect("PwLabel", hp, new Vector2(0, 1), new Vector2(90, 40), new Vector2(60, -148)), "비번", core, 24, Cream);
        var pwGo = DefaultControls.CreateInputField(new DefaultControls.Resources());
        pwGo.name = "PasswordInput"; pwGo.layer = LayerMask.NameToLayer("UI");
        var pwRt = (RectTransform)pwGo.transform; pwRt.SetParent(hp, false); pwRt.anchorMin = pwRt.anchorMax = new Vector2(0, 1);
        pwRt.sizeDelta = new Vector2(190, 50); pwRt.anchoredPosition = new Vector2(210, -148);
        var pwImg = pwGo.GetComponent<Image>(); pwImg.sprite = null; pwImg.color = new Color(0.05f, 0.035f, 0.03f, 0.95f);
        var pw = pwGo.GetComponent<InputField>(); pw.contentType = InputField.ContentType.Password;
        pw.textComponent.font = pride; pw.textComponent.fontSize = 24; pw.textComponent.color = Cream;
        var ph = (Text)pw.placeholder; ph.font = pride; ph.fontSize = 20; ph.color = Dim; ph.fontStyle = FontStyle.Normal; ph.text = "숫자 4자리";
        var apply = Btn("PwApply", hp, new Vector2(0, 1), new Vector2(100, 52), new Vector2(360, -148), "적용", 22);
        Txt(Rect("LockLabel", hp, new Vector2(0, 1), new Vector2(90, 40), new Vector2(60, -210)), "입장", core, 24, Cream);
        var lockBtn = Btn("Btn_Lock", hp, new Vector2(0, 1), new Vector2(300, 54), new Vector2(260, -210), "방 잠그기", 24);
        var start = Btn("Btn_Start", hp, new Vector2(0.5f, 0), new Vector2(300, 96), new Vector2(0, 62), "게임 시작", 34);

        var ctrl = Object.FindAnyObjectByType<LobbyController>();
        var so = new SerializedObject(ctrl);
        void Set(string n, Object o) { var p = so.FindProperty(n); if (p == null) throw new System.Exception("No field " + n); p.objectReferenceValue = o; }
        Set("seatsRoot", GameObject.Find("Players").transform);
        Set("roomInfoText", info); Set("playerList", rowsRoot); Set("playerRowTemplate", row.gameObject);
        Set("hostPanel", hp.gameObject); Set("startButton", start); Set("passwordInput", pw); Set("passwordApply", apply); Set("lockButton", lockBtn);
        var arr = so.FindProperty("capacityButtons"); arr.arraySize = 3; for (int i = 0; i < 3; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = caps[i];
        so.ApplyModifiedPropertiesWithoutUndo();

        hp.gameObject.SetActive(false);
        EditorSceneManager.MarkSceneDirty(scene);
        return "saved=" + EditorSceneManager.SaveScene(scene);
    }
}
