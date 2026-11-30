using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// 11/30: 게임 방법 화면 글자를 새 카드 규칙(5장, 회복 카드, 남은 카드 공개)에 맞게 고친다.
// 화면 전체를 다시 만들지 않고, 있는 글자 줄만 바꾸거나 바로 아래에 같은 모양의 줄을 복사해 넣는다.
public static class PatchGuideCards
{
    public static string Run()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity");
        var texts = Resources.FindObjectsOfTypeAll<Text>().Where(t => t.gameObject.scene == scene).ToList();
        string r = "";
        Text Find(string s) => texts.FirstOrDefault(t => t.text.Contains(s));

        var a = Find("카드 3장이"); if (a) { a.text = a.text.Replace("카드 3장이", "카드 5장이"); r += "1번 줄; "; }
        var b = Find("세 장의 정체"); if (b) { b.text = b.text.Replace("세 장의 정체", "다섯 장의 정체"); r += "2번 줄; "; }
        if (!Find("남은 카드도 모두 공개")) { var c = Find("5.  지목된"); if (c) { AddAfter(c, "6.  결과가 나오면 남은 카드도 모두 공개됩니다."); r += "6번 줄 추가; "; } }
        if (!Find("회복 카드")) { var d = Find("특수 카드 — "); if (d) { AddAfter(d, "회복 카드 — 체력 1칸을 되찾습니다 (최대 5칸)."); r += "회복 줄 추가; "; } }
        var lg = a ? a.transform.parent.GetComponent<LayoutGroup>() : null;
        r += "layout=" + (lg ? lg.GetType().Name : "none");
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        return r;
    }

    static void AddAfter(Text src, string text)
    {
        var go = Object.Instantiate(src.gameObject, src.transform.parent);
        go.name = src.gameObject.name;
        go.transform.SetSiblingIndex(src.transform.GetSiblingIndex() + 1);
        go.GetComponent<Text>().text = text;
    }
}
