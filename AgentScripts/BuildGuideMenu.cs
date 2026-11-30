using System.IO;
using DeadFlock.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Replaces the old credits slot with a "게임 방법" (how to play) button + manual window in the MainMenu scene.
// 1) Makes Btn_Guide_Normal/Selected from the credits button art with the baked "크레딧" text painted out.
// 2) Puts a Btn_Guide button (3rd in the list) with a "게임 방법" label.
// 3) Builds the GuideMenu window (rules + controls) and wires it to MainMenuController.
public static class BuildGuideMenu
{
    const string B = "Assets/Sprites/MainMenu/Buttons/";
    const string S = "Assets/Sprites/Settings/";
    const string CoreFont = "Assets/Fonts/VITRO_Font_TTF/VITRO CORE TTF.ttf";
    const string PrideFont = "Assets/Fonts/VITRO_Font_TTF/VITRO PRIDE TTF.ttf";
    static readonly Color Cream = new Color(0.94f, 0.86f, 0.78f);
    static readonly Color Dim = new Color(0.94f, 0.86f, 0.78f, 0.6f);
    static readonly Color Red = new Color(0.78f, 0.16f, 0.14f);

    // (kind, text): H = heading, L = line, K = head-tilt key line, Q = closing host line, G = gap
    static readonly (char, string)[] Lines =
    {
        ('H', "목표"),
        ('L', "마지막까지 살아남은 단 한 명만 이 방을 나갈 수 있습니다."),
        ('G', ""),
        ('H', "체력"),
        ('L', "모두 체력 5칸으로 시작합니다. 체력이 0이 되면 탈락합니다."),
        ('G', ""),
        ('H', "한 턴의 흐름"),
        ('L', "1.  테이블 가운데에 카드 5장이 놓입니다."),
        ('L', "2.  차례인 플레이어(공격자)만 다섯 장의 정체를 봅니다."),
        ('L', "3.  공격자가 살아 있는 상대 한 명을 지목합니다."),
        ('L', "4.  공격자는 말이나 준비된 대사로 상대를 속일 수 있습니다."),
        ('L', "5.  지목된 플레이어는 카드 1장을 고르거나, 선택을 거부합니다."),
        ('L', "     고르기 전에 카드를 한 번 섞을 수 있습니다 (공격자는 섞인 뒤에도 앞면을 봅니다)."),
        ('L', "6.  결과가 나오면 남은 카드도 모두 공개됩니다."),
        ('G', ""),
        ('H', "카드"),
        ('L', "안전 카드 — 아무 일도 일어나지 않습니다."),
        ('L', "위험 카드 — 체력 1칸이 줄어듭니다."),
        ('L', "희귀 위험 카드 — 체력 2칸이 줄어듭니다."),
        ('L', "특수 카드 — 진실·거짓 도전. 틀리면 체력과 관계없이 즉사합니다."),
        ('L', "회복 카드 — 체력 1칸을 되찾습니다 (최대 5칸). 한 판에 2~5장만 나옵니다."),
        ('G', ""),
        ('H', "선택 거부"),
        ('L', "게임 전체에서 단 한 번, 체력 1칸을 내고 카드를 피할 수 있습니다."),
        ('G', ""),
        ('H', "특수 카드 도전"),
        ('L', "발언자는 숨겨진 카드의 종류를 보고, 30초 동안 그 종류를 주장합니다."),
        ('L', "도전자는 15초 안에 그 주장이 '진실'인지 '거짓'인지 고릅니다."),
        ('L', "맞히면 체력 그대로 살아남고, 틀리거나 시간이 지나면 즉사합니다."),
        ('G', ""),
        ('H', "조작"),
        ('L', "카드 고르기 — 마우스로 카드 클릭 → '확정' 또는 '취소'"),
        ('L', "둘러보기 — 마우스 오른쪽 버튼을 누른 채 움직이기 (다른 사람에게도 내 고개 방향이 보임)"),
        ('K', ""),
        ('L', "음성 채팅 — 게임 방에서 마이크로 대화, M 키로 내 마이크 끄기/켜기"),
        ('L', "탈락하면 — 유령이 되어 방 안을 자유롭게 관전, 유령끼리만 대화"),
        ('L', "유령 이동 — WASD 이동 · 마우스 휠 위아래 · Shift 빠르게 · 오른쪽 드래그 둘러보기"),
        ('L', "뒤로 · 창 닫기 — Esc"),
        ('G', ""), ('G', ""),
        ('Q', "\"규칙을 잘 기억해 두시길 바랍니다.\""),
    };

    static Font core, pride;

