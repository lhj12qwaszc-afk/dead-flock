using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Renders the 4 imported bird characters side by side into a PNG (temporary scene, nothing is saved).
public static class PreviewBirds
{
    public static string Run()
    {
        string outDir = System.Environment.GetEnvironmentVariable("TEMP") + "/claude/bd6a5af0ba73fd7f/f5c975c1-f393-432f-9783-70b54a813a71/scratchpad";
        var prev = EditorSceneManager.GetActiveScene().path;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        EditorSceneManager.SetActiveScene(scene);
        string[] birds = { "Pigeon", "Crow", "Owl", "Seagull" };
        for (int i = 0; i < birds.Length; i++)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Characters/Models/{birds[i]}.fbx");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, scene);
            go.transform.position = new Vector3((i - 1.5f) * 1.2f, 0, 0);
        }
        var lgo = new GameObject("key"); var l = lgo.AddComponent<Light>(); l.type = LightType.Directional; l.intensity = 1.6f;
        lgo.transform.rotation = Quaternion.Euler(35, 160, 0);
        var lgo2 = new GameObject("fill"); var l2 = lgo2.AddComponent<Light>(); l2.type = LightType.Directional; l2.intensity = 0.6f;
        lgo2.transform.rotation = Quaternion.Euler(20, -30, 0);
        var cgo = new GameObject("cam"); var cam = cgo.AddComponent<Camera>();
        cam.orthographic = true; cam.orthographicSize = 0.85f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.6f, 0.6f, 0.62f);
        string res = "";
        foreach (var (name, pos, rot) in new[] {
            ("front", new Vector3(0, 0.45f, 5f), Quaternion.Euler(0, 180, 0)),
            ("back", new Vector3(0, 0.45f, -5f), Quaternion.Euler(0, 0, 0)) })
        {
            cgo.transform.SetPositionAndRotation(pos, rot);
            var rt = new RenderTexture(1600, 560, 24); cam.targetTexture = rt; cam.aspect = 1600f / 560f; cam.orthographicSize = 0.9f;
            cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(1600, 560, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1600, 560), 0, 0); tex.Apply();
            File.WriteAllBytes($"{outDir}/unity_{name}.png", tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt);
            res += name + " ";
        }
        EditorSceneManager.CloseScene(scene, true);
        return "ok " + res;
    }
}
