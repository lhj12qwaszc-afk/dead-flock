using System.Collections.Generic;
using DeadFlock.Characters;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Temporary bird-head prisoners made of simple shapes (until the real models are made).
// Builds 4 seated prefabs (pigeon, crow, owl, seagull) in Assets/Prefabs/Characters and seats them
// on the four lobby chairs. Faded blue-grey jumpsuit, black gloves, beige number patch, bird feet.
public static class BuildPlaceholderBirds
{
    const string MatDir = "Assets/Materials/Characters";
    const string PrefabDir = "Assets/Prefabs/Characters";
    const string MeshPath = "Assets/Prefabs/Characters/Mesh_Cone.asset";

    static Shader lit;
    static Mesh cone;

    class Bird
    {
        public string name, number;
        public Color head, face, neckA, neckB, beak, eye, feet;
        public float beakLen, beakWidth, beakDroop, headScale;
        public bool owlFace, beakSpot;
    }

    static readonly Bird[] Birds =
    {
        new Bird { name = "Pigeon", number = "A-017", head = new Color(0.36f, 0.38f, 0.43f), face = new Color(0.36f, 0.38f, 0.43f),
                   neckA = new Color(0.12f, 0.42f, 0.36f), neckB = new Color(0.36f, 0.16f, 0.38f), beak = new Color(0.78f, 0.72f, 0.66f),
                   eye = new Color(0.95f, 0.45f, 0.08f), feet = new Color(0.62f, 0.2f, 0.14f), beakLen = 0.1f, beakWidth = 0.055f, beakDroop = 14f, headScale = 0.92f },
        new Bird { name = "Crow", number = "A-342", head = new Color(0.05f, 0.05f, 0.06f), face = new Color(0.05f, 0.05f, 0.06f),
                   neckA = new Color(0.07f, 0.07f, 0.09f), neckB = new Color(0.07f, 0.07f, 0.09f), beak = new Color(0.08f, 0.08f, 0.09f),
                   eye = new Color(0.12f, 0.1f, 0.08f), feet = new Color(0.06f, 0.06f, 0.07f), beakLen = 0.19f, beakWidth = 0.085f, beakDroop = 16f, headScale = 1f },
        new Bird { name = "Owl", number = "A-208", head = new Color(0.62f, 0.47f, 0.3f), face = new Color(0.93f, 0.9f, 0.84f),
                   neckA = new Color(0.66f, 0.52f, 0.36f), neckB = new Color(0.66f, 0.52f, 0.36f), beak = new Color(0.82f, 0.74f, 0.6f),
                   eye = new Color(0.04f, 0.03f, 0.03f), feet = new Color(0.55f, 0.5f, 0.45f), beakLen = 0.075f, beakWidth = 0.05f, beakDroop = 45f, headScale = 1.12f, owlFace = true },
        new Bird { name = "Seagull", number = "A-551", head = new Color(0.9f, 0.9f, 0.88f), face = new Color(0.9f, 0.9f, 0.88f),
                   neckA = new Color(0.88f, 0.88f, 0.86f), neckB = new Color(0.88f, 0.88f, 0.86f), beak = new Color(0.95f, 0.75f, 0.15f),
                   eye = new Color(0.92f, 0.82f, 0.25f), feet = new Color(0.9f, 0.7f, 0.2f), beakLen = 0.18f, beakWidth = 0.065f, beakDroop = 10f, headScale = 0.98f, beakSpot = true },
    };

    static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();

