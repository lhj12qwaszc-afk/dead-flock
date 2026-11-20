using System.Linq;
using DeadFlock.GameRoom;
using DeadFlock.Lobby;
using DeadFlock.Characters;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// Builds Assets/Scenes/Corridor.unity: the lobby → game room walk, seen through a CCTV camera (design 70, 71),
// standing walker versions of the placeholder birds, and points the lobby at this scene.
public static class BuildCorridor
{
    const string ScenePath = "Assets/Scenes/Corridor.unity";
    const string L = "Assets/Materials/Lobby/";
    const string PrefabDir = "Assets/Prefabs/Corridor";

    static Material M(string n) { var m = AssetDatabase.LoadAssetAtPath<Material>(L + n + ".mat"); if (!m) throw new System.Exception("missing " + n); return m; }
    static void EnsureFolder(string path)
    {
        var parts = path.Split('/'); string cur = parts[0];
        for (int i = 1; i < parts.Length; i++) { string next = cur + "/" + parts[i]; if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]); cur = next; }
    }
    static GameObject Prim(PrimitiveType t, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, Vector3 euler = default)
    {
        var go = GameObject.CreatePrimitive(t); go.name = name; Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false); go.transform.localPosition = pos; go.transform.localEulerAngles = euler; go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat; return go;
    }
    static GameObject Limb(string name, Transform parent, Vector3 a, Vector3 b, float r, Material mat)
    {
        var go = Prim(PrimitiveType.Capsule, name, parent, (a + b) * 0.5f, Vector3.one, mat);
        var d = b - a; go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
        go.transform.localScale = new Vector3(r * 2, (d.magnitude + r * 2) * 0.5f, r * 2); return go;
    }

    // Seated placeholder bird → standing walker (keeps head, torso, patch; new legs and hanging arms).
    static GameObject MakeWalker(string bird)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Characters/Placeholder_{bird}.prefab");
        var go = (GameObject)Object.Instantiate(src); go.name = "Walker_" + bird;
        var suit = go.transform.Find("Torso/Body").GetComponent<Renderer>().sharedMaterial;
        var suitDark = go.transform.Find("Torso/Belt").GetComponent<Renderer>().sharedMaterial;
        var feet = go.transform.Find("AnkleL").GetComponent<Renderer>().sharedMaterial;
        var glove = go.transform.Find("Torso/Glove").GetComponent<Renderer>().sharedMaterial;
        foreach (var idle in go.GetComponents<PlaceholderIdle>()) Object.DestroyImmediate(idle);
        foreach (Transform c in go.transform.Cast<Transform>().ToArray()) if (c.name != "Torso") Object.DestroyImmediate(c.gameObject);
        var torso = go.transform.Find("Torso");
        foreach (Transform c in torso.Cast<Transform>().ToArray())
            if (c.name == "UpperArm" || c.name == "ForeArm" || c.name == "Sleeve" || c.name == "Glove") Object.DestroyImmediate(c.gameObject);
        torso.localPosition = new Vector3(0, 0.28f, 0);
        for (int s = -1; s <= 1; s += 2)
        {
            var sh = new Vector3(s * 0.21f, 1.06f, -0.06f); var hand = new Vector3(s * 0.25f, 0.68f, -0.03f);
            Limb("ArmHang", torso, sh, hand, 0.055f, suit);
            Prim(PrimitiveType.Sphere, "Glove", torso, hand + new Vector3(0, -0.05f, 0), new Vector3(0.08f, 0.1f, 0.07f), glove);
        }
        Transform Leg(string n, float x)
        {
            var pivot = new GameObject(n).transform; pivot.SetParent(go.transform, false); pivot.localPosition = new Vector3(x, 0.86f, -0.06f);
            Limb("Leg", pivot, Vector3.zero, new Vector3(0, -0.72f, 0), 0.075f, suit);
            Prim(PrimitiveType.Cylinder, "Cuff", pivot, new Vector3(0, -0.72f, 0), new Vector3(0.17f, 0.03f, 0.17f), suitDark);
            Limb("Ankle", pivot, new Vector3(0, -0.74f, 0), new Vector3(0, -0.82f, 0.02f), 0.025f, feet);
            for (int t = -1; t <= 1; t++) Limb("Toe", pivot, new Vector3(0, -0.84f, 0.02f), new Vector3(t * 0.05f, -0.845f, 0.14f), 0.016f, feet);
            return pivot;
        }
        var legL = Leg("LegL", -0.1f); var legR = Leg("LegR", 0.1f);
        var w = go.AddComponent<CorridorWalker>();
        var so = new SerializedObject(w);
        so.FindProperty("legL").objectReferenceValue = legL; so.FindProperty("legR").objectReferenceValue = legR; so.FindProperty("body").objectReferenceValue = torso;
        so.ApplyModifiedPropertiesWithoutUndo();
        var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabDir}/Walker_{bird}.prefab");
        Object.DestroyImmediate(go);
        return prefab;
    }

    static VolumeProfile CctvProfile()
    {
        const string p = "Assets/Settings/CctvVolumeProfile.asset";
        AssetDatabase.DeleteAsset(p);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, p);
        T Add<T>() where T : VolumeComponent { var c = profile.Add<T>(true); c.name = typeof(T).Name; AssetDatabase.AddObjectToAsset(c, profile); return c; }
        Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
        var ca = Add<ColorAdjustments>(); ca.saturation.Override(-88f); ca.contrast.Override(28f); ca.postExposure.Override(0.9f); ca.colorFilter.Override(new Color(0.85f, 1f, 0.92f));
        var fg = Add<FilmGrain>(); fg.type.Override(FilmGrainLookup.Large02); fg.intensity.Override(0.55f); fg.response.Override(0.6f);
        var vg = Add<Vignette>(); vg.intensity.Override(0.5f); vg.smoothness.Override(0.4f);
        Add<ChromaticAberration>().intensity.Override(0.45f);
        Add<LensDistortion>().intensity.Override(-0.18f);
        var bl = Add<Bloom>(); bl.intensity.Override(1.2f); bl.threshold.Override(0.85f);
        EditorUtility.SetDirty(profile); AssetDatabase.SaveAssets(); return profile;
    }

    public static string Main()
    {
        EnsureFolder(PrefabDir);
        var walkers = new[] { "Pigeon", "Crow", "Owl", "Seagull" }.Select(MakeWalker).ToArray();
        var concrete = M("M_Concrete"); var wall = M("M_Wall"); var ceiling = M("M_Ceiling"); var dark = M("M_SteelDark"); var rust = M("M_SteelRust");
        var door = M("M_Door"); var bulb = M("M_LampBulb"); var puddle = M("M_Puddle"); var recess = M("M_Recess");
        var core = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/VITRO_Font_TTF/VITRO CORE TTF.ttf");
        var pride = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/VITRO_Font_TTF/VITRO PRIDE TTF.ttf");

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Corridor: 2.2 wide, 2.6 high, from z=-2 to z=14
        var c = new GameObject("Corridor").transform;
        Prim(PrimitiveType.Cube, "Floor", c, new Vector3(0, -0.05f, 6), new Vector3(2.2f, 0.1f, 16), concrete);
        Prim(PrimitiveType.Cube, "Ceiling", c, new Vector3(0, 2.65f, 6), new Vector3(2.2f, 0.1f, 16), ceiling);
        Prim(PrimitiveType.Cube, "Wall_L", c, new Vector3(-1.15f, 1.3f, 6), new Vector3(0.1f, 2.6f, 16), wall);
        Prim(PrimitiveType.Cube, "Wall_R", c, new Vector3(1.15f, 1.3f, 6), new Vector3(0.1f, 2.6f, 16), wall);
        Prim(PrimitiveType.Cube, "Back", c, new Vector3(0, 1.3f, -2.05f), new Vector3(2.2f, 2.6f, 0.1f), wall);
        Prim(PrimitiveType.Cube, "End", c, new Vector3(0, 1.3f, 14.05f), new Vector3(2.2f, 2.6f, 0.1f), wall);
        // doors: lobby (behind) and interrogation room (ahead)
        Prim(PrimitiveType.Cube, "LobbyDoorway", c, new Vector3(0, 1.05f, -1.98f), new Vector3(1.1f, 2.1f, 0.02f), recess);
        Prim(PrimitiveType.Cube, "RoomDoor", c, new Vector3(0, 1.05f, 13.97f), new Vector3(1.1f, 2.1f, 0.06f), door);
        Prim(PrimitiveType.Cube, "RoomDoorFrame", c, new Vector3(0, 2.15f, 13.95f), new Vector3(1.3f, 0.1f, 0.08f), dark);
        // pipes, side doors, puddles
        Prim(PrimitiveType.Cylinder, "Pipe", c, new Vector3(-1.02f, 2.4f, 6), new Vector3(0.12f, 8, 0.12f), rust, new Vector3(90, 0, 0));
        Prim(PrimitiveType.Cylinder, "Pipe2", c, new Vector3(-0.98f, 2.2f, 6), new Vector3(0.07f, 8, 0.07f), dark, new Vector3(90, 0, 0));
        for (int i = 0; i < 3; i++) Prim(PrimitiveType.Cube, "CellDoor", c, new Vector3(1.09f, 1.0f, 2.5f + i * 3.5f), new Vector3(0.04f, 2.0f, 0.9f), door);
        Prim(PrimitiveType.Quad, "Puddle", c, new Vector3(0.3f, 0.004f, 5.2f), new Vector3(0.9f, 0.6f, 1), puddle, new Vector3(90, 20, 0));
        // fluorescent tubes (one flickers)
        for (int i = 0; i < 4; i++)
        {
            float z = 1f + i * 3.2f;
            var tube = Prim(PrimitiveType.Cube, "Tube" + i, c, new Vector3(0, 2.58f, z), new Vector3(0.12f, 0.04f, 1.1f), bulb);
            var l = new GameObject("TubeLight" + i).AddComponent<Light>(); l.transform.SetParent(c, false); l.transform.localPosition = new Vector3(0, 2.4f, z);
            l.type = LightType.Point; l.range = 4.5f; l.intensity = i == 2 ? 1.8f : 2.6f; l.color = new Color(0.85f, 0.95f, 1f); l.shadows = i == 1 ? LightShadows.Soft : LightShadows.None;
            if (i == 2)
            {
                var fl = tube.AddComponent<CeilingLampFlicker>(); var so = new SerializedObject(fl);
                so.FindProperty("lamp").objectReferenceValue = l; so.FindProperty("bulb").objectReferenceValue = tube.GetComponent<Renderer>();
                so.FindProperty("dropoutChance").floatValue = 0.35f; so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
        RenderSettings.skybox = null; RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.08f, 0.09f, 0.1f);
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = 0.06f; RenderSettings.fogColor = new Color(0.01f, 0.012f, 0.012f);

        var spawn = new GameObject("Spawn").transform; spawn.position = new Vector3(0, 0, 0.2f); spawn.rotation = Quaternion.identity;

        // CCTV camera high in the far corner, looking back down the corridor at the approaching players
        var camGo = new GameObject("Main Camera"); camGo.tag = "MainCamera";
        camGo.transform.position = new Vector3(0.75f, 2.35f, 12.6f); camGo.transform.LookAt(new Vector3(-0.05f, 0.95f, 6.5f));
        var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 58f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; cam.nearClipPlane = 0.05f;
        camGo.AddComponent<AudioListener>();
        var cd = camGo.AddComponent<UniversalAdditionalCameraData>(); cd.renderPostProcessing = true;
        camGo.AddComponent<CameraDrift>();
        var vol = new GameObject("Global Volume").AddComponent<Volume>(); vol.isGlobal = true; vol.sharedProfile = CctvProfile();

        var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>("Assets/Audio/DeadFlockMixer.mixer");
        var tone = new GameObject("RoomTone").AddComponent<RoomTone>();
        var tso = new SerializedObject(tone); tso.FindProperty("output").objectReferenceValue = mixer.FindMatchingGroups("Master/SFX")[0]; tso.ApplyModifiedPropertiesWithoutUndo();

        // CCTV overlay
        var cgo = new GameObject("CctvUI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        cgo.layer = LayerMask.NameToLayer("UI"); cgo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var sc = cgo.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 0.5f;
        RectTransform R(string n, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var g = new GameObject(n, typeof(RectTransform)); g.layer = cgo.layer; var rt = (RectTransform)g.transform; rt.SetParent(cgo.transform, false);
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = anchor; rt.anchoredPosition = pos; rt.sizeDelta = size; return rt;
        }
        Text T(RectTransform rt, string s, Font f, int size, TextAnchor a)
        {
            var t = rt.gameObject.AddComponent<Text>(); t.font = f; t.text = s; t.fontSize = size; t.alignment = a; t.color = new Color(0.92f, 0.95f, 0.92f, 0.9f);
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.raycastTarget = false; return t;
        }
        var noiseRt = R("Noise", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero); noiseRt.anchorMin = Vector2.zero; noiseRt.anchorMax = Vector2.one; noiseRt.offsetMin = noiseRt.offsetMax = Vector2.zero;
        var noise = noiseRt.gameObject.AddComponent<RawImage>(); noise.raycastTarget = false;
        T(R("Cam", new Vector2(0, 1), new Vector2(60, -50), new Vector2(700, 50)), "CAM 02   복도 B-2", pride, 34, TextAnchor.UpperLeft);
        var time = T(R("Time", new Vector2(0, 0), new Vector2(60, 50), new Vector2(700, 50)), "", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"), 34, TextAnchor.LowerLeft);
        var dot = R("RecDot", new Vector2(1, 1), new Vector2(-170, -58), new Vector2(24, 24)).gameObject.AddComponent<Image>(); dot.color = new Color(0.95f, 0.1f, 0.08f);
        T(R("Rec", new Vector2(1, 1), new Vector2(-60, -48), new Vector2(110, 50)), "REC", core, 34, TextAnchor.UpperRight);
        // corner brackets
        foreach (var (anc, px, py) in new[] { (new Vector2(0, 1), 1, -1), (new Vector2(1, 1), -1, -1), (new Vector2(0, 0), 1, 1), (new Vector2(1, 0), -1, 1) })
        {
            R("BrH", anc, new Vector2(px * 30, py * 30), new Vector2(70, 4)).gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.6f);
            R("BrV", anc, new Vector2(px * 30, py * 30), new Vector2(4, 70)).gameObject.AddComponent<Image>().color = new Color(1, 1, 1, 0.6f);
        }
        var fadeRt = R("Fade", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero); fadeRt.anchorMin = Vector2.zero; fadeRt.anchorMax = Vector2.one; fadeRt.offsetMin = fadeRt.offsetMax = Vector2.zero;
        fadeRt.gameObject.AddComponent<Image>(); var fade = fadeRt.gameObject.AddComponent<ScreenFade>();

        var ctrl = new GameObject("Corridor Controller").AddComponent<CorridorController>();
        var cso = new SerializedObject(ctrl);
        var wp = cso.FindProperty("walkerPrefabs"); wp.arraySize = walkers.Length; for (int i = 0; i < walkers.Length; i++) wp.GetArrayElementAtIndex(i).objectReferenceValue = walkers[i];
        cso.FindProperty("spawn").objectReferenceValue = spawn; cso.FindProperty("fade").objectReferenceValue = fade;
        cso.FindProperty("timeText").objectReferenceValue = time; cso.FindProperty("recDot").objectReferenceValue = dot; cso.FindProperty("noise").objectReferenceValue = noise;
        cso.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, ScenePath);
        var list = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
        list.Insert(list.FindIndex(s => s.path == "Assets/Scenes/GameRoom.unity"), new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();

        // Lobby → Corridor (instead of straight to the game room)
        var lobby = EditorSceneManager.OpenScene("Assets/Scenes/Lobby.unity", OpenSceneMode.Single);
        var lc = Object.FindAnyObjectByType<LobbyController>();
        var lso = new SerializedObject(lc); lso.FindProperty("gameRoomScene").stringValue = "Corridor"; lso.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.MarkSceneDirty(lobby); EditorSceneManager.SaveScene(lobby);
        return "build=" + string.Join(",", EditorBuildSettings.scenes.Select(s => System.IO.Path.GetFileNameWithoutExtension(s.path)));
    }
}
