using DeadFlock.Lobby;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;

// Set dressing for the Lobby so it stops feeling empty: cards and blood on the table,
// a light shaft with dust under the ceiling lamp, cell bars + CCTV on the walls,
// floor stains / drain / puddle, rust streaks, a stencilled room number,
// room-tone audio and a slight surveillance-camera drift. Re-runnable (rebuilds "Dressing").
public static class BuildLobbyDressing
{
    const string MatDir = "Assets/Materials/Lobby";
    const string TexDir = "Assets/Textures/Lobby";
    static Shader lit, unlit, particles;

    // ---------- textures ----------

    static Texture2D Save(string name, Texture2D t, TextureWrapMode wrap = TextureWrapMode.Clamp)
    {
        string p = $"{TexDir}/{name}.png";
        System.IO.File.WriteAllBytes(p, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(p);
        var imp = (TextureImporter)AssetImporter.GetAtPath(p);
        imp.alphaIsTransparency = true; imp.wrapMode = wrap;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
    }

    static float Fbm(float x, float y, int oct = 4)
    {
        float n = 0, a = 0.5f, f = 1f;
        for (int i = 0; i < oct; i++) { n += a * Mathf.PerlinNoise(x * f, y * f); a *= 0.5f; f *= 2f; }
        return n / 0.9375f;
    }

    static Texture2D CardBack()
    {
        const int W = 256, H = 358;
        var t = new Texture2D(W, H, TextureFormat.RGBA32, true);
        var baseC = new Color(0.42f, 0.04f, 0.05f); var dark = new Color(0.3f, 0.02f, 0.03f); var cream = new Color(0.86f, 0.78f, 0.66f);
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                Color c = baseC;
                int bx = Mathf.Min(x, W - 1 - x), by = Mathf.Min(y, H - 1 - y), b = Mathf.Min(bx, by);
                if (b < 8) c = new Color(0.9f, 0.86f, 0.78f);                        // white card edge
                else if (b >= 16 && b < 19) c = cream;                                 // inner border line
                else if (b >= 19)
                {
                    float u = (x - W / 2f) / 22f, v = (y - H / 2f) / 22f;               // diamond lattice
                    float d = Mathf.Abs(Mathf.Repeat(u + v, 1f) - 0.5f) * Mathf.Abs(Mathf.Repeat(u - v, 1f) - 0.5f);
                    if (d < 0.012f) c = dark;
                    float r = Mathf.Sqrt((x - W / 2f) * (x - W / 2f) + (y - H / 2f) * (y - H / 2f));
                    if (r > 34 && r < 38) c = cream;                                    // centre ring
                    else if (r <= 34) c = dark;
                }
                float g = 0.85f + 0.15f * Fbm(x * 0.03f, y * 0.03f);                    // wear
                t.SetPixel(x, y, new Color(c.r * g, c.g * g, c.b * g, 1f));
            }
        t.Apply();
        return Save("Tex_CardBack", t);
    }

