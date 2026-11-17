using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Fits the cropped card-style buttons (2017x418, ~4.8:1) into the main menu list.
public static class FitMenuButtons
{
    const float W = 560f, H = 116f, Spacing = -6f;

    public static string Main()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Single);
        var list = GameObject.Find("MainMenu/Buttons");
        var rt = (RectTransform)list.transform;
        rt.sizeDelta = new Vector2(W, 4 * H + 3 * Spacing);
        list.GetComponent<VerticalLayoutGroup>().spacing = Spacing;
        int n = 0;
        foreach (Transform c in list.transform)
        {
            var le = c.GetComponent<LayoutElement>();
            le.preferredWidth = W; le.preferredHeight = H;
            ((RectTransform)c).sizeDelta = new Vector2(W, H);
            n++;
        }
        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        var sp = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/MainMenu/Buttons/Btn_Start_Normal.png");
        return $"saved={saved} buttons={n} list={rt.sizeDelta} sprite={sp?.rect.size}";
    }
}
