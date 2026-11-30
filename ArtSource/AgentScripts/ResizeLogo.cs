using UnityEditor.SceneManagement;
using UnityEngine;

public static class ResizeLogo
{
    public static string Main()
    {
        var s = EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Single);
        var rt = (RectTransform)GameObject.Find("MainMenu/Logo").transform;
        rt.anchoredPosition = new Vector2(0, -15);
        rt.sizeDelta = new Vector2(1050, 350);
        EditorSceneManager.MarkSceneDirty(s);
        return $"saved={EditorSceneManager.SaveScene(s)} size={rt.sizeDelta}";
    }
}