    static Texture2D Blood(int seed)
    {
        const int N = 256;
        var t = new Texture2D(N, N, TextureFormat.RGBA32, true);
        var rng = new System.Random(seed);
        float ox = (float)rng.NextDouble() * 100f, oy = (float)rng.NextDouble() * 100f;
        var drops = new Vector3[14];
        for (int i = 0; i < drops.Length; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f, d = 0.45f + (float)rng.NextDouble() * 0.4f;
            drops[i] = new Vector3(0.5f + Mathf.Cos(a) * d * 0.5f, 0.5f + Mathf.Sin(a) * d * 0.5f, 0.01f + (float)rng.NextDouble() * 0.025f);
        }
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = x / (float)N, v = y / (float)N;
                float r = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
                float n = Fbm(u * 5f + ox, v * 5f + oy);
                float field = r + (n - 0.5f) * 0.9f;
                float a = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.48f, 0.56f, field));
                foreach (var dp in drops)
                {
                    float dd = Vector2.Distance(new Vector2(u, v), new Vector2(dp.x, dp.y));
                    if (dd < dp.z) a = Mathf.Max(a, Mathf.SmoothStep(1f, 0f, dd / dp.z));
                }
                float rim = Mathf.Clamp01(1f - Mathf.Abs(field - 0.5f) * 12f); // darker dried rim
                float g = Mathf.Lerp(1f, 0.55f, rim) * (0.8f + 0.2f * Fbm(u * 20f + ox, v * 20f));
                t.SetPixel(x, y, new Color(0.32f * g, 0.025f * g, 0.025f * g, a * 0.92f));
            }
        t.Apply();
        return Save("Tex_Blood" + seed, t);
    }

    static Texture2D Beam()
    {
        const int N = 256;
        var t = new Texture2D(N, N, TextureFormat.RGBA32, false);
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = x / (N - 1f), v = y / (N - 1f);                // v=1 top (lamp)
                float half = Mathf.Lerp(0.48f, 0.15f, v);
                float across = Mathf.SmoothStep(1f, 0f, Mathf.Abs(u - 0.5f) / half);
                float along = Mathf.SmoothStep(0f, 1f, (1f - v) * 8f) * Mathf.SmoothStep(0f, 1f, v * 2.2f) * Mathf.Lerp(0.55f, 1f, v);
                float streaks = 0.85f + 0.15f * Mathf.PerlinNoise(u * 18f, 0.5f);
                float a = across * along * streaks;
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        t.Apply();
        return Save("Tex_LightBeam", t);
    }

    static Texture2D Streak()
    {
        const int W = 64, H = 256;
        var t = new Texture2D(W, H, TextureFormat.RGBA32, true);
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = x / (W - 1f), v = y / (H - 1f);
                float cols = Mathf.PerlinNoise(u * 9f, 3.1f);
                float edge = Mathf.SmoothStep(0f, 1f, Mathf.Min(u, 1f - u) * 4f);
                float fade = Mathf.Pow(v, 1.3f) * (0.6f + 0.4f * Mathf.PerlinNoise(u * 5f, v * 3f));
                float a = Mathf.Clamp01(cols * 1.4f - 0.3f) * edge * fade;
                t.SetPixel(x, y, new Color(0.3f, 0.17f, 0.1f, a * 0.75f));
            }
        t.Apply();
        return Save("Tex_RustStreak", t);
    }

    // ---------- materials ----------

    static Material Get(string name, Shader s)
    {
        string p = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (m == null) { m = new Material(s); AssetDatabase.CreateAsset(m, p); }
        m.shader = s;
        return m;
    }

    static Material Opaque(string name, Color c, Texture2D tex, float metallic, float smooth)
    {
        var m = Get(name, lit);
        m.SetColor("_BaseColor", c); m.SetTexture("_BaseMap", tex);
        m.SetFloat("_Metallic", metallic); m.SetFloat("_Smoothness", smooth);
        EditorUtility.SetDirty(m); return m;
    }

    static Material Transparent(string name, Shader s, Color c, Texture2D tex, float smooth, bool additive)
    {
        var m = Get(name, s);
        m.SetColor("_BaseColor", c); m.SetTexture("_BaseMap", tex);
        if (s == lit) { m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", smooth); }
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", additive ? 2f : 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", additive ? (float)BlendMode.One : (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_BlendModePreserveSpecular", 0f); // otherwise invisible parts still shine as a pale square
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.SetFloat("_Cull", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(m); return m;
    }

    static Material Emissive(string name, Color baseC, Color em)
    {
        var m = Opaque(name, baseC, null, 0f, 0.6f);
        m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", em);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        return m;
    }

    // ---------- geometry ----------

    static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, Vector3 euler = default, bool shadows = true)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos; go.transform.localEulerAngles = euler; go.transform.localScale = scale;
        var r = go.GetComponent<Renderer>(); r.sharedMaterial = mat;
        if (!shadows) r.shadowCastingMode = ShadowCastingMode.Off;
        return go;
    }

    static Transform Group(string name, Transform parent)
    {
        var go = new GameObject(name); go.transform.SetParent(parent, false); return go.transform;
    }

    // Flat decal on a horizontal surface (floor / table top).
    static void Decal(Transform p, string name, Vector3 pos, float size, float rot, Material m) =>
        Prim(PrimitiveType.Quad, name, p, pos, new Vector3(size, size, 1f), m, new Vector3(90f, rot, 0f), false);

    public static string Main()
    {
        lit = Shader.Find("Universal Render Pipeline/Lit");
        unlit = Shader.Find("Universal Render Pipeline/Unlit");
        particles = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        var grime = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/Tex_Grime.png");

        var cardTex = CardBack();
        var blood1 = Blood(1); var blood2 = Blood(2); var blood3 = Blood(3);
        var beamTex = Beam();
        var streakTex = Streak();
        var glowTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Sprites/MainMenu/FX/FX_Glow.png");

        var mCard = Opaque("M_CardBack", Color.white, cardTex, 0f, 0.35f);
        var mDeckEdge = Opaque("M_DeckEdge", new Color(0.8f, 0.77f, 0.7f), grime, 0f, 0.2f);
        var mBlood1 = Transparent("M_Blood1", lit, Color.white, blood1, 0.45f, false);
        var mBlood2 = Transparent("M_Blood2", lit, Color.white, blood2, 0.35f, false);
        var mBlood3 = Transparent("M_Blood3", lit, Color.white, blood3, 0.5f, false);
        var mPuddle = Transparent("M_Puddle", lit, new Color(0.08f, 0.09f, 0.1f, 0.85f), blood2, 0.95f, false);
        var mBeam = Transparent("M_LightBeam", unlit, new Color(0.42f, 0.47f, 0.56f, 1f), beamTex, 0f, true);
        var mDust = Transparent("M_Dust", particles, Color.white, glowTex, 0f, true);
        var mStreak = Transparent("M_RustStreak", lit, Color.white, streakTex, 0.2f, false);
        var steel = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_SteelWorn.mat");
        var steelDark = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_SteelDark.mat");
        var rust = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_SteelRust.mat");
        var mRecess = Opaque("M_Recess", new Color(0.16f, 0.17f, 0.19f), grime, 0f, 0.1f);
        var mCamBody = Opaque("M_CctvBody", new Color(0.55f, 0.56f, 0.55f), grime, 0.3f, 0.4f);
        var mLens = Opaque("M_Lens", new Color(0.02f, 0.02f, 0.03f), null, 0.2f, 0.95f);
        var mLed = Emissive("M_CctvLed", new Color(0.3f, 0.02f, 0.02f), new Color(1f, 0.1f, 0.05f) * 6f);
        AssetDatabase.SaveAssets();

        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Lobby.unity", OpenSceneMode.Single);
        var old = GameObject.Find("Dressing"); if (old) Object.DestroyImmediate(old);
        var root = new GameObject("Dressing").transform;
        var cam = Camera.main;

        // --- Table: deck, face-down cards in front of every seat, dried blood ---
        var table = Group("TableProps", root);
        const float top = 0.826f;
        var deck = Group("Deck", table);
        deck.localPosition = new Vector3(0.05f, top, -0.04f); deck.localEulerAngles = new Vector3(0, 17f, 0);
        Prim(PrimitiveType.Cube, "Stack", deck, new Vector3(0, 0.014f, 0), new Vector3(0.085f, 0.028f, 0.119f), mDeckEdge);
        Prim(PrimitiveType.Cube, "TopCard", deck, new Vector3(0, 0.0285f, 0), new Vector3(0.085f, 0.001f, 0.119f), mCard);
        var rng = new System.Random(5);
        for (int seat = 0; seat < 4; seat++)
        {
            float a = seat * Mathf.PI / 2f;
            int count = 2 + seat % 2;
            for (int c = 0; c < count; c++)
            {
                float rr = 0.62f + (float)rng.NextDouble() * 0.06f, spread = ((float)rng.NextDouble() - 0.5f) * 0.32f;
                var pos = new Vector3(Mathf.Sin(a + spread) * rr, top + 0.0006f + c * 0.0012f, Mathf.Cos(a + spread) * rr);
                float rot = a * Mathf.Rad2Deg + ((float)rng.NextDouble() - 0.5f) * 50f;
                Prim(PrimitiveType.Cube, $"Card_{seat}_{c}", table, pos, new Vector3(0.085f, 0.001f, 0.119f), mCard, new Vector3(0, rot, 0));
            }
        }
        for (int c = 0; c < 3; c++) // a few loose cards near the centre
        {
            var pos = new Vector3(((float)rng.NextDouble() - 0.5f) * 0.6f, top + 0.0005f, ((float)rng.NextDouble() - 0.5f) * 0.6f + 0.15f);
            Prim(PrimitiveType.Cube, "LooseCard" + c, table, pos, new Vector3(0.085f, 0.001f, 0.119f), mCard, new Vector3(0, (float)rng.NextDouble() * 360f, 0));
        }
        Decal(table, "Blood_A", new Vector3(-0.35f, top + 0.0003f, 0.3f), 0.55f, 30f, mBlood1);
        Decal(table, "Blood_B", new Vector3(0.45f, top + 0.0003f, -0.2f), 0.35f, 140f, mBlood2);
        Decal(table, "Blood_C", new Vector3(0.1f, top + 0.0003f, 0.62f), 0.25f, 200f, mBlood3);

        // --- Light shaft from the ceiling lamp, always turned toward the fixed camera ---
        var beam = Prim(PrimitiveType.Quad, "LightBeam", root, new Vector3(0, 1.88f, 0), new Vector3(2.7f, 2.1f, 1f), mBeam, default, false);
        var toCam = cam.transform.position - beam.transform.position; toCam.y = 0f;
        beam.transform.rotation = Quaternion.LookRotation(-toCam.normalized);

        // --- Dust drifting through the light ---
        var dustGo = new GameObject("Dust");
        dustGo.transform.SetParent(root, false);
        dustGo.transform.localPosition = new Vector3(0, 1.85f, 0);
        var ps = dustGo.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true; main.prewarm = true; main.startLifetime = 12f; main.startSpeed = 0.015f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.024f);
        main.startColor = new Color(0.85f, 0.9f, 1f, 0.55f);
        main.maxParticles = 200; main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = -0.002f;
        var em = ps.emission; em.rateOverTime = 15f;
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(1.7f, 1.9f, 1.7f);
        var noise = ps.noise; noise.enabled = true; noise.strength = 0.06f; noise.frequency = 0.25f; noise.scrollSpeed = 0.05f;
        var col = ps.colorOverLifetime; col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;
        var pr = dustGo.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = mDust; pr.shadowCastingMode = ShadowCastingMode.Off;

        // Hook beam + dust into the ceiling lamp flicker.
        var flicker = Object.FindAnyObjectByType<CeilingLampFlicker>();
        var fso = new SerializedObject(flicker);
        fso.FindProperty("beam").objectReferenceValue = beam.GetComponent<Renderer>();
        fso.FindProperty("dust").objectReferenceValue = pr;
        fso.FindProperty("beamColor").colorValue = new Color(0.42f, 0.47f, 0.56f, 1f);
        fso.ApplyModifiedPropertiesWithoutUndo();

        // --- Cell bars on the back wall (behind the table) and on the left wall ---
        void Bars(string name, Vector3 center, Quaternion rot, float width, float height)
        {
            var g = Group(name, root);
            g.localPosition = center; g.localRotation = rot;
            Prim(PrimitiveType.Cube, "Recess", g, new Vector3(0, height / 2f, 0.06f), new Vector3(width, height, 0.02f), mRecess);
            int count = Mathf.RoundToInt(width / 0.17f);
            for (int i = 0; i <= count; i++)
            {
                float x = -width / 2f + i * (width / count);
                Prim(PrimitiveType.Cylinder, "Bar" + i, g, new Vector3(x, height / 2f, -0.05f), new Vector3(0.06f, height / 2f, 0.06f), steelDark);
            }
            foreach (float y in new[] { 0.06f, height * 0.45f, height - 0.06f })
                Prim(PrimitiveType.Cube, "Rail", g, new Vector3(0, y, -0.05f), new Vector3(width + 0.08f, 0.06f, 0.05f), rust);
            Prim(PrimitiveType.Cube, "FrameL", g, new Vector3(-width / 2f - 0.05f, height / 2f, -0.02f), new Vector3(0.08f, height, 0.1f), steelDark);
            Prim(PrimitiveType.Cube, "FrameR", g, new Vector3(width / 2f + 0.05f, height / 2f, -0.02f), new Vector3(0.08f, height, 0.1f), steelDark);
            var bl = new GameObject("CellLight"); bl.transform.SetParent(g, false); bl.transform.localPosition = new Vector3(0, height * 0.75f, 0.0f);
            var cl = bl.AddComponent<Light>(); cl.type = LightType.Point; cl.range = 2.2f; cl.intensity = 1.6f; cl.color = new Color(0.45f, 0.55f, 0.7f); cl.shadows = LightShadows.None;
        }
        Bars("Bars_Back", new Vector3(-0.1f, 0f, 4.83f), Quaternion.identity, 2.3f, 2.45f);
        Bars("Bars_Left", new Vector3(-4.83f, 0f, 2.2f), Quaternion.Euler(0, -90f, 0), 2.2f, 2.45f);

        // --- CCTV camera watching the table ---
        var cctv = Group("CCTV", root);
        cctv.localPosition = new Vector3(-4.78f, 2.25f, 3.9f);
        Prim(PrimitiveType.Cube, "WallPlate", cctv, new Vector3(-0.02f, 0, 0), new Vector3(0.04f, 0.18f, 0.12f), steelDark);
        Prim(PrimitiveType.Cylinder, "Arm", cctv, new Vector3(0.12f, 0, 0), new Vector3(0.03f, 0.12f, 0.03f), steelDark, new Vector3(0, 0, 90));
        var head = Group("Head", cctv);
        head.localPosition = new Vector3(0.26f, -0.02f, 0);
        head.LookAt(new Vector3(0, 0.8f, 0));
        Prim(PrimitiveType.Cube, "Body", head, new Vector3(0, 0, 0.05f), new Vector3(0.15f, 0.13f, 0.34f), mCamBody);
        Prim(PrimitiveType.Cube, "Visor", head, new Vector3(0, 0.08f, 0.1f), new Vector3(0.19f, 0.02f, 0.38f), mCamBody);
        Prim(PrimitiveType.Cylinder, "Lens", head, new Vector3(0, -0.005f, 0.23f), new Vector3(0.09f, 0.02f, 0.09f), mLens, new Vector3(90, 0, 0));
        var led = Prim(PrimitiveType.Sphere, "Led", head, new Vector3(0.045f, 0.04f, 0.225f), new Vector3(0.022f, 0.022f, 0.022f), mLed, default, false);
        var blink = led.AddComponent<LedBlink>();
        var bso = new SerializedObject(blink); bso.FindProperty("led").objectReferenceValue = led.GetComponent<Renderer>(); bso.ApplyModifiedPropertiesWithoutUndo();

        // --- Floor: stains, drag smear, drain, puddle under the dripping pipe ---
        var floor = Group("FloorProps", root);
        Decal(floor, "Stain_A", new Vector3(0.7f, 0.003f, -1.25f), 0.9f, 20f, mBlood2);
        Decal(floor, "Stain_B", new Vector3(-1.3f, 0.003f, 0.6f), 0.6f, 110f, mBlood1);
        Prim(PrimitiveType.Quad, "Smear", floor, new Vector3(1.6f, 0.003f, 0.9f), new Vector3(0.35f, 1.4f, 1f), mBlood3, new Vector3(90f, 35f, 0f), false);
        Decal(floor, "Puddle", new Vector3(-3.0f, 0.004f, 4.1f), 1.1f, 0f, mPuddle);
        var drain = Group("Drain", floor);
        drain.localPosition = new Vector3(1.9f, 0f, -1.9f);
        Prim(PrimitiveType.Cube, "Hole", drain, new Vector3(0, 0.002f, 0), new Vector3(0.42f, 0.004f, 0.42f), mRecess);
        for (int i = 0; i < 7; i++)
            Prim(PrimitiveType.Cube, "Slat" + i, drain, new Vector3(-0.18f + i * 0.06f, 0.006f, 0), new Vector3(0.025f, 0.008f, 0.4f), rust);

        // --- Rust streaks running down from the pipes ---
        var walls = Group("WallProps", root);
        foreach (var (x, h) in new[] { (-3.6f, 1.6f), (0.9f, 1.2f), (2.6f, 1.9f), (-2.1f, 0.9f) })
            Prim(PrimitiveType.Quad, "Streak", walls, new Vector3(x, 2.85f - h / 2f, 4.885f), new Vector3(0.35f, h, 1f), mStreak, new Vector3(0, 180f, 0), false);
        foreach (var (z, h) in new[] { (-0.4f, 1.4f), (3.8f, 1.1f) })
            Prim(PrimitiveType.Quad, "Streak", walls, new Vector3(-4.885f, 2.85f - h / 2f, z), new Vector3(0.35f, h, 1f), mStreak, new Vector3(0, -90f, 0), false);

        // --- Stencilled block number next to the door ---
        var font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/VITRO_Font_TTF/VITRO CORE TTF.ttf");
        TextMesh Stencil(string text, Vector3 pos, float size, Color c)
        {
            var go = new GameObject("Stencil_" + text);
            go.transform.SetParent(walls, false);
            go.transform.position = pos; go.transform.rotation = Quaternion.Euler(0, -90f, 0);
            var tm = go.AddComponent<TextMesh>();
            tm.font = font; tm.text = text; tm.fontSize = 120; tm.characterSize = size;
            tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = c;
            go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            return tm;
        }
        Stencil("03", new Vector3(-4.885f, 1.75f, -0.1f), 0.075f, new Color(0.55f, 0.5f, 0.45f, 0.55f));
        Stencil("대기실", new Vector3(-4.885f, 1.2f, -0.1f), 0.022f, new Color(0.55f, 0.5f, 0.45f, 0.5f));

        // --- Room tone (on the BGM group so the 배경음 slider controls it) ---
        var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>("Assets/Audio/DeadFlockMixer.mixer");
        var tone = new GameObject("RoomTone");
        tone.transform.SetParent(root, false);
        var rt = tone.AddComponent<RoomTone>();
        var rso = new SerializedObject(rt); rso.FindProperty("output").objectReferenceValue = mixer.FindMatchingGroups("Master/BGM")[0]; rso.ApplyModifiedPropertiesWithoutUndo();

        // --- Slight surveillance drift on the fixed camera ---
        foreach (var d in cam.GetComponents<CameraDrift>()) Object.DestroyImmediate(d);
        cam.gameObject.AddComponent<CameraDrift>();

        EditorSceneManager.MarkSceneDirty(scene);
        return "saved=" + EditorSceneManager.SaveScene(scene);
    }
}