    static Material Mat(string name, Color c, float smooth = 0.25f, float metal = 0f, Color? emission = null)
    {
        if (mats.TryGetValue(name, out var cached)) return cached;
        string p = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (m == null) { m = new Material(lit); AssetDatabase.CreateAsset(m, p); }
        m.shader = lit;
        m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
        if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); }
        else m.DisableKeyword("_EMISSION");
        EditorUtility.SetDirty(m);
        mats[name] = m;
        return m;
    }

    static void EnsureFolder(string path)
    {
        var parts = path.Split('/'); string cur = parts[0];
        for (int i = 1; i < parts.Length; i++) { string next = cur + "/" + parts[i]; if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]); cur = next; }
    }

    static Mesh MakeCone()
    {
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
        if (existing) AssetDatabase.DeleteAsset(MeshPath);
        // Cone along +Z, base radius 0.5 at z=0, tip at z=1.
        const int n = 20;
        var v = new List<Vector3>(); var t = new List<int>();
        for (int i = 0; i < n; i++)
        {
            float a0 = i * Mathf.PI * 2f / n, a1 = (i + 1) * Mathf.PI * 2f / n;
            var p0 = new Vector3(Mathf.Cos(a0) * 0.5f, Mathf.Sin(a0) * 0.5f, 0); var p1 = new Vector3(Mathf.Cos(a1) * 0.5f, Mathf.Sin(a1) * 0.5f, 0);
            int b = v.Count; v.Add(p0); v.Add(p1); v.Add(new Vector3(0, 0, 1)); t.Add(b); t.Add(b + 1); t.Add(b + 2);
            b = v.Count; v.Add(p0); v.Add(p1); v.Add(Vector3.zero); t.Add(b); t.Add(b + 2); t.Add(b + 1);
        }
        var m = new Mesh { name = "Cone" }; m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
        AssetDatabase.CreateAsset(m, MeshPath);
        return m;
    }

    static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, Vector3 euler = default)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localEulerAngles = euler; go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    static GameObject Cone(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, Vector3 euler)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localEulerAngles = euler; go.transform.localScale = scale;
        go.GetComponent<MeshFilter>().sharedMesh = cone;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    // Capsule stretched between two points.
    static GameObject Limb(string name, Transform parent, Vector3 a, Vector3 b, float radius, Material mat)
    {
        var go = Prim(PrimitiveType.Capsule, name, parent, (a + b) * 0.5f, Vector3.one, mat);
        var d = b - a;
        go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
        go.transform.localScale = new Vector3(radius * 2f, (d.magnitude + radius * 2f) * 0.5f, radius * 2f);
        return go;
    }

    static GameObject BuildBird(Bird b)
    {
        var suit = Mat("M_Jumpsuit", new Color(0.33f, 0.37f, 0.42f), 0.15f);
        var suitDark = Mat("M_JumpsuitDark", new Color(0.24f, 0.27f, 0.31f), 0.15f);
        var glove = Mat("M_Glove", new Color(0.04f, 0.04f, 0.045f), 0.35f);
        var patch = Mat("M_NumberPatch", new Color(0.78f, 0.7f, 0.56f), 0.1f);
        var head = Mat($"M_{b.name}_Head", b.head, 0.2f);
        var face = Mat($"M_{b.name}_Face", b.face, 0.2f);
        var neckA = Mat($"M_{b.name}_NeckA", b.neckA, 0.45f);
        var neckB = Mat($"M_{b.name}_NeckB", b.neckB, 0.45f);
        var beak = Mat($"M_{b.name}_Beak", b.beak, 0.4f); beak.SetFloat("_Cull", 0f);
        var eye = Mat($"M_{b.name}_Eye", b.eye, 0.85f, 0f, b.eye * 0.6f);
        var pupil = Mat("M_Pupil", new Color(0.01f, 0.01f, 0.01f), 0.9f);
        var feet = Mat($"M_{b.name}_Feet", b.feet, 0.3f);
        var claw = Mat("M_Claw", new Color(0.05f, 0.05f, 0.05f), 0.5f);
        var red = Mat("M_BeakSpot", new Color(0.75f, 0.08f, 0.05f), 0.4f);

        var root = new GameObject("Placeholder_" + b.name).transform;

        // Legs: thighs on the seat, shins down, rolled cuffs, bird feet.
        for (int s = -1; s <= 1; s += 2)
        {
            float x = s * 0.1f;
            Limb("Thigh" + (s < 0 ? "L" : "R"), root, new Vector3(x, 0.6f, -0.08f), new Vector3(x, 0.59f, 0.36f), 0.085f, suit);
            Limb("Shin" + (s < 0 ? "L" : "R"), root, new Vector3(x, 0.57f, 0.38f), new Vector3(x, 0.17f, 0.4f), 0.075f, suit);
            Prim(PrimitiveType.Cylinder, "Cuff" + (s < 0 ? "L" : "R"), root, new Vector3(x, 0.15f, 0.4f), new Vector3(0.17f, 0.03f, 0.17f), suitDark);
            Limb("Ankle" + (s < 0 ? "L" : "R"), root, new Vector3(x, 0.13f, 0.4f), new Vector3(x, 0.03f, 0.41f), 0.025f, feet);
            for (int t = -1; t <= 1; t++)
            {
                var dir = Quaternion.Euler(0, t * 28f, 0) * Vector3.forward;
                var tip = new Vector3(x, 0.015f, 0.41f) + dir * 0.13f;
                Limb("Toe", root, new Vector3(x, 0.02f, 0.41f), tip, 0.016f, feet);
                Cone("Claw", root, tip, new Vector3(0.025f, 0.025f, 0.04f), claw, Quaternion.LookRotation(dir + Vector3.down * 0.4f).eulerAngles);
            }
            Limb("BackToe", root, new Vector3(x, 0.02f, 0.41f), new Vector3(x, 0.015f, 0.33f), 0.014f, feet);
        }

        // Torso (moves with breathing) with arms, number patch, neck and head on it.
        var torso = new GameObject("Torso").transform; torso.SetParent(root, false);
        Prim(PrimitiveType.Capsule, "Body", torso, new Vector3(0, 0.88f, -0.06f), new Vector3(0.38f, 0.32f, 0.26f), suit);
        Prim(PrimitiveType.Cylinder, "Belt", torso, new Vector3(0, 0.68f, -0.06f), new Vector3(0.36f, 0.025f, 0.25f), suitDark);
        Prim(PrimitiveType.Cube, "Collar", torso, new Vector3(0, 1.14f, -0.02f), new Vector3(0.24f, 0.05f, 0.16f), suitDark, new Vector3(-10, 0, 0));
        Prim(PrimitiveType.Cube, "Zip", torso, new Vector3(0, 0.9f, 0.068f), new Vector3(0.012f, 0.42f, 0.01f), suitDark);
        Prim(PrimitiveType.Cube, "Patch", torso, new Vector3(0.085f, 1.0f, 0.066f), new Vector3(0.11f, 0.06f, 0.008f), patch);
        var txt = new GameObject("Number", typeof(TextMesh)); txt.transform.SetParent(torso, false);
        txt.transform.localPosition = new Vector3(0.085f, 1.0f, 0.0715f); txt.transform.localRotation = Quaternion.Euler(0, 180, 0);
        var tm = txt.GetComponent<TextMesh>();
        tm.text = b.number; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
        tm.fontSize = 64; tm.characterSize = 0.0042f; tm.color = new Color(0.08f, 0.06f, 0.05f);
        tm.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        txt.GetComponent<MeshRenderer>().sharedMaterial = tm.font.material;
        for (int s = -1; s <= 1; s += 2)
        {
            var sh = new Vector3(s * 0.2f, 1.08f, -0.06f);
            var el = new Vector3(s * 0.24f, 0.8f, 0.08f);
            var wr = new Vector3(s * 0.2f, 0.74f, 0.34f);
            Prim(PrimitiveType.Sphere, "Shoulder", torso, sh, new Vector3(0.15f, 0.13f, 0.15f), suit);
            Limb("UpperArm", torso, sh, el, 0.06f, suit);
            Limb("ForeArm", torso, el, wr, 0.055f, suit);
            Prim(PrimitiveType.Cylinder, "Sleeve", torso, Vector3.Lerp(el, wr, 0.88f), new Vector3(0.13f, 0.02f, 0.13f), suitDark, Quaternion.FromToRotation(Vector3.up, wr - el).eulerAngles);
            Prim(PrimitiveType.Sphere, "Glove", torso, wr + new Vector3(0, -0.01f, 0.05f), new Vector3(0.09f, 0.06f, 0.12f), glove);
        }

        var neck = Prim(PrimitiveType.Cylinder, "Neck", torso, new Vector3(0, 1.17f, -0.04f), new Vector3(0.13f, 0.035f, 0.13f), neckA);
        if (b.neckA != b.neckB)
            Prim(PrimitiveType.Sphere, "NeckSheen", torso, new Vector3(0, 1.17f, -0.01f), new Vector3(0.17f, 0.1f, 0.14f), neckB);

        // Head pivots at the neck so the tilt looks natural.
        var headPivot = new GameObject("HeadPivot").transform; headPivot.SetParent(torso, false);
        headPivot.localPosition = new Vector3(0, 1.17f, -0.03f);
        float hs = b.headScale;
        Prim(PrimitiveType.Sphere, "Head", headPivot, new Vector3(0, 0.13f * hs, 0.015f * hs), new Vector3(0.24f, 0.25f, 0.27f) * hs, head);
        if (b.owlFace)
        {
            // Heart-shaped pale face disc: two overlapping flattened spheres.
            for (int s = -1; s <= 1; s += 2)
                Prim(PrimitiveType.Sphere, "FaceDisc", headPivot, new Vector3(s * 0.045f, 0.13f * hs, 0.15f * hs), new Vector3(0.12f, 0.18f, 0.04f) * hs, face);
        }
        float eyeZ = b.owlFace ? 0.168f : 0.11f, eyeX = b.owlFace ? 0.048f : 0.072f, eyeS = b.owlFace ? 0.045f : 0.036f;
        for (int s = -1; s <= 1; s += 2)
        {
            var ep = new Vector3(s * eyeX, 0.16f * hs, eyeZ * hs);
            Prim(PrimitiveType.Sphere, "Eye", headPivot, ep, Vector3.one * eyeS * hs, eye);
            if (!b.owlFace) Prim(PrimitiveType.Sphere, "Pupil", headPivot, ep + new Vector3(0, 0, 0.012f * hs), Vector3.one * eyeS * 0.5f * hs, pupil);
        }
        var beakRot = new Vector3(b.beakDroop, 0, 0);
        var beakBase = new Vector3(0, (b.owlFace ? 0.105f : 0.115f) * hs, (b.owlFace ? 0.165f : 0.13f) * hs);
        Cone("Beak", headPivot, beakBase, new Vector3(b.beakWidth, b.beakWidth * 0.9f, b.beakLen) * hs, beak, beakRot);
        if (b.beakSpot)
        {
            var spotPos = beakBase + Quaternion.Euler(beakRot) * new Vector3(0, -b.beakWidth * 0.3f, b.beakLen * 0.7f) * hs;
            Prim(PrimitiveType.Sphere, "BeakSpot", headPivot, spotPos, Vector3.one * 0.014f * hs, red);
        }

        var idle = root.gameObject.AddComponent<PlaceholderIdle>();
        var so = new SerializedObject(idle);
        so.FindProperty("torso").objectReferenceValue = torso;
        so.FindProperty("head").objectReferenceValue = headPivot;
        so.ApplyModifiedPropertiesWithoutUndo();

        foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        string path = $"{PrefabDir}/Placeholder_{b.name}.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(root.gameObject, path);
        Object.DestroyImmediate(root.gameObject);
        return prefab;
    }

    public static string Main()
    {
        lit = Shader.Find("Universal Render Pipeline/Lit");
        EnsureFolder(MatDir); EnsureFolder(PrefabDir);
        mats.Clear();
        cone = MakeCone();
        var prefabs = new List<GameObject>();
        foreach (var b in Birds) prefabs.Add(BuildBird(b));
        AssetDatabase.SaveAssets();

        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Lobby.unity", OpenSceneMode.Single);
        var old = GameObject.Find("Players"); if (old) Object.DestroyImmediate(old);
        var players = new GameObject("Players").transform;
        var chairs = GameObject.Find("Chairs").transform;
        for (int i = 0; i < 4 && i < chairs.childCount; i++)
        {
            var chair = chairs.GetChild(i);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[i], players);
            inst.transform.SetPositionAndRotation(chair.position, chair.rotation);
        }
        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        return $"saved={saved} prefabs={prefabs.Count}";
    }
}
