using System.Collections.Generic;
using System.Linq;
using DeadFlock.GameRoom;
using DeadFlock.Lobby;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// Builds Assets/Scenes/GameRoom.unity: the interrogation room where the card game is played.
// Round steel table, heavy restraint chairs (prefab, placed at runtime by player count), one low hanging lamp,
// red warning light, CCTV, wall speaker, first-person camera, fade canvas. Placeholder geometry like the lobby.
public static class BuildGameRoom
{
    const string ScenePath = "Assets/Scenes/GameRoom.unity";
    const string L = "Assets/Materials/Lobby/";
    const string MatDir = "Assets/Materials/GameRoom";
    const string PrefabDir = "Assets/Prefabs/GameRoom";

    static Shader lit;
    static Material M(string n) { var m = AssetDatabase.LoadAssetAtPath<Material>(L + n + ".mat"); if (!m) throw new System.Exception("missing " + n); return m; }
    // 카드 모서리의 투명한 부분을 잘라냄
    static Material AlphaClip(Material m)
    {
        m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.5f); m.EnableKeyword("_ALPHATEST_ON");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        EditorUtility.SetDirty(m); return m;
    }
    // 카드는 머리 위 강한 조명 바로 아래 있어 하얗게 날아가므로, 색을 낮추고 반사광을 끔
    static readonly Color CardTint = new Color(0.42f, 0.42f, 0.42f);
    static Material Matte(Material m)
    {
        m.SetFloat("_SpecularHighlights", 0f); m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        m.SetFloat("_EnvironmentReflections", 0f); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        EditorUtility.SetDirty(m); return m;
    }

    static Material New(string name, Color c, float metal, float smooth, Texture tex = null, float tiling = 1f)
    {
        string p = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (!m) { m = new Material(lit); AssetDatabase.CreateAsset(m, p); }
        m.shader = lit; m.SetColor("_BaseColor", c); m.SetFloat("_Metallic", metal); m.SetFloat("_Smoothness", smooth);
        m.SetTexture("_BaseMap", tex); m.SetTextureScale("_BaseMap", Vector2.one * tiling);
        EditorUtility.SetDirty(m); return m;
    }
    static Material Glow(string name, Color baseC, Color emit)
    {
        var m = New(name, baseC, 0, 0.6f); m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emit);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; return m;
    }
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
    static Transform Group(string name, Transform parent = null) { var g = new GameObject(name).transform; if (parent) g.SetParent(parent, false); return g; }

    // ---------- heavy restraint chair ----------
    static GameObject BuildChair(Material steel, Material dark, Material rust, Material leather, Material buckle)
    {
        var root = new GameObject("InterrogationChair");
        var c = root.transform;
        // floor plate + central pillar (bolted, heavy)
        Prim(PrimitiveType.Cube, "FloorPlate", c, new Vector3(0, 0.012f, -0.02f), new Vector3(0.62f, 0.024f, 0.62f), rust);
        for (int x = -1; x <= 1; x += 2) for (int z = -1; z <= 1; z += 2)
            Prim(PrimitiveType.Cylinder, "Bolt", c, new Vector3(x * 0.26f, 0.03f, -0.02f + z * 0.26f), new Vector3(0.035f, 0.012f, 0.035f), steel);
        Prim(PrimitiveType.Cylinder, "Pillar", c, new Vector3(0, 0.24f, -0.02f), new Vector3(0.16f, 0.22f, 0.16f), dark);
        Prim(PrimitiveType.Cube, "PillarCollar", c, new Vector3(0, 0.44f, -0.02f), new Vector3(0.3f, 0.04f, 0.3f), dark);
        // seat
        Prim(PrimitiveType.Cube, "Seat", c, new Vector3(0, 0.49f, 0.0f), new Vector3(0.6f, 0.07f, 0.56f), steel);
        Prim(PrimitiveType.Cube, "SeatEdgeF", c, new Vector3(0, 0.49f, 0.28f), new Vector3(0.62f, 0.09f, 0.03f), dark);
        // tall back + headrest
        Prim(PrimitiveType.Cube, "Back", c, new Vector3(0, 1.0f, -0.27f), new Vector3(0.6f, 0.95f, 0.07f), steel, new Vector3(-5, 0, 0));
        for (int x = -1; x <= 1; x += 2)
            Prim(PrimitiveType.Cube, "BackRail", c, new Vector3(x * 0.31f, 1.0f, -0.27f), new Vector3(0.05f, 1.0f, 0.09f), dark, new Vector3(-5, 0, 0));
        Prim(PrimitiveType.Cube, "Headrest", c, new Vector3(0, 1.55f, -0.33f), new Vector3(0.34f, 0.18f, 0.09f), dark, new Vector3(-5, 0, 0));
        for (int i = 0; i < 4; i++)
            Prim(PrimitiveType.Cylinder, "Rivet", c, new Vector3(-0.21f + i * 0.14f, 1.42f, -0.3f), new Vector3(0.03f, 0.008f, 0.03f), steel, new Vector3(85, 0, 0));
        // thick armrests with leather wrist straps
        var strapPivots = new List<Transform>();
        for (int s = -1; s <= 1; s += 2)
        {
            float x = s * 0.34f;
            Prim(PrimitiveType.Cube, "Armrest", c, new Vector3(x, 0.71f, 0.02f), new Vector3(0.09f, 0.07f, 0.52f), steel);
            Prim(PrimitiveType.Cube, "ArmPostF", c, new Vector3(x, 0.6f, 0.2f), new Vector3(0.06f, 0.17f, 0.06f), dark);
            Prim(PrimitiveType.Cube, "ArmPostB", c, new Vector3(x, 0.6f, -0.17f), new Vector3(0.06f, 0.17f, 0.06f), dark);
            // fixed half of the strap (under the armrest, always there)
            Prim(PrimitiveType.Cube, "StrapBase", c, new Vector3(x, 0.71f, 0.12f), new Vector3(0.1f, 0.078f, 0.07f), leather);
            // moving flap: hinge on the outer top edge, flap lies across the top when closed
            var pivot = Group("StrapPivot_" + (s < 0 ? "L" : "R"), c);
            pivot.localPosition = new Vector3(x + s * 0.05f, 0.75f, 0.12f);
            Prim(PrimitiveType.Cube, "Flap", pivot, new Vector3(-s * 0.055f, 0.006f, 0), new Vector3(0.12f, 0.012f, 0.07f), leather);
            Prim(PrimitiveType.Cube, "Buckle", pivot, new Vector3(-s * 0.1f, 0.012f, 0), new Vector3(0.02f, 0.02f, 0.05f), buckle);
            strapPivots.Add(pivot);
        }
        var ws = root.AddComponent<WristStraps>();
        var so = new SerializedObject(ws);
        var arr = so.FindProperty("straps"); arr.arraySize = strapPivots.Count;
        for (int i = 0; i < strapPivots.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = strapPivots[i];
        so.ApplyModifiedPropertiesWithoutUndo();
        var path = $"{PrefabDir}/InterrogationChair.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    static VolumeProfile RoomProfile()
    {
        const string p = "Assets/Settings/GameRoomVolumeProfile.asset";
        AssetDatabase.DeleteAsset(p);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, p);
        T Add<T>() where T : VolumeComponent { var c = profile.Add<T>(true); c.name = typeof(T).Name; AssetDatabase.AddObjectToAsset(c, profile); return c; }
        Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
        var ca = Add<ColorAdjustments>(); ca.postExposure.Override(0.7f); ca.contrast.Override(12f); ca.saturation.Override(-25f);
        var bl = Add<Bloom>(); bl.intensity.Override(0.8f); bl.threshold.Override(0.95f);
        var vg = Add<Vignette>(); vg.intensity.Override(0.32f); vg.smoothness.Override(0.45f);
        var fg = Add<FilmGrain>(); fg.type.Override(FilmGrainLookup.Medium3); fg.intensity.Override(0.3f);
        EditorUtility.SetDirty(profile); AssetDatabase.SaveAssets(); return profile;
    }

    public static string Main()
    {
        lit = Shader.Find("Universal Render Pipeline/Lit");
        EnsureFolder(MatDir); EnsureFolder(PrefabDir);
        var grime = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Lobby/Tex_Grime.png");
        var concrete = M("M_Concrete"); var wall = M("M_Wall"); var ceiling = M("M_Ceiling");
        var steel = M("M_SteelWorn"); var dark = M("M_SteelDark"); var rust = M("M_SteelRust");
        var door = M("M_Door"); var bulb = M("M_LampBulb"); var redBulb = M("M_WarningBulb");
        var cctvBody = M("M_CctvBody"); var cctvLed = M("M_CctvLed"); var lens = M("M_Lens"); var blood = M("M_Blood2");
        var leather = New("M_LeatherStrap", new Color(0.22f, 0.12f, 0.07f), 0f, 0.35f, grime, 2f);
        var buckle = New("M_Buckle", new Color(0.55f, 0.52f, 0.46f), 0.9f, 0.55f);
        var tableTop = New("M_GameTableTop", new Color(0.3f, 0.31f, 0.33f), 0.55f, 0.42f, grime, 1.5f);
        var wallG = New("M_GameRoomWall", new Color(0.26f, 0.28f, 0.3f), 0.05f, 0.18f, grime, 2f);
        var grille = New("M_SpeakerGrille", new Color(0.08f, 0.08f, 0.09f), 0.6f, 0.3f);
        // 카드 그림 (Assets/Textures/Cards): 뒷면은 재질에, 앞면 4종은 CardTable이 카드마다 바꿔 끼움
        string[] cardNames = { "Card_Safe", "Card_Danger", "Card_RareDanger", "Card_Special", "Card_Back" };
        foreach (var cn in cardNames)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath($"Assets/Textures/Cards/{cn}.png");
            if (ti == null) continue;
            ti.textureType = TextureImporterType.Default; ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp; ti.maxTextureSize = 1024; ti.mipmapEnabled = true;
            ti.SaveAndReimport();
        }
        var cardTex = cardNames.Select(cn => AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Textures/Cards/{cn}.png")).ToArray();
        var cardBackM = Matte(AlphaClip(New("M_CardBack", CardTint, 0f, 0.05f, cardTex[4])));
        var cardFaceM = Matte(AlphaClip(New("M_CardFace", CardTint, 0f, 0.05f, cardTex[0])));
        AssetDatabase.SaveAssets();

        var chairPrefab = BuildChair(steel, dark, rust, leather, buckle);
        var birds = new[] { "Pigeon", "Crow", "Owl", "Seagull" }.Select(n => AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Characters/Placeholder_{n}.prefab")).ToArray();

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Room 7 x 7 x 3.2 — smaller and tighter than the lobby
        var room = Group("Room");
        Prim(PrimitiveType.Cube, "Floor", room, new Vector3(0, -0.05f, 0), new Vector3(7, 0.1f, 7), concrete);
        Prim(PrimitiveType.Cube, "Ceiling", room, new Vector3(0, 3.25f, 0), new Vector3(7, 0.1f, 7), ceiling);
        Prim(PrimitiveType.Cube, "Wall_N", room, new Vector3(0, 1.6f, 3.5f), new Vector3(7, 3.2f, 0.2f), wallG);
        Prim(PrimitiveType.Cube, "Wall_S", room, new Vector3(0, 1.6f, -3.5f), new Vector3(7, 3.2f, 0.2f), wallG);
        Prim(PrimitiveType.Cube, "Wall_E", room, new Vector3(3.5f, 1.6f, 0), new Vector3(0.2f, 3.2f, 7), wallG);
        Prim(PrimitiveType.Cube, "Wall_W", room, new Vector3(-3.5f, 1.6f, 0), new Vector3(0.2f, 3.2f, 7), wallG);
        // wainscot band + pipes + drain
        foreach (var (n, p, s) in new[] { ("Band_N", new Vector3(0, 0.6f, 3.38f), new Vector3(7, 1.2f, 0.04f)), ("Band_S", new Vector3(0, 0.6f, -3.38f), new Vector3(7, 1.2f, 0.04f)),
                                          ("Band_E", new Vector3(3.38f, 0.6f, 0), new Vector3(0.04f, 1.2f, 7)), ("Band_W", new Vector3(-3.38f, 0.6f, 0), new Vector3(0.04f, 1.2f, 7)) })
            Prim(PrimitiveType.Cube, n, room, p, s, wall);
        Prim(PrimitiveType.Cylinder, "Pipe_E", room, new Vector3(3.3f, 2.9f, 0), new Vector3(0.14f, 3.5f, 0.14f), rust, new Vector3(90, 0, 0));
        Prim(PrimitiveType.Cylinder, "Pipe_N", room, new Vector3(0, 3.0f, 3.32f), new Vector3(0.09f, 3.5f, 0.09f), dark, new Vector3(0, 0, 90));
        Prim(PrimitiveType.Cylinder, "Drain", room, new Vector3(1.3f, 0.002f, -1.7f), new Vector3(0.32f, 0.004f, 0.32f), dark);
        Prim(PrimitiveType.Quad, "Stain", room, new Vector3(-0.8f, 0.004f, 1.1f), new Vector3(1.1f, 0.8f, 1f), blood, new Vector3(90, 30, 0));
        // heavy door (south-west)
        var d = Group("Door", room);
        Prim(PrimitiveType.Cube, "Frame", d, new Vector3(-1.6f, 1.15f, -3.39f), new Vector3(1.5f, 2.35f, 0.06f), dark);
        Prim(PrimitiveType.Cube, "Panel", d, new Vector3(-1.6f, 1.1f, -3.35f), new Vector3(1.3f, 2.2f, 0.08f), door);
        Prim(PrimitiveType.Cube, "Slot", d, new Vector3(-1.6f, 1.55f, -3.3f), new Vector3(0.4f, 0.08f, 0.02f), M("M_Recess"));
        Prim(PrimitiveType.Cube, "Bar", d, new Vector3(-1.6f, 1.05f, -3.29f), new Vector3(1.1f, 0.06f, 0.05f), steel);

        // Round steel table on a heavy pedestal
        var table = Group("Table");
        Prim(PrimitiveType.Cylinder, "Top", table, new Vector3(0, 0.79f, 0), new Vector3(1.9f, 0.04f, 1.9f), tableTop);
        Prim(PrimitiveType.Cylinder, "Rim", table, new Vector3(0, 0.755f, 0), new Vector3(1.95f, 0.03f, 1.95f), dark);
        Prim(PrimitiveType.Cylinder, "Ring", table, new Vector3(0, 0.812f, 0), new Vector3(0.9f, 0.002f, 0.9f), dark); // worn centre ring where cards go
        Prim(PrimitiveType.Cylinder, "Pedestal", table, new Vector3(0, 0.39f, 0), new Vector3(0.36f, 0.36f, 0.36f), dark);
        Prim(PrimitiveType.Cylinder, "Base", table, new Vector3(0, 0.03f, 0), new Vector3(1.0f, 0.03f, 1.0f), rust);
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.PI / 3f;
            Prim(PrimitiveType.Cylinder, "BaseBolt", table, new Vector3(Mathf.Sin(a) * 0.42f, 0.065f, Mathf.Cos(a) * 0.42f), new Vector3(0.05f, 0.012f, 0.05f), steel);
        }
        Prim(PrimitiveType.Quad, "TableStain", table, new Vector3(0.35f, 0.8125f, -0.25f), new Vector3(0.35f, 0.3f, 1f), blood, new Vector3(90, 60, 0));

        // Seats (chairs + players are placed at runtime by GameRoomController)
        var seats = Group("Seats");

        // One low hanging lamp right over the table — the room is dark around it
        var lamp = Group("HangingLamp");
        Prim(PrimitiveType.Cylinder, "Cable", lamp, new Vector3(0, 2.85f, 0), new Vector3(0.02f, 0.4f, 0.02f), dark);
        Prim(PrimitiveType.Cylinder, "Shade", lamp, new Vector3(0, 2.4f, 0), new Vector3(0.6f, 0.08f, 0.6f), dark);
        var bulbGo = Prim(PrimitiveType.Cylinder, "Bulb", lamp, new Vector3(0, 2.315f, 0), new Vector3(0.46f, 0.005f, 0.46f), bulb);
        var spotGo = new GameObject("SpotLight"); spotGo.transform.SetParent(lamp, false);
        spotGo.transform.localPosition = new Vector3(0, 2.3f, 0); spotGo.transform.localEulerAngles = new Vector3(90, 0, 0);
        var spot = spotGo.AddComponent<Light>();
        spot.type = LightType.Spot; spot.spotAngle = 140f; spot.innerSpotAngle = 75f; spot.range = 7f; spot.intensity = 11f;
        spot.color = new Color(0.88f, 0.92f, 1f); spot.shadows = LightShadows.Soft;
        var fl = lamp.gameObject.AddComponent<CeilingLampFlicker>();
        var fso = new SerializedObject(fl);
        fso.FindProperty("lamp").objectReferenceValue = spot; fso.FindProperty("bulb").objectReferenceValue = bulbGo.GetComponent<Renderer>();
        fso.ApplyModifiedPropertiesWithoutUndo();
        var fill = new GameObject("FillLight").AddComponent<Light>();
        fill.transform.position = new Vector3(-2f, 2.6f, 2f); fill.type = LightType.Point; fill.range = 11f; fill.intensity = 3.5f;
        fill.color = new Color(0.5f, 0.6f, 0.78f); fill.shadows = LightShadows.None;

        // Two dim caged wall lamps so the walls, door and pipes read
        var wallBulb = M("M_WallBulb");
        foreach (var (n, p, outward) in new[] { ("WallLamp_E", new Vector3(3.38f, 2.2f, -1.2f), Vector3.left), ("WallLamp_W", new Vector3(-3.38f, 2.2f, 1.2f), Vector3.right), ("WallLamp_N", new Vector3(1.6f, 2.2f, 3.38f), Vector3.back) })
        {
            var wlr = Group(n); wlr.position = p; wlr.rotation = Quaternion.LookRotation(outward);
            Prim(PrimitiveType.Cube, "Plate", wlr, new Vector3(0, 0, -0.02f), new Vector3(0.16f, 0.22f, 0.03f), dark);
            Prim(PrimitiveType.Sphere, "Bulb", wlr, new Vector3(0, 0, 0.07f), new Vector3(0.09f, 0.12f, 0.09f), wallBulb);
            Prim(PrimitiveType.Cube, "CageV", wlr, new Vector3(0, 0, 0.08f), new Vector3(0.01f, 0.17f, 0.12f), dark);
            var ll = new GameObject("Light").AddComponent<Light>(); ll.transform.SetParent(wlr, false); ll.transform.localPosition = new Vector3(0, 0, 0.3f);
            ll.type = LightType.Point; ll.range = 6f; ll.intensity = 1.8f; ll.color = new Color(1f, 0.78f, 0.52f); ll.shadows = LightShadows.None;
        }

        // Red warning light above the door
        var warn = Group("WarningLight"); warn.position = new Vector3(-1.6f, 2.65f, -3.38f); warn.rotation = Quaternion.LookRotation(Vector3.forward);
        Prim(PrimitiveType.Cylinder, "Base", warn, new Vector3(0, 0, -0.02f), new Vector3(0.24f, 0.03f, 0.24f), dark, new Vector3(90, 0, 0));
        var redGo = Prim(PrimitiveType.Sphere, "Bulb", warn, new Vector3(0, 0, 0.1f), new Vector3(0.18f, 0.18f, 0.2f), redBulb);
        var redL = new GameObject("RedLight").AddComponent<Light>(); redL.transform.SetParent(warn, false); redL.transform.localPosition = new Vector3(0, -0.1f, 0.5f);
        redL.type = LightType.Point; redL.range = 10f; redL.intensity = 0f; redL.color = new Color(1f, 0.1f, 0.06f); redL.shadows = LightShadows.Soft;
        var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>("Assets/Audio/DeadFlockMixer.mixer");
        var sfxGroup = mixer.FindMatchingGroups("Master/SFX")[0];
        var wl = warn.gameObject.AddComponent<WarningLight>();
        var wso = new SerializedObject(wl);
        wso.FindProperty("lamp").objectReferenceValue = redL; wso.FindProperty("bulb").objectReferenceValue = redGo.GetComponent<Renderer>();
        wso.FindProperty("output").objectReferenceValue = sfxGroup; wso.ApplyModifiedPropertiesWithoutUndo();

        // CCTV in the north-east corner, looking at the table
        var cctv = Group("CCTV"); cctv.position = new Vector3(3.2f, 2.95f, 3.2f);
        cctv.rotation = Quaternion.LookRotation(new Vector3(0, 0.8f, 0) - cctv.position);
        Prim(PrimitiveType.Cube, "Body", cctv, Vector3.zero, new Vector3(0.18f, 0.16f, 0.36f), cctvBody);
        Prim(PrimitiveType.Cylinder, "Lens", cctv, new Vector3(0, 0, 0.19f), new Vector3(0.1f, 0.02f, 0.1f), lens, new Vector3(90, 0, 0));
        var led = Prim(PrimitiveType.Sphere, "Led", cctv, new Vector3(0.06f, 0.06f, 0.18f), Vector3.one * 0.025f, cctvLed);
        { var lb = led.AddComponent<LedBlink>(); var lso = new SerializedObject(lb); lso.FindProperty("led").objectReferenceValue = led.GetComponent<Renderer>(); lso.ApplyModifiedPropertiesWithoutUndo(); }

        // Wall speaker (the host's voice comes from here)
        var spk = Group("Speaker"); spk.position = new Vector3(0, 2.5f, 3.38f); spk.rotation = Quaternion.LookRotation(Vector3.back);
        Prim(PrimitiveType.Cube, "Box", spk, Vector3.zero, new Vector3(0.5f, 0.34f, 0.12f), dark);
        Prim(PrimitiveType.Cube, "Grille", spk, new Vector3(0, 0, 0.065f), new Vector3(0.42f, 0.26f, 0.01f), grille);
        for (int i = 0; i < 5; i++) Prim(PrimitiveType.Cube, "Slat", spk, new Vector3(0, -0.1f + i * 0.05f, 0.072f), new Vector3(0.42f, 0.012f, 0.008f), steel);

        // Environment
        RenderSettings.skybox = null; RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.14f, 0.15f, 0.18f);
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = 0.035f; RenderSettings.fogColor = new Color(0.012f, 0.013f, 0.016f);
        RenderSettings.reflectionIntensity = 0.3f;

        // First-person camera (GameRoomController moves it to the player's seat)
        var camGo = new GameObject("Main Camera"); camGo.tag = "MainCamera";
        camGo.transform.position = new Vector3(0, 1.3f, -1.6f);
        var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 62f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 30f;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
        camGo.AddComponent<AudioListener>();
        var cd = camGo.AddComponent<UniversalAdditionalCameraData>(); cd.renderPostProcessing = true; cd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        var vol = new GameObject("Global Volume").AddComponent<Volume>(); vol.isGlobal = true;
        vol.sharedProfile = RoomProfile();

        // Room tone (air, drips, distant metal)
        var tone = new GameObject("RoomTone").AddComponent<RoomTone>();
        var tso = new SerializedObject(tone); tso.FindProperty("output").objectReferenceValue = sfxGroup; tso.ApplyModifiedPropertiesWithoutUndo();

        // Fade canvas
        var cgo = new GameObject("GameRoomUI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        cgo.layer = LayerMask.NameToLayer("UI"); var canvas = cgo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 100;
        var sc = cgo.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080);
        var fadeGo = new GameObject("Fade", typeof(RectTransform), typeof(Image)); fadeGo.transform.SetParent(cgo.transform, false);
        var frt = (RectTransform)fadeGo.transform; frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one; frt.offsetMin = frt.offsetMax = Vector2.zero;
        fadeGo.AddComponent<ScreenFade>();

        // Controller
        var ctrlGo = new GameObject("GameRoom");
        var ctrl = ctrlGo.AddComponent<GameRoomController>();
        var cso = new SerializedObject(ctrl);
        cso.FindProperty("seatsRoot").objectReferenceValue = seats;
        cso.FindProperty("chairPrefab").objectReferenceValue = chairPrefab;
        cso.FindProperty("playerCamera").objectReferenceValue = cam;
        cso.FindProperty("sfxGroup").objectReferenceValue = sfxGroup;
        var bp = cso.FindProperty("birdPrefabs"); bp.arraySize = birds.Length;
        for (int i = 0; i < birds.Length; i++) bp.GetArrayElementAtIndex(i).objectReferenceValue = birds[i];
        cso.ApplyModifiedPropertiesWithoutUndo();

        // Card rules on the table
        var ct = ctrlGo.AddComponent<CardTable>();
        var tso2 = new SerializedObject(ct);
        tso2.FindProperty("room").objectReferenceValue = ctrl;
        tso2.FindProperty("font").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/VITRO_Font_TTF/VITRO CORE TTF.ttf");
        tso2.FindProperty("cardBack").objectReferenceValue = cardBackM;
        tso2.FindProperty("cardFace").objectReferenceValue = cardFaceM;
        tso2.FindProperty("tableCenter").objectReferenceValue = table;
        var ftp = tso2.FindProperty("faceTextures"); ftp.arraySize = 4;
        for (int i = 0; i < 4; i++) ftp.GetArrayElementAtIndex(i).objectReferenceValue = cardTex[i];
        // 참가자 목록 아이콘 (Assets/Textures/GameRoomUI)
        string[] hudNames = { "HP_Full", "HP_Empty", "Veto_On", "Mark_Turn", "Mark_Target", "Mark_Dead" };
        var htp = tso2.FindProperty("hudIcons"); htp.arraySize = hudNames.Length;
        for (int i = 0; i < hudNames.Length; i++)
        {
            string hp = $"Assets/Textures/GameRoomUI/{hudNames[i]}.png";
            var hti = (TextureImporter)AssetImporter.GetAtPath(hp);
            if (hti != null) { hti.textureType = TextureImporterType.Default; hti.alphaIsTransparency = true; hti.wrapMode = TextureWrapMode.Clamp; hti.maxTextureSize = 256; hti.mipmapEnabled = true; hti.SaveAndReimport(); }
            htp.GetArrayElementAtIndex(i).objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>(hp);
        }
        var ex = ctrlGo.AddComponent<ExecutionDirector>();
        var exso = new SerializedObject(ex); exso.FindProperty("room").objectReferenceValue = ctrl; exso.FindProperty("blood").objectReferenceValue = blood; exso.ApplyModifiedPropertiesWithoutUndo();
        tso2.FindProperty("exec").objectReferenceValue = ex;
        tso2.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, ScenePath);
        var list = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
        int idx = list.FindIndex(s => s.path == "Assets/Scenes/Lobby.unity");
        list.Insert(idx + 1, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();
        return "build=" + string.Join(",", EditorBuildSettings.scenes.Select(s => System.IO.Path.GetFileNameWithoutExtension(s.path)));
    }
}
