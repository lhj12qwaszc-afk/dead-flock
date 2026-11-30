using System.Linq;
using DeadFlock.GameRoom;
using DeadFlock.Lobby;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// 대기실을 '신원 확인실'로 바꾼다 (Assets/Scenes/Lobby.unity 를 열어 고친 뒤 저장).
// - 예전 원형 테이블 방(Room/Table/Chairs/조명/Dressing)은 꺼 둔다 (지우지 않음).
// - 키 눈금 벽, 바닥 1~4번 자리, 차가운 형광등, 앞쪽 유리창, 유리창 밖 정면 카메라.
// - Players 아래 캐릭터를 서 있는 새(Walker 프리팹, 걷기 없음)로 바꿔 1~4번 자리에 세운다.
// - 발밑 이름표(TextMesh) 4개를 만들어 LobbyController 에 연결한다.
public static class BuildLineupLobby
{
    const string Scene = "Assets/Scenes/Lobby.unity";
    static readonly string[] Birds = { "Pigeon", "Crow", "Owl", "Seagull" };
    public static readonly float[] SlotX = { -1.8f, -0.6f, 0.6f, 1.8f };
    const float StandZ = 0.55f, WallZ = 1.15f, GlassZ = -1.6f;

    static Shader Lit => Shader.Find("Universal Render Pipeline/Lit");
    static Shader Unlit => Shader.Find("Universal Render Pipeline/Unlit");

