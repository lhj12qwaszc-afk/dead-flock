using DeadFlock.GameRoom;
using DeadFlock.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// 메인 메뉴의 설정 창을 프리팹으로 떼어 내고(Assets/Prefabs/UI/SettingsMenu.prefab, 메인 메뉴 장면은 그대로),
// 게임 방 장면에 Esc 일시 메뉴(PauseMenu)를 붙인다.
public static class AddPauseMenu
{
    public static string Run()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Prefabs/UI")) AssetDatabase.CreateFolder("Assets/Prefabs", "UI");
        EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity");
        var sm = Object.FindAnyObjectByType<SettingsMenu>(FindObjectsInactive.Include);
        if (!sm) return "no SettingsMenu in MainMenu";
        var prefab = PrefabUtility.SaveAsPrefabAsset(sm.gameObject, "Assets/Prefabs/UI/SettingsMenu.prefab");

        var sc = EditorSceneManager.OpenScene("Assets/Scenes/GameRoom.unity");
        var old = GameObject.Find("PauseMenu"); if (old) Object.DestroyImmediate(old);
        var go = new GameObject("PauseMenu");
        var pm = go.AddComponent<PauseMenu>();
        var so = new SerializedObject(pm);
        so.FindProperty("settingsPrefab").objectReferenceValue = prefab.GetComponent<SettingsMenu>();
        so.FindProperty("font").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/VITRO_Font_TTF/VITRO CORE TTF.ttf");
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(sc);
        EditorSceneManager.SaveScene(sc);
        return "ok prefab=" + AssetDatabase.GetAssetPath(prefab);
    }
}
