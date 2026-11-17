using System.Linq;
using DeadFlock.Lobby;
using DeadFlock.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.InputSystem.UI;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// Builds Assets/Scenes/Lobby.unity: a closed interrogation room with a round steel table
// (fine mesh cage base), four bolted steel chairs, ceiling lamp + red warning light,
// fixed diagonal camera, post FX and the ready / leave UI. Placeholder geometry until real models exist.
public static class BuildLobby
{
    const string ScenePath = "Assets/Scenes/Lobby.unity";
    const string MatDir = "Assets/Materials/Lobby";
    const string TexDir = "Assets/Textures/Lobby";

    static Shader lit;
    static Texture2D grime, mesh;

    // ---------- textures / materials ----------

    static void EnsureFolder(string path)
    {
        var parts = path.Split('/');
        string cur = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = cur + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
            cur = next;
        }
    }

    static Texture2D SaveTex(string name, Texture2D tex, bool alpha)
    {
        string p = $"{TexDir}/{name}.png";
        System.IO.File.WriteAllBytes(p, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(p);
        var imp = (TextureImporter)AssetImporter.GetAtPath(p);
        imp.alphaIsTransparency = alpha;
        imp.wrapMode = TextureWrapMode.Repeat;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
    }

    // Grey grime: layered noise + faint scratches, used (tinted) on most surfaces.
    static Texture2D MakeGrime()
    {
        const int N = 512;
        var t = new Texture2D(N, N, TextureFormat.RGBA32, true);
        var rng = new System.Random(3);
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = x / (float)N, v = y / (float)N;
                float n = 0f, amp = 0.5f, f = 4f;
                for (int o = 0; o < 5; o++) { n += amp * TileNoise(u * f, v * f, f); amp *= 0.5f; f *= 2f; }
                float g = Mathf.Lerp(0.62f, 1f, n);
                px[y * N + x] = new Color(g, g, g, 1f);
            }
        for (int s = 0; s < 140; s++) // scratches
        {
            float x0 = rng.Next(N), y0 = rng.Next(N), ang = (float)rng.NextDouble() * Mathf.PI;
            int len = rng.Next(20, 90);
            float shade = (float)rng.NextDouble() < 0.5 ? 1.12f : 0.8f;
            for (int i = 0; i < len; i++)
            {
                int xi = ((int)(x0 + Mathf.Cos(ang) * i) % N + N) % N, yi = ((int)(y0 + Mathf.Sin(ang) * i) % N + N) % N;
                var c = px[yi * N + xi]; px[yi * N + xi] = new Color(c.r * shade, c.g * shade, c.b * shade, 1f);
            }
        }
        t.SetPixels(px); t.Apply();
        return SaveTex("Tex_Grime", t, false);
    }

    static float TileNoise(float x, float y, float period)
    {
        // Seamless value noise: blend 4 Perlin samples so the texture tiles.
        float fx = x / period, fy = y / period;
        float a = Mathf.PerlinNoise(x, y), b = Mathf.PerlinNoise(x - period, y);
        float c = Mathf.PerlinNoise(x, y - period), d = Mathf.PerlinNoise(x - period, y - period);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    // Fine wire mesh: thin opaque lines, transparent holes (alpha clipped).
    static Texture2D MakeMesh()
    {
        const int N = 128, cell = 8;
        var t = new Texture2D(N, N, TextureFormat.RGBA32, true);
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                bool wire = (x % cell) < 2 || (y % cell) < 2;
                px[y * N + x] = wire ? new Color(0.8f, 0.8f, 0.8f, 1f) : new Color(0, 0, 0, 0);
            }
        t.SetPixels(px); t.Apply();
        return SaveTex("Tex_WireMesh", t, true);
    }

    static Material Mat(string name, Color color, float metallic, float smooth, Texture2D tex = null, float tiling = 1f)
    {
        string p = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (m == null) { m = new Material(lit); AssetDatabase.CreateAsset(m, p); }
        m.shader = lit;
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smooth);
        m.SetTexture("_BaseMap", tex);
        m.SetTextureScale("_BaseMap", new Vector2(tiling, tiling));
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Emissive(string name, Color baseColor, Color emission)
    {
        var m = Mat(name, baseColor, 0f, 0.6f);
        m.EnableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        m.SetColor("_EmissionColor", emission);
        return m;
    }

    static Material Cutout(string name, Color color, Texture2D tex, float tiling)
    {
        var m = Mat(name, color, 0.4f, 0.35f, tex, tiling);
        m.SetFloat("_AlphaClip", 1f);
        m.SetFloat("_Cutoff", 0.5f);
        m.EnableKeyword("_ALPHATEST_ON");
        m.SetFloat("_Cull", 0f); // both sides
        m.renderQueue = (int)RenderQueue.AlphaTest;
        return m;
    }

    // ---------- geometry helpers ----------

    static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, Vector3 euler = default)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localEulerAngles = euler;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    static Transform Group(string name, Transform parent = null)
    {
        var go = new GameObject(name);
        if (parent) go.transform.SetParent(parent, false);
        return go.transform;
    }

    // ---------- build ----------

    public static string Main()
    {
        lit = Shader.Find("Universal Render Pipeline/Lit");
        EnsureFolder(MatDir); EnsureFolder(TexDir);
        grime = MakeGrime();
        mesh = MakeMesh();

        var concrete = Mat("M_Concrete", new Color(0.38f, 0.39f, 0.41f), 0f, 0.25f, grime, 3f);
        var wallMat = Mat("M_Wall", new Color(0.33f, 0.36f, 0.39f), 0.1f, 0.2f, grime, 2f);
        var ceilingMat = Mat("M_Ceiling", new Color(0.09f, 0.09f, 0.1f), 0f, 0.1f, grime, 2f);
        var steel = Mat("M_SteelWorn", new Color(0.42f, 0.43f, 0.45f), 0.4f, 0.38f, grime, 1f);
        var steelDark = Mat("M_SteelDark", new Color(0.2f, 0.2f, 0.21f), 0.45f, 0.32f, grime, 1f);
        var rust = Mat("M_SteelRust", new Color(0.36f, 0.26f, 0.2f), 0.3f, 0.25f, grime, 1f);
        var cushion = Mat("M_CushionBrown", new Color(0.24f, 0.15f, 0.1f), 0f, 0.12f, grime, 1.5f);
        var cage = Cutout("M_WireMesh", new Color(0.55f, 0.56f, 0.58f), mesh, 10f);
        var shadowCore = Mat("M_CageCore", new Color(0.07f, 0.07f, 0.075f), 0f, 0.1f);
        var doorMat = Mat("M_Door", new Color(0.24f, 0.25f, 0.26f), 0.4f, 0.3f, grime, 1f);
        var lampBulb = Emissive("M_LampBulb", new Color(0.9f, 0.93f, 1f), new Color(0.85f, 0.9f, 1f) * 4f);
        var redBulb = Emissive("M_WarningBulb", new Color(0.25f, 0.03f, 0.02f), new Color(1f, 0.08f, 0.04f) * 0.05f);
        AssetDatabase.SaveAssets();

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Room 10 x 10 x 3.2
        var room = Group("Room");
        Prim(PrimitiveType.Cube, "Floor", room, new Vector3(0, -0.05f, 0), new Vector3(10, 0.1f, 10), concrete);
        Prim(PrimitiveType.Cube, "Ceiling", room, new Vector3(0, 3.25f, 0), new Vector3(10, 0.1f, 10), ceilingMat);
        Prim(PrimitiveType.Cube, "Wall_N", room, new Vector3(0, 1.6f, 5f), new Vector3(10, 3.2f, 0.2f), wallMat);
        Prim(PrimitiveType.Cube, "Wall_S", room, new Vector3(0, 1.6f, -5f), new Vector3(10, 3.2f, 0.2f), wallMat);
        Prim(PrimitiveType.Cube, "Wall_E", room, new Vector3(5f, 1.6f, 0), new Vector3(0.2f, 3.2f, 10), wallMat);
        Prim(PrimitiveType.Cube, "Wall_W", room, new Vector3(-5f, 1.6f, 0), new Vector3(0.2f, 3.2f, 10), wallMat);
        // Skirting, pipes, vent, door for a bit of detail.
        Prim(PrimitiveType.Cube, "Skirting_N", room, new Vector3(0, 0.1f, 4.88f), new Vector3(10, 0.2f, 0.06f), steelDark);
        Prim(PrimitiveType.Cube, "Skirting_W", room, new Vector3(-4.88f, 0.1f, 0), new Vector3(0.06f, 0.2f, 10), steelDark);
        Prim(PrimitiveType.Cylinder, "Pipe_N1", room, new Vector3(0, 2.95f, 4.78f), new Vector3(0.16f, 5f, 0.16f), rust, new Vector3(0, 0, 90));
        Prim(PrimitiveType.Cylinder, "Pipe_N2", room, new Vector3(0, 2.72f, 4.82f), new Vector3(0.09f, 5f, 0.09f), steelDark, new Vector3(0, 0, 90));
        Prim(PrimitiveType.Cylinder, "Pipe_W1", room, new Vector3(-4.78f, 2.95f, 0), new Vector3(0.16f, 5f, 0.16f), rust, new Vector3(90, 0, 0));
        Prim(PrimitiveType.Cylinder, "Pipe_Drop", room, new Vector3(-3.2f, 1.5f, 4.8f), new Vector3(0.1f, 1.5f, 0.1f), steelDark);
        Prim(PrimitiveType.Cube, "Vent", room, new Vector3(-1.8f, 2.4f, 4.89f), new Vector3(0.8f, 0.5f, 0.04f), steelDark);
        for (int i = 0; i < 6; i++)
            Prim(PrimitiveType.Cube, "VentSlat" + i, room, new Vector3(-1.8f, 2.22f + i * 0.07f, 4.86f), new Vector3(0.74f, 0.015f, 0.03f), steel);
        var door = Group("Door", room);
        Prim(PrimitiveType.Cube, "DoorFrame", door, new Vector3(-4.89f, 1.15f, -1.8f), new Vector3(0.06f, 2.3f, 1.4f), steelDark);
        Prim(PrimitiveType.Cube, "DoorPanel", door, new Vector3(-4.85f, 1.1f, -1.8f), new Vector3(0.08f, 2.15f, 1.2f), doorMat);
        Prim(PrimitiveType.Cube, "DoorWindow", door, new Vector3(-4.8f, 1.65f, -1.8f), new Vector3(0.02f, 0.3f, 0.45f), shadowCore);
        Prim(PrimitiveType.Cube, "DoorHandle", door, new Vector3(-4.79f, 1.05f, -2.25f), new Vector3(0.05f, 0.04f, 0.18f), steel);

        // Round steel table with a fine-mesh cage underneath.
        var table = Group("Table");
        Prim(PrimitiveType.Cylinder, "Top", table, new Vector3(0, 0.79f, 0), new Vector3(2.2f, 0.035f, 2.2f), steel);
        Prim(PrimitiveType.Cylinder, "Rim", table, new Vector3(0, 0.75f, 0), new Vector3(2.26f, 0.025f, 2.26f), steelDark);
        Prim(PrimitiveType.Cylinder, "Cage", table, new Vector3(0, 0.39f, 0), new Vector3(1.5f, 0.34f, 1.5f), cage);
        Prim(PrimitiveType.Cylinder, "CageCore", table, new Vector3(0, 0.39f, 0), new Vector3(1.38f, 0.33f, 1.38f), shadowCore);
        Prim(PrimitiveType.Cylinder, "BandTop", table, new Vector3(0, 0.72f, 0), new Vector3(1.54f, 0.02f, 1.54f), steelDark);
        Prim(PrimitiveType.Cylinder, "BandMid", table, new Vector3(0, 0.4f, 0), new Vector3(1.53f, 0.012f, 1.53f), steelDark);
        Prim(PrimitiveType.Cylinder, "BandBottom", table, new Vector3(0, 0.06f, 0), new Vector3(1.56f, 0.03f, 1.56f), steelDark);
        Prim(PrimitiveType.Cylinder, "BasePlate", table, new Vector3(0, 0.01f, 0), new Vector3(1.75f, 0.01f, 1.75f), rust);
        for (int i = 0; i < 8; i++) // vertical posts around the cage
        {
            float a = i * Mathf.PI * 2f / 8f;
            Prim(PrimitiveType.Cylinder, "Post" + i, table, new Vector3(Mathf.Sin(a) * 0.75f, 0.39f, Mathf.Cos(a) * 0.75f), new Vector3(0.04f, 0.34f, 0.04f), steelDark);
        }

        // Four bolted steel chairs with armrests and a thin worn brown cushion, all facing the table.
        var chairs = Group("Chairs");
        for (int i = 0; i < 4; i++)
        {
            float a = i * Mathf.PI / 2f;
            var pos = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 1.65f;
            var chair = Group("Chair_" + (i + 1), chairs);
            chair.localPosition = pos;
            chair.localRotation = Quaternion.LookRotation(-pos.normalized);
            BuildChair(chair, steel, steelDark, rust, cushion);
        }

        // Ceiling lamp (main light) — flickers now and then.
        var lampRoot = Group("CeilingLamp");
        Prim(PrimitiveType.Cylinder, "Cable", lampRoot, new Vector3(0, 3.12f, 0), new Vector3(0.025f, 0.08f, 0.025f), steelDark);
        Prim(PrimitiveType.Cylinder, "Shade", lampRoot, new Vector3(0, 2.98f, 0), new Vector3(0.75f, 0.07f, 0.75f), steelDark);
        var bulb = Prim(PrimitiveType.Cylinder, "Bulb", lampRoot, new Vector3(0, 2.905f, 0), new Vector3(0.58f, 0.005f, 0.58f), lampBulb);
        var spotGo = new GameObject("SpotLight");
        spotGo.transform.SetParent(lampRoot, false);
        spotGo.transform.localPosition = new Vector3(0, 2.88f, 0);
        spotGo.transform.localEulerAngles = new Vector3(90, 0, 0);
        var spot = spotGo.AddComponent<Light>();
        spot.type = LightType.Spot; spot.spotAngle = 120f; spot.innerSpotAngle = 45f; spot.range = 9f;
        spot.intensity = 14f; spot.color = new Color(0.86f, 0.91f, 1f); spot.shadows = LightShadows.Soft;
        var fl = lampRoot.gameObject.AddComponent<CeilingLampFlicker>();
        var fso = new SerializedObject(fl);
        fso.FindProperty("lamp").objectReferenceValue = spot;
        fso.FindProperty("bulb").objectReferenceValue = bulb.GetComponent<Renderer>();
        fso.ApplyModifiedPropertiesWithoutUndo();

        // Faint cool fill so walls and chair backs read in the dark.
        var fillGo = new GameObject("FillLight");
        fillGo.transform.position = new Vector3(2.4f, 2.7f, -2.4f);
        var fill = fillGo.AddComponent<Light>();
        fill.type = LightType.Point; fill.range = 13f; fill.intensity = 3.2f; fill.color = new Color(0.55f, 0.65f, 0.8f); fill.shadows = LightShadows.None;

        // Two dim caged wall lamps so the walls read (above the door, and on the back wall).
        var wallBulb = Emissive("M_WallBulb", new Color(1f, 0.85f, 0.6f), new Color(1f, 0.75f, 0.45f) * 2.5f);
        void WallLamp(string name, Vector3 pos, Vector3 outward)
        {
            var root = Group(name);
            root.position = pos;
            root.rotation = Quaternion.LookRotation(outward);
            Prim(PrimitiveType.Cube, "Plate", root, new Vector3(0, 0, -0.02f), new Vector3(0.16f, 0.22f, 0.03f), steelDark);
            Prim(PrimitiveType.Sphere, "Bulb", root, new Vector3(0, 0, 0.07f), new Vector3(0.09f, 0.12f, 0.09f), wallBulb);
            Prim(PrimitiveType.Cube, "CageV", root, new Vector3(0, 0, 0.08f), new Vector3(0.01f, 0.17f, 0.12f), steelDark);
            Prim(PrimitiveType.Cube, "CageH", root, new Vector3(0, 0, 0.08f), new Vector3(0.12f, 0.01f, 0.12f), steelDark);
            var lg = new GameObject("Light");
            lg.transform.SetParent(root, false);
            lg.transform.localPosition = new Vector3(0, 0, 0.3f);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point; l.range = 6.5f; l.intensity = 2.6f; l.color = new Color(1f, 0.78f, 0.52f); l.shadows = LightShadows.None;
        }
        WallLamp("WallLamp_Door", new Vector3(-4.88f, 2.55f, -1.8f), Vector3.right);
        WallLamp("WallLamp_Back", new Vector3(-2.6f, 2.35f, 4.88f), Vector3.back);

        // Red warning light on the back wall.
        var warn = Group("WarningLight");
        warn.localPosition = new Vector3(1.6f, 2.45f, 4.9f);
        Prim(PrimitiveType.Cylinder, "Base", warn, new Vector3(0, 0, -0.03f), new Vector3(0.26f, 0.03f, 0.26f), steelDark, new Vector3(90, 0, 0));
        var redBulbGo = Prim(PrimitiveType.Sphere, "Bulb", warn, new Vector3(0, 0, -0.14f), new Vector3(0.2f, 0.2f, 0.24f), redBulb);
        for (int i = 0; i < 4; i++)
        {
            float ang = i * 45f;
            Prim(PrimitiveType.Cube, "CageBar" + i, warn, new Vector3(0, 0, -0.14f), new Vector3(0.012f, 0.26f, 0.012f), steelDark, new Vector3(0, 0, ang));
        }
        var redGo = new GameObject("RedLight");
        redGo.transform.SetParent(warn, false);
        redGo.transform.localPosition = new Vector3(0, -0.1f, -0.5f);
        var red = redGo.AddComponent<Light>();
        red.type = LightType.Point; red.range = 11f; red.intensity = 0f; red.color = new Color(1f, 0.1f, 0.06f);
        red.shadows = LightShadows.Soft;
        var wl = warn.gameObject.AddComponent<WarningLight>();
        var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>("Assets/Audio/DeadFlockMixer.mixer");
        var sfxGroup = mixer.FindMatchingGroups("Master/SFX")[0];
        var wso = new SerializedObject(wl);
        wso.FindProperty("lamp").objectReferenceValue = red;
        wso.FindProperty("bulb").objectReferenceValue = redBulbGo.GetComponent<Renderer>();
        wso.FindProperty("output").objectReferenceValue = sfxGroup;
        wso.ApplyModifiedPropertiesWithoutUndo();

        // Environment: very dark ambient + fog, so the lamp carves out the table.
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.13f, 0.14f, 0.165f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.07f;
        RenderSettings.fogColor = new Color(0.015f, 0.016f, 0.02f);
        RenderSettings.reflectionIntensity = 0.3f;

        // Fixed diagonal camera.
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        camGo.transform.position = new Vector3(3.5f, 2.55f, -3.5f);
        camGo.transform.LookAt(new Vector3(0, 0.55f, 0));
        var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 46f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
        cam.nearClipPlane = 0.1f; cam.farClipPlane = 40f;
        camGo.AddComponent<AudioListener>();
        var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
        camData.renderPostProcessing = true;
        camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

        // Post processing.
        var volGo = new GameObject("Global Volume");
        var vol = volGo.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.sharedProfile = MakeProfile();

        // UI
        var lobby = BuildUI(sfxGroup, wl);

        EditorSceneManager.SaveScene(scene, ScenePath);

        // Build list: MainMenu, Lobby, (others)
        var list = EditorBuildSettings.scenes.ToList();
        if (!list.Any(s => s.path == ScenePath))
        {
            int idx = list.FindIndex(s => s.path == "Assets/Scenes/MainMenu.unity");
            list.Insert(idx + 1, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
        }
        return "saved; build=" + string.Join(",", EditorBuildSettings.scenes.Select(s => System.IO.Path.GetFileNameWithoutExtension(s.path)));
    }

    static void BuildChair(Transform c, Material steel, Material dark, Material rust, Material cushion)
    {
        Prim(PrimitiveType.Cube, "SeatFrame", c, new Vector3(0, 0.46f, 0), new Vector3(0.52f, 0.05f, 0.5f), steel);
        Prim(PrimitiveType.Cube, "Cushion", c, new Vector3(0, 0.5f, 0.01f), new Vector3(0.46f, 0.035f, 0.44f), cushion);
        Prim(PrimitiveType.Cube, "Back", c, new Vector3(0, 0.82f, -0.235f), new Vector3(0.52f, 0.62f, 0.04f), steel, new Vector3(-6, 0, 0));
        Prim(PrimitiveType.Cube, "BackBar", c, new Vector3(0, 1.1f, -0.265f), new Vector3(0.54f, 0.05f, 0.05f), dark, new Vector3(-6, 0, 0));
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sz = -1; sz <= 1; sz += 2)
            {
                var leg = new Vector3(sx * 0.22f, 0f, sz * 0.21f);
                Prim(PrimitiveType.Cylinder, "Leg", c, leg + new Vector3(0, 0.22f, 0), new Vector3(0.045f, 0.22f, 0.045f), dark);
                Prim(PrimitiveType.Cube, "FootPlate", c, leg + new Vector3(0, 0.006f, 0), new Vector3(0.13f, 0.012f, 0.13f), rust);
                for (int bx = -1; bx <= 1; bx += 2)
                    for (int bz = -1; bz <= 1; bz += 2)
                        Prim(PrimitiveType.Cylinder, "Bolt", c, leg + new Vector3(bx * 0.045f, 0.016f, bz * 0.045f), new Vector3(0.018f, 0.006f, 0.018f), steel);
            }
            Prim(PrimitiveType.Cube, "Armrest", c, new Vector3(sx * 0.28f, 0.69f, 0.0f), new Vector3(0.05f, 0.035f, 0.44f), steel);
            Prim(PrimitiveType.Cylinder, "ArmSupportF", c, new Vector3(sx * 0.28f, 0.58f, 0.15f), new Vector3(0.03f, 0.1f, 0.03f), dark);
            Prim(PrimitiveType.Cylinder, "ArmSupportB", c, new Vector3(sx * 0.28f, 0.58f, -0.17f), new Vector3(0.03f, 0.1f, 0.03f), dark);
        }
    }

    static VolumeProfile MakeProfile()
    {
        const string p = "Assets/Settings/LobbyVolumeProfile.asset";
        AssetDatabase.DeleteAsset(p);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, p);
        T Add<T>() where T : VolumeComponent
        {
            var c = profile.Add<T>(true);
            c.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(c, profile);
            return c;
        }
        var tm = Add<Tonemapping>(); tm.mode.Override(TonemappingMode.ACES);
        var ca = Add<ColorAdjustments>(); ca.postExposure.Override(0.35f); ca.contrast.Override(18f); ca.saturation.Override(-28f);
        var bl = Add<Bloom>(); bl.intensity.Override(0.9f); bl.threshold.Override(0.95f); bl.scatter.Override(0.7f);
        var vg = Add<Vignette>(); vg.intensity.Override(0.42f); vg.smoothness.Override(0.45f);
        var fg = Add<FilmGrain>(); fg.type.Override(FilmGrainLookup.Medium3); fg.intensity.Override(0.35f);
        var ab = Add<ChromaticAberration>(); ab.intensity.Override(0.12f);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        return profile;
    }

    static LobbyController BuildUI(AudioMixerGroup sfxGroup, WarningLight wl)
    {
        var core = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/VITRO_Font_TTF/VITRO CORE TTF.ttf");
        var pride = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/VITRO_Font_TTF/VITRO PRIDE TTF.ttf");
        var btnN = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Settings/Buttons/SmallBtn_Normal.png");
        var btnS = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/Settings/Buttons/SmallBtn_Selected.png");
        var cream = new Color(0.94f, 0.86f, 0.78f);

        var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

        var cgo = new GameObject("LobbyUI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        cgo.layer = LayerMask.NameToLayer("UI");
        var canvas = cgo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = cgo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f;

        RectTransform R(string n, Transform p, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(n, typeof(RectTransform)); go.layer = cgo.layer;
            var rt = (RectTransform)go.transform; rt.SetParent(p, false);
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = size; return rt;
        }
        Text T(RectTransform rt, string s, Font f, int size, Color col)
        {
            var t = rt.gameObject.AddComponent<Text>(); t.font = f; t.text = s; t.fontSize = size; t.color = col;
            t.alignment = TextAnchor.MiddleCenter; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            var sh = rt.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.85f); sh.effectDistance = new Vector2(2, -2);
            return t;
        }
        Button B(string n, Vector2 anchor, Vector2 pos, Vector2 size, string label, int fontSize, out Text lbl)
        {
            var rt = R(n, cgo.transform, anchor, pos, size);
            var img = rt.gameObject.AddComponent<Image>(); img.sprite = btnN; img.preserveAspect = true;
            var b = rt.gameObject.AddComponent<Button>(); b.targetGraphic = img; b.transition = Selectable.Transition.SpriteSwap;
            b.spriteState = new SpriteState { highlightedSprite = btnS, selectedSprite = btnS, pressedSprite = btnS };
            lbl = T(R("Label", rt, new Vector2(0.5f, 0.5f), new Vector2(0, 2), size), label, core, fontSize, cream);
            var f = rt.gameObject.AddComponent<MenuButtonFocus>();
            var so = new SerializedObject(f); so.FindProperty("selectedScale").floatValue = 1.05f; so.ApplyModifiedPropertiesWithoutUndo();
            return b;
        }

        var status = T(R("Status", cgo.transform, new Vector2(0.5f, 1f), new Vector2(0, -70), new Vector2(800, 60)), "준비 완료  0 / 1", pride, 38, cream);
        var notice = T(R("Notice", cgo.transform, new Vector2(0.5f, 1f), new Vector2(0, -135), new Vector2(1000, 60)), "", core, 42, new Color(1f, 0.32f, 0.26f));
        var ready = B("Btn_Ready", new Vector2(0.5f, 0f), new Vector2(0, 110), new Vector2(320, 111), "준비", 40, out var readyLabel);
        var leave = B("Btn_Leave", new Vector2(0f, 0f), new Vector2(190, 80), new Vector2(230, 80), "나가기", 30, out _);

        var audio = cgo.AddComponent<MainMenuAudio>();
        var aso = new SerializedObject(audio);
        aso.FindProperty("sfxGroup").objectReferenceValue = sfxGroup;
        aso.FindProperty("hover.clip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/MainMenu/SFX/SFX_Button_Hover.wav");
        aso.FindProperty("hover.volume").floatValue = 0.35f;
        aso.FindProperty("click.clip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/MainMenu/SFX/SFX_Button_Click.wav");
        aso.FindProperty("click.volume").floatValue = 0.8f;
        aso.ApplyModifiedPropertiesWithoutUndo();

        var ctrl = cgo.AddComponent<LobbyController>();
        var cso = new SerializedObject(ctrl);
        cso.FindProperty("readyButton").objectReferenceValue = ready;
        cso.FindProperty("readyLabel").objectReferenceValue = readyLabel;
        cso.FindProperty("leaveButton").objectReferenceValue = leave;
        cso.FindProperty("statusText").objectReferenceValue = status;
        cso.FindProperty("noticeText").objectReferenceValue = notice;
        cso.FindProperty("warningLight").objectReferenceValue = wl;
        cso.FindProperty("uiAudio").objectReferenceValue = audio;
        cso.ApplyModifiedPropertiesWithoutUndo();
        return ctrl;
    }
}