    static Material Mat(string name, Color c, float smooth = 0.2f, Color? emit = null)
    {
        string path = $"Assets/Materials/Lineup/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Lit); AssetDatabase.CreateAsset(m, path); }
        m.shader = Lit;
        m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
        if (emit.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emit.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
        EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject Box(string n, Transform p, Vector3 pos, Vector3 size, Material m)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = n;
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetParent(p, false); g.transform.localPosition = pos; g.transform.localScale = size;
        g.GetComponent<Renderer>().sharedMaterial = m;
        return g;
    }

    static TextMesh Label(string n, Transform p, string s, Vector3 pos, Quaternion rot, float size, Color c, Font f, TextAnchor anchor = TextAnchor.MiddleCenter)
    {
        var g = new GameObject(n); g.transform.SetParent(p, false);
        g.transform.localPosition = pos; g.transform.localRotation = rot;
        var t = g.AddComponent<TextMesh>();
        t.font = f; t.text = s; t.fontSize = 64; t.characterSize = size; t.anchor = anchor; t.alignment = TextAlignment.Center; t.color = c;
        g.GetComponent<MeshRenderer>().sharedMaterial = f.material;
        return t;
    }

    public static string Main()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Materials/Lineup")) AssetDatabase.CreateFolder("Assets/Materials", "Lineup");
        var sc = EditorSceneManager.OpenScene(Scene);
        var roots = sc.GetRootGameObjects().ToDictionary(g => g.name);
        var font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/VITRO_Font_TTF/VITRO CORE TTF.ttf");

        // 1) 예전 방 끄기 (방 울림 소리는 살린다)
        if (roots.TryGetValue("Dressing", out var dressing))
        {
            var tone = dressing.transform.Find("RoomTone");
            if (tone) tone.SetParent(null, true);
        }
        foreach (var n in new[] { "Room", "Table", "Chairs", "CeilingLamp", "FillLight", "WallLamp_Door", "WallLamp_Back", "Dressing" })
            if (roots.TryGetValue(n, out var g)) g.SetActive(false);
        if (roots.TryGetValue("Lineup", out var old)) Object.DestroyImmediate(old);

        var root = new GameObject("Lineup").transform;
        var wallM = Mat("LineupWall", new Color(0.46f, 0.47f, 0.45f), 0.15f);
        var floorM = Mat("LineupFloor", new Color(0.16f, 0.16f, 0.16f), 0.35f);
        var ceilM = Mat("LineupCeiling", new Color(0.2f, 0.2f, 0.2f), 0.1f);
        var lineM = Mat("LineupInk", new Color(0.05f, 0.05f, 0.05f), 0.1f);
        var frameM = Mat("LineupFrame", new Color(0.08f, 0.085f, 0.09f), 0.45f);
        var tubeM = Mat("LineupTube", Color.white, 0.5f, new Color(2.2f, 2.4f, 2.6f));
        var floorLineM = Mat("LineupFloorLine", new Color(0.75f, 0.72f, 0.6f), 0.2f);

        // 2) 방: 폭 7m, 깊이(유리~벽) 2.75m, 높이 3m
        Box("Floor", root, new Vector3(0, -0.05f, -0.3f), new Vector3(7f, 0.1f, 3.4f), floorM);
        Box("Ceiling", root, new Vector3(0, 3.05f, -0.3f), new Vector3(7f, 0.1f, 3.4f), ceilM);
        Box("Wall_Back", root, new Vector3(0, 1.5f, WallZ + 0.05f), new Vector3(7f, 3.1f, 0.1f), wallM);
        Box("Wall_L", root, new Vector3(-3.5f, 1.5f, -0.3f), new Vector3(0.1f, 3.1f, 3.4f), wallM);
        Box("Wall_R", root, new Vector3(3.5f, 1.5f, -0.3f), new Vector3(0.1f, 3.1f, 3.4f), wallM);

        // 3) 키 눈금: 10cm마다 가는 선, 50cm마다 굵은 선 + 숫자
        var chart = new GameObject("HeightChart").transform; chart.SetParent(root, false);
        var faceCam = Quaternion.identity; // TextMesh 정면이 -Z(카메라 쪽)를 본다
        for (int cm = 0; cm <= 240; cm += 10)
        {
            bool major = cm % 50 == 0;
            float y = cm / 100f;
            Box("Line_" + cm, chart, new Vector3(0, y, WallZ - 0.002f), new Vector3(major ? 6.6f : 6.2f, major ? 0.012f : 0.005f, 0.004f), lineM);
            if (major && cm > 0)
            {
                Label("Num_" + cm, chart, cm.ToString(), new Vector3(-3.15f, y + 0.06f, WallZ - 0.004f), faceCam, 0.012f, new Color(0.05f, 0.05f, 0.05f), font, TextAnchor.LowerLeft);
                Label("NumR_" + cm, chart, cm.ToString(), new Vector3(3.15f, y + 0.06f, WallZ - 0.004f), faceCam, 0.012f, new Color(0.05f, 0.05f, 0.05f), font, TextAnchor.LowerRight);
            }
        }

        // 4) 자리: 벽 위 큰 번호, 바닥 번호와 발 위치 선
        var slots = new GameObject("Slots").transform; slots.SetParent(root, false);
        var flat = Quaternion.Euler(90, 0, 0);
        for (int i = 0; i < 4; i++)
        {
            float x = SlotX[i];
            Label("WallNum_" + (i + 1), slots, (i + 1).ToString(), new Vector3(x, 2.05f, WallZ - 0.004f), faceCam, 0.04f, new Color(0.06f, 0.06f, 0.06f), font);
            // 바닥 번호는 이름표 자리라 뺌 (벽 위 번호로 충분)
            // Label("FloorNum_" + (i + 1), slots, (i + 1).ToString(), new Vector3(x, 0.004f, StandZ - 0.55f), flat, 0.03f, new Color(0.75f, 0.72f, 0.6f), font);
            Box("FootLine_" + (i + 1), slots, new Vector3(x, 0.002f, StandZ - 0.25f), new Vector3(0.7f, 0.004f, 0.02f), floorLineM);
        }

        // 발밑 이름표 (LobbyController 가 '1번 · A-237 · 준비 완료' 로 채운다) — 바닥에서 살짝 띄워 카메라 쪽으로 세움
        var labels = new TextMesh[4];
        for (int i = 0; i < 4; i++)
            labels[i] = Label("FootLabel_" + (i + 1), slots, "", new Vector3(SlotX[i] + 0.42f, 1.5f, WallZ - 0.004f), Quaternion.identity, 0.011f, new Color(0.9f, 0.88f, 0.82f), font, TextAnchor.MiddleLeft);   // 머리 오른쪽 벽 (머리에 가리지 않게)

        // 5) 차가운 형광등 3줄 + 아래로 비추는 빛
        var lights = new GameObject("Fluorescent").transform; lights.SetParent(root, false);
        for (int k = 0; k < 3; k++)
        {
            float x = -2.2f + 2.2f * k;
            Box("Housing_" + k, lights, new Vector3(x, 2.97f, 0.35f), new Vector3(1.3f, 0.05f, 0.22f), frameM);
            Box("Tube_" + k, lights, new Vector3(x, 2.93f, 0.35f), new Vector3(1.2f, 0.03f, 0.06f), tubeM);
            var lg = new GameObject("Light_" + k).AddComponent<Light>();
            lg.transform.SetParent(lights, false);
            lg.transform.localPosition = new Vector3(x, 2.85f, 0.1f);
            lg.transform.localRotation = Quaternion.Euler(78, 0, 0);
            lg.type = LightType.Spot; lg.spotAngle = 120f; lg.innerSpotAngle = 60f; lg.range = 6f;
            lg.intensity = 18f;   // 사용자가 직접 맞춘 값 (2026-11-26) lg.color = new Color(0.82f, 0.9f, 1f); lg.shadows = k == 1 ? LightShadows.Soft : LightShadows.None;
        }
        // 정면에서 얼굴이 보이도록 아주 약한 채움 빛
        var fill = new GameObject("FrontFill").AddComponent<Light>();
        fill.transform.SetParent(root, false); fill.transform.localPosition = new Vector3(0, 2.3f, GlassZ + 0.3f);
        fill.transform.localRotation = Quaternion.LookRotation(new Vector3(0, 1.55f, StandZ) - new Vector3(0, 2.3f, GlassZ + 0.3f));   // 얼굴 높이를 겨눔
        fill.type = LightType.Spot; fill.spotAngle = 120f; fill.range = 6f; fill.intensity = 30f;   // 사용자가 직접 맞춘 값 (2026-11-26) fill.color = new Color(0.75f, 0.82f, 0.95f); fill.shadows = LightShadows.None;

        // 6) 유리창 + 테두리 (카메라는 유리 밖)
        var glassM = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Lineup/LineupGlass.mat");
        if (!glassM) { glassM = new Material(Lit); AssetDatabase.CreateAsset(glassM, "Assets/Materials/Lineup/LineupGlass.mat"); }
        glassM.shader = Lit;
        glassM.SetFloat("_Surface", 1f); glassM.SetFloat("_Blend", 0f);
        glassM.SetOverrideTag("RenderType", "Transparent");
        glassM.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        glassM.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        glassM.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        glassM.SetFloat("_ZWrite", 0f);
        glassM.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        glassM.SetColor("_BaseColor", new Color(0.55f, 0.65f, 0.7f, 0.07f));
        glassM.SetFloat("_Smoothness", 0.96f);
        EditorUtility.SetDirty(glassM);
        var glass = GameObject.CreatePrimitive(PrimitiveType.Quad); glass.name = "Glass";
        Object.DestroyImmediate(glass.GetComponent<Collider>());
        glass.transform.SetParent(root, false);
        glass.transform.localPosition = new Vector3(0, 1.45f, GlassZ);
        glass.transform.localRotation = Quaternion.Euler(0, 180, 0);
        glass.transform.localScale = new Vector3(6.4f, 2.5f, 1f);
        glass.GetComponent<Renderer>().sharedMaterial = glassM;
        glass.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Box("Frame_Top", root, new Vector3(0, 2.75f, GlassZ), new Vector3(7f, 0.6f, 0.08f), frameM);
        Box("Frame_Bottom", root, new Vector3(0, 0.1f, GlassZ), new Vector3(7f, 0.2f, 0.08f), frameM);
        Box("Frame_L", root, new Vector3(-3.3f, 1.45f, GlassZ), new Vector3(0.4f, 3f, 0.08f), frameM);
        Box("Frame_R", root, new Vector3(3.3f, 1.45f, GlassZ), new Vector3(0.4f, 3f, 0.08f), frameM);

        // 방 번호 스텐실 (LobbyController 가 Stencil_03 을 찾아 방 번호로 바꿈)
        foreach (var t in Object.FindObjectsByType<TextMesh>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name == "Stencil_03" && !t.transform.IsChildOf(root)) t.name = "Stencil_03_Old";
        Label("Stencil_03", root, "03", new Vector3(-2.85f, 2.35f, WallZ - 0.004f), faceCam, 0.028f, new Color(0.08f, 0.08f, 0.08f), font);

        // 경고등은 벽 위 가운데로
        if (roots.TryGetValue("WarningLight", out var warn))
        {
            warn.transform.position = new Vector3(0, 2.82f, WallZ - 0.06f);
        }

        // 7) 캐릭터: 서 있는 새로 교체
        var players = roots["Players"].transform;
        for (int i = players.childCount - 1; i >= 0; i--) Object.DestroyImmediate(players.GetChild(i).gameObject);
        players.position = Vector3.zero; players.rotation = Quaternion.identity; players.localScale = Vector3.one;
        string heights = "";
        for (int b = 0; b < 4; b++)
        {
            var pf = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Corridor/Walker_{Birds[b]}.prefab");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(pf, players);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
            go.name = "Lineup_" + Birds[b];
            var w = go.GetComponent<CorridorWalker>(); if (w) Object.DestroyImmediate(w);
            go.transform.localPosition = new Vector3(SlotX[b], 0, StandZ);
            go.transform.localRotation = Quaternion.Euler(0, 180, 0);   // 카메라(-Z) 쪽을 봄
            var bounds = go.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((a, c) => { a.Encapsulate(c); return a; });
            heights += $"{Birds[b]}:{bounds.min.y:F2}~{bounds.max.y:F2} ";
            go.SetActive(false);   // 새를 고른 사람 자리에만 나타남 (LobbyController 가 켬)
        }

        // 8) 카메라: 유리창 밖 정면
        var cam = roots["Main Camera"].transform;
        // 사용자가 직접 맞춘 카메라 (2026-11-25): 유리창 바로 앞, 넓은 화각
        cam.position = new Vector3(0, 1.01f, -2.0f);
        cam.rotation = Quaternion.Euler(8.32f, 0f, 0f);
        var c = cam.GetComponent<Camera>(); c.fieldOfView = 60f; c.nearClipPlane = 0.1f;

        RenderSettings.fogDensity = Mathf.Min(RenderSettings.fogDensity, 0.03f);

        // 9) 이름표를 LobbyController 에 연결
        var lc = Object.FindAnyObjectByType<LobbyController>(FindObjectsInactive.Include);
        var so = new SerializedObject(lc);
        var arr = so.FindProperty("footLabels");
        arr.arraySize = 4;
        for (int i = 0; i < 4; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = labels[i];
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(sc);
        EditorSceneManager.SaveScene(sc);
        AssetDatabase.SaveAssets();
        return "ok " + heights;
    }
}
