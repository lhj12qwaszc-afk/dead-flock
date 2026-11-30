using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using DeadFlock.UI;

// 11/30: 게임에서 쓰지 않는 '고개 기울이기 키(Q)'를 설정 화면과 게임 방법 화면에서 숨긴다.
// 설정 창: 키 바꾸기 버튼이 들어 있는 줄 전체를 끔 / 게임 방법: "고개 기울이기 — Q 키" 줄을 끔.
// MainMenu 장면과 게임 방 일시 메뉴가 쓰는 SettingsMenu 프리팹 둘 다.
public static class RemoveHeadTilt
{
    public static string Run()
    {
        string r = "";
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity");
        foreach (var root in scene.GetRootGameObjects()) r += Hide(root);
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);

        const string pf = "Assets/Prefabs/UI/SettingsMenu.prefab";
        var p = PrefabUtility.LoadPrefabContents(pf);
        r += "| prefab: " + Hide(p);
        PrefabUtility.SaveAsPrefabAsset(p, pf); PrefabUtility.UnloadPrefabContents(p);
        return r;
    }

    static string Hide(GameObject root)
    {
        string r = "";
        foreach (var sm in root.GetComponentsInChildren<SettingsMenu>(true))
        {
            var so = new SerializedObject(sm);
            var btn = so.FindProperty("headTiltButton").objectReferenceValue as Button;
            if (btn)
            {
                // 버튼이 들어 있는 줄(설정 창 바로 아래 자식까지 올라감)
                var row = btn.transform;
                while (row.parent && row.parent.GetComponent<LayoutGroup>() == null && row.parent != sm.transform) row = row.parent;
                // 같은 줄에 있는 "고개 기울이기" 글자도 같이
                foreach (var t in row.parent.GetComponentsInChildren<Text>(true))
                    if (t.text.Contains("고개 기울이기") || t.text.StartsWith("누른 뒤 원하는 키를 입력")) { t.gameObject.SetActive(false); r += "label:" + t.name + " "; }
                // 다른 버튼까지 들어 있는 큰 묶음이면 줄 대신 버튼만 끔 (설정 창 전체를 끄지 않도록)
                if (row.GetComponentsInChildren<Selectable>(true).Any(s => s != btn)) { btn.gameObject.SetActive(false); r += "btn-only:" + btn.name + " (" + row.name + ") "; }
                else { row.gameObject.SetActive(false); r += "row:" + row.name + " "; }
            }
        }
        foreach (var t in root.GetComponentsInChildren<Text>(true))
            if (t.text.StartsWith("고개 기울이기 —")) { t.gameObject.SetActive(false); r += "guide:" + t.name + " "; }
        return r;
    }
}