    static Sprite Sp(string path)
    {
        var s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (s == null) throw new System.Exception("Sprite not found: " + path);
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

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    static Image Img(RectTransform rt, Sprite s)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = s; img.preserveAspect = true;
        return img;
    }

    static Text Txt(RectTransform rt, string text, Font font, int size, Color color, TextAnchor align = TextAnchor.MiddleCenter, bool wrap = false)
    {
        var t = rt.gameObject.AddComponent<Text>();
        t.font = font; t.text = text; t.fontSize = size; t.alignment = align; t.color = color;
        t.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.lineSpacing = 1.1f;
        t.raycastTarget = false;
        var sh = rt.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0, 0, 0, 0.85f); sh.effectDistance = new Vector2(2, -2);
        return t;
    }

    // ---------- button art ----------

    static string MakeBlankButton(string state)
    {
        string src = B + $"Btn_Credits_{state}.png", dst = B + $"Btn_Guide_{state}.png";
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.LoadImage(File.ReadAllBytes(src));
        int w = tex.width, h = tex.height;
        var px = tex.GetPixels32();
        // Baked text box (image coords, y down) and a clean patch of plate to the right of the divider.
        int x0 = 1080, x1 = 1545, yTop = 140, yBot = 296, srcX = 800, srcW = 250, feather = 14;
        var outPx = (Color32[])px.Clone();
        for (int iy = yTop - feather; iy <= yBot + feather; iy++)
        {
            int uy = h - 1 - iy;
            for (int ix = x0 - feather; ix <= x1 + feather; ix++)
            {
                int dx = Mathf.Max(x0 - ix, ix - x1, 0), dy = Mathf.Max(yTop - iy, iy - yBot, 0);
                float a = 1f - Mathf.Clamp01(Mathf.Max(dx, dy) / (float)feather);
                if (a <= 0f) continue;
                int sx = srcX + Mathf.Abs(((ix - x0) % (2 * srcW) + 2 * srcW) % (2 * srcW) - srcW); // mirror-tile, no seam
                var p = px[uy * w + sx]; var o = px[uy * w + ix];
                outPx[uy * w + ix] = Color32.Lerp(o, p, a);
            }
        }
        tex.SetPixels32(outPx); tex.Apply();
        File.WriteAllBytes(dst, tex.EncodeToPNG());
        AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceUpdate);
        var srcImp = (TextureImporter)AssetImporter.GetAtPath(src);
        var dstImp = (TextureImporter)AssetImporter.GetAtPath(dst);
        var ts = new TextureImporterSettings(); srcImp.ReadTextureSettings(ts); dstImp.SetTextureSettings(ts);
        dstImp.textureType = TextureImporterType.Sprite; dstImp.spriteImportMode = SpriteImportMode.Single;
        dstImp.SaveAndReimport();
        return dst;
    }

    public static string Main()
    {
        core = AssetDatabase.LoadAssetAtPath<Font>(CoreFont);
        pride = AssetDatabase.LoadAssetAtPath<Font>(PrideFont);
        if (core == null || pride == null) throw new System.Exception("Fonts not found");

        string normalPath = MakeBlankButton("Normal"), selPath = MakeBlankButton("Selected");

        var scene = EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Single);
        var canvas = GameObject.Find("MainMenu");
        var buttons = canvas.transform.Find("Buttons");
        foreach (var n in new[] { "Btn_Guide", "Btn_Credits" }) { var o = buttons.Find(n); if (o) Object.DestroyImmediate(o.gameObject); }
        foreach (var n in new[] { "GuideMenu", "CreditsMenu" }) { var o = canvas.transform.Find(n); if (o) Object.DestroyImmediate(o.gameObject); }

        // ---- button: copy of the settings button with the guide art ----
        var settingsBtn = buttons.Find("Btn_Settings").gameObject;
        var guideGo = Object.Instantiate(settingsBtn, buttons);
        guideGo.name = "Btn_Guide";
        guideGo.transform.SetSiblingIndex(buttons.Find("Btn_Quit").GetSiblingIndex());
        var gbtn = guideGo.GetComponent<Button>();
        var gimg = (Image)gbtn.targetGraphic;
        gimg.sprite = Sp(normalPath);
        var sel = Sp(selPath);
        var st = gbtn.spriteState; st.highlightedSprite = sel; st.selectedSprite = sel; st.pressedSprite = sel; gbtn.spriteState = st;
        var label = Rect("Label", guideGo.transform, new Vector2(380, 90), new Vector2(82, -2));
        Txt(label, "게임 방법", core, 40, Cream);

        // ---- window ----
        var root = Rect("GuideMenu", canvas.transform, Vector2.zero, Vector2.zero);
        Stretch(root);
        var cg = root.gameObject.AddComponent<CanvasGroup>();
        cg.alpha = 0f; cg.interactable = false; cg.blocksRaycasts = false;
        var veil = Rect("Veil", root, Vector2.zero, Vector2.zero); Stretch(veil);
        veil.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.78f);

        var panel = Rect("Panel", root, new Vector2(1200, 772), Vector2.zero);
        Img(panel, Sp(S + "Panel/Settings_Panel_BG.png"));
        var title = Rect("TitlePlate", panel, new Vector2(560, 106), new Vector2(0, 372));
        Img(title, Sp(S + "Panel/Settings_TitlePlate.png"));
        Txt(Rect("Title", title, new Vector2(400, 80), new Vector2(0, 2)), "게임 방법", core, 46, Cream);

        var viewport = Rect("Viewport", panel, new Vector2(1000, 470), new Vector2(0, 50));
        viewport.gameObject.AddComponent<RectMask2D>().softness = new Vector2Int(0, 30);
        var content = Rect("Content", viewport, new Vector2(1000, 0), Vector2.zero);
        content.anchorMin = content.anchorMax = new Vector2(0.5f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        var vlg = content.gameObject.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(130, 90, 24, 24);
        vlg.childAlignment = TextAnchor.UpperCenter; vlg.spacing = 10;
        vlg.childControlWidth = true; vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        Text keyLine = null;
        int i = 0;
        foreach (var (kind, text) in Lines)
        {
            var rt = Rect($"{i++:00}_{kind}", content, new Vector2(820, 40), Vector2.zero);
            switch (kind)
            {
                case 'H': Txt(rt, text, core, 38, Red, TextAnchor.MiddleLeft); break;
                case 'L': Txt(rt, text, pride, 34, Cream, TextAnchor.UpperLeft, true); break;
                case 'K': keyLine = Txt(rt, "고개 기울이기 — Q 키 (설정에서 변경)", pride, 34, Cream, TextAnchor.UpperLeft, true); break;
                case 'Q': Txt(rt, text, pride, 36, Dim, TextAnchor.MiddleCenter, true); break;
                default: var le = rt.gameObject.AddComponent<LayoutElement>(); le.minHeight = le.preferredHeight = 22; break;
            }
        }

        Txt(Rect("Hint", panel, new Vector2(800, 40), new Vector2(0, -228)),
            "마우스 휠로 넘기기", pride, 22, Dim);

        var crt = Rect("Btn_Close", panel, new Vector2(240, 83), new Vector2(0, -290));
        var cimg = Img(crt, Sp(S + "Buttons/SmallBtn_Normal.png"));
        var close = crt.gameObject.AddComponent<Button>();
        close.targetGraphic = cimg; close.transition = Selectable.Transition.SpriteSwap;
        var csel = Sp(S + "Buttons/SmallBtn_Selected.png");
        close.spriteState = new SpriteState { highlightedSprite = csel, selectedSprite = csel, pressedSprite = csel };
        Txt(Rect("Label", crt, new Vector2(220, 70), new Vector2(0, 2)), "닫기", core, 30, Cream);
        var focus = crt.gameObject.AddComponent<MenuButtonFocus>();
        var fso = new SerializedObject(focus); fso.FindProperty("selectedScale").floatValue = 1.05f; fso.ApplyModifiedPropertiesWithoutUndo();

        var block = buttons.GetComponent<CanvasGroup>() ?? buttons.gameObject.AddComponent<CanvasGroup>();
        var menuAudio = canvas.GetComponent<MainMenuAudio>();
        var gm = root.gameObject.AddComponent<GuideMenu>();
        var so = new SerializedObject(gm);
        void Set(string n, Object o) { var p = so.FindProperty(n); if (p == null) throw new System.Exception("No field " + n); p.objectReferenceValue = o; }
        Set("menuAudio", menuAudio); Set("content", content); Set("viewport", viewport);
        Set("closeButton", close); Set("blockWhileOpen", block); Set("headTiltLine", keyLine);
        so.ApplyModifiedPropertiesWithoutUndo();

        var ctrl = canvas.GetComponent<MainMenuController>();
        var cso = new SerializedObject(ctrl);
        cso.FindProperty("guideButton").objectReferenceValue = gbtn;
        cso.FindProperty("guideMenu").objectReferenceValue = gm;
        cso.ApplyModifiedPropertiesWithoutUndo();

        root.SetAsLastSibling();
        root.gameObject.SetActive(false);
        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        string order = ""; foreach (Transform c in buttons) order += c.name + " ";
        return $"saved={saved} buttons=[{order}]";
    }
}
