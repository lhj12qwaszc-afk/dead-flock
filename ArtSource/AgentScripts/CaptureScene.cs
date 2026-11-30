using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Opens a scene additively, renders its main camera into a PNG, closes it again (nothing saved).
public static class CaptureScene
{
    public static string Lobby() => Shot("Assets/Scenes/Lobby.unity", "scene_lobby");

    static string Shot(string path, string name)
    {
        string outDir = System.Environment.GetEnvironmentVariable("TEMP") + "/claude/bd6a5af0ba73fd7f/f5c975c1-f393-432f-9783-70b54a813a71/scratchpad";
        var prev = EditorSceneManager.GetActiveScene();
        var s = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        var others = new System.Collections.Generic.List<Renderer>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            if (r.gameObject.scene != s && r.enabled) { r.enabled = false; others.Add(r); }
        var cam = s.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Camera>(true)).OrderByDescending(c => c.CompareTag("MainCamera")).FirstOrDefault();
        string info = "";
        foreach (var tm in s.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<TextMesh>(true))) if (tm.name == "Number") info += tm.text + " ";
        var birds = s.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Animator>(true)).Count();
        if (cam)
        {
            int w = 1600, h = 900;
            var rt = new RenderTexture(w, h, 24); var old = cam.targetTexture; cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            File.WriteAllBytes($"{outDir}/{name}.png", tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = old; Object.DestroyImmediate(rt);
        }
        foreach (var r in others) if (r) r.enabled = true;
        EditorSceneManager.SetActiveScene(prev);
        EditorSceneManager.CloseScene(s, true);
        return $"cam={(cam ? cam.name : "none")} animators={birds} numbers={info}";
    }
}
