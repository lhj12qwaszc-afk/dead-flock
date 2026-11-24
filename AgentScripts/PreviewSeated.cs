using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Renders seated birds in the interrogation chair + a walker into PNGs (temporary scene, nothing saved).
public static class PreviewSeated
{
    public static string Run()
    {
        string outDir = System.Environment.GetEnvironmentVariable("TEMP") + "/claude/bd6a5af0ba73fd7f/f5c975c1-f393-432f-9783-70b54a813a71/scratchpad";
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        var prevActive = EditorSceneManager.GetActiveScene();
        EditorSceneManager.SetActiveScene(scene);
        // hide other loaded scenes' renderers during capture
        var hidden = new System.Collections.Generic.List<Renderer>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            if (r.gameObject.scene != scene && r.enabled) { r.enabled = false; hidden.Add(r); }
        var chairSrc = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/GameRoom/InterrogationChair.prefab");
        string[] birds = { "Pigeon", "Crow", "Owl", "Seagull" };
        for (int i = 0; i < 4; i++)
        {
            var seat = new GameObject("Seat" + i).transform; seat.position = new Vector3((i - 1.5f) * 1.1f, 0, 0);
            if (chairSrc) { var ch = (GameObject)PrefabUtility.InstantiatePrefab(chairSrc, scene); ch.transform.SetParent(seat, false); }
            var b = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Characters/Placeholder_{birds[i]}.prefab"), scene);
            b.transform.SetParent(seat, false);
            var tm = b.GetComponentInChildren<TextMesh>(); if (tm) tm.text = "A-" + (100 + i * 37);
            var w = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Corridor/Walker_{birds[i]}.prefab"), scene);
            w.transform.position = new Vector3((i - 1.5f) * 1.1f, 0, -3f);
        }
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.transform.localScale = Vector3.one * 3; SceneManager_Move(floor, scene);
        var lgo = new GameObject("key"); var l = lgo.AddComponent<Light>(); l.type = LightType.Directional; l.intensity = 1.5f; l.shadows = LightShadows.Soft;
        lgo.transform.rotation = Quaternion.Euler(40, 150, 0);
        var lgo2 = new GameObject("fill"); var l2 = lgo2.AddComponent<Light>(); l2.type = LightType.Directional; l2.intensity = 0.5f;
        lgo2.transform.rotation = Quaternion.Euler(15, -40, 0);
        var cgo = new GameObject("cam"); var cam = cgo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.55f, 0.57f); cam.fieldOfView = 35;
        foreach (var (name, pos, look, w, h) in new[] {
            ("seat_front", new Vector3(0, 1.2f, 5.2f), new Vector3(0, 0.75f, 0), 1600, 600),
            ("seat_side", new Vector3(4.5f, 1.3f, 2.2f), new Vector3(0.5f, 0.75f, 0), 1600, 600),
            ("seat_close", new Vector3(0.45f, 1.08f, 0.75f), new Vector3(0.48f, 1.02f, 0), 800, 800),
            ("shoulder", new Vector3(0.55f, 1.25f, 1.25f), new Vector3(0.55f, 1.0f, 0), 800, 600),
            ("shoulder_q", new Vector3(1.05f, 1.15f, 0.55f), new Vector3(0.82f, 0.8f, 0.1f), 800, 600),
            ("walk", new Vector3(0, 1.1f, 2.2f), new Vector3(0, 0.85f, -3f), 1600, 600) })
        {
            cgo.transform.position = pos; cgo.transform.LookAt(look);
            var rt = new RenderTexture(w, h, 24); cam.targetTexture = rt; cam.aspect = (float)w / h;
            cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            File.WriteAllBytes($"{outDir}/pv_{name}.png", tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null; Object.DestroyImmediate(rt);
        }
        foreach (var r in hidden) if (r) r.enabled = true;
        EditorSceneManager.SetActiveScene(prevActive);
        EditorSceneManager.CloseScene(scene, true);
        return "ok chair=" + (chairSrc != null);
    }
    static void SceneManager_Move(GameObject g, UnityEngine.SceneManagement.Scene s) { UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(g, s); }
}
