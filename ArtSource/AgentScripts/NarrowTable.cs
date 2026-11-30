using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Narrows the game room table (diameter -> 1.3 m) and brings the seats in (radius -> 1.05 m) in the saved scene.
public static class NarrowTable
{
    public static string Run()
    {
        var s = EditorSceneManager.OpenScene("Assets/Scenes/GameRoom.unity");
        string r = "";
        var table = GameObject.Find("Table");
        if (table)
        {
            foreach (Transform c in table.transform)
            {
                if (c.name == "Top") c.localScale = new Vector3(1.3f, c.localScale.y, 1.3f);
                else if (c.name == "Rim") c.localScale = new Vector3(1.35f, c.localScale.y, 1.35f);
                else if (c.name == "TableStain") { c.localPosition = new Vector3(0.24f, c.localPosition.y, -0.17f); c.localScale = new Vector3(0.3f, 0.26f, 1f); }
            }
            r += "table ok; ";
        }
        foreach (var gc in Object.FindObjectsByType<DeadFlock.GameRoom.GameRoomController>(FindObjectsSortMode.None))
        {
            var so = new SerializedObject(gc); var p = so.FindProperty("seatRadius");
            r += "seatRadius " + p.floatValue + "->1.05; "; p.floatValue = 1.05f; so.ApplyModifiedProperties();
        }
        EditorSceneManager.MarkSceneDirty(s); EditorSceneManager.SaveScene(s);
        return r;
    }
}
