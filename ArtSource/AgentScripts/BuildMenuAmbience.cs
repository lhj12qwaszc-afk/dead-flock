using DeadFlock.UI.Ambience;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Adds the moving main-menu ambience: breathing/parallax background, flickering lights,
// blinking CCTV light and floating dust. Safe to re-run (rebuilds the FX objects).
public static class BuildMenuAmbience
{
    const string GlowPath = "Assets/Sprites/MainMenu/FX/FX_Glow.png";

    static Sprite MakeGlowSprite()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Sprites/MainMenu/FX"))
            AssetDatabase.CreateFolder("Assets/Sprites/MainMenu", "FX");
        const int N = 256;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        var px = new Color32[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                float r = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                float a = Mathf.Pow(1f - r, 2.2f); // soft falloff, fully clear at the edge
                px[y * N + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        tex.SetPixels32(px);
        System.IO.File.WriteAllBytes(GlowPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(GlowPath);
        var imp = (TextureImporter)AssetImporter.GetAtPath(GlowPath);
        imp.textureType = TextureImporterType.Sprite;
        imp.alphaIsTransparency = true;
        imp.mipmapEnabled = false;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(GlowPath);
    }

    static Image Glow(Transform parent, string name, Sprite s, Vector2 anchor, Vector2 size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.layer = LayerMask.NameToLayer("UI");
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.sizeDelta = size;
        rt.anchoredPosition = Vector2.zero;
        var img = go.GetComponent<Image>();
        img.sprite = s; img.color = color; img.raycastTarget = false;
        return img;
    }

    static void SetArray(SerializedObject so, string name, Object[] objs)
    {
        var p = so.FindProperty(name); p.arraySize = objs.Length;
        for (int i = 0; i < objs.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = objs[i];
    }

    static void SetFloats(SerializedObject so, string name, float[] v)
    {
        var p = so.FindProperty(name); p.arraySize = v.Length;
        for (int i = 0; i < v.Length; i++) p.GetArrayElementAtIndex(i).floatValue = v[i];
    }

    public static string Main()
    {
        var glow = MakeGlowSprite();
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Single);
        var canvas = GameObject.Find("MainMenu");
        var bg = canvas.transform.Find("Background");

        // Clean previous runs.
        foreach (var n in new[] { "FX" }) { var o = bg.Find(n); if (o) Object.DestroyImmediate(o.gameObject); }
        var oldDust = canvas.transform.Find("Dust"); if (oldDust) Object.DestroyImmediate(oldDust.gameObject);
        foreach (var c in bg.GetComponents<BackgroundMotion>()) Object.DestroyImmediate(c);

        // FX live inside the background so they move with it. Anchors are positions on the picture.
        var fx = new GameObject("FX", typeof(RectTransform));
        fx.layer = LayerMask.NameToLayer("UI");
        var fxrt = (RectTransform)fx.transform;
        fxrt.SetParent(bg, false);
        fxrt.anchorMin = Vector2.zero; fxrt.anchorMax = Vector2.one; fxrt.offsetMin = fxrt.offsetMax = Vector2.zero;

        // Ceiling lamp + the pool of light it throws on the table.
        var ceil = Glow(fx.transform, "Glow_CeilingLamp", glow, new Vector2(0.505f, 0.955f), new Vector2(640, 300), new Color(0.82f, 0.9f, 1f, 0.5f));
        var cone = Glow(fx.transform, "Glow_LightCone", glow, new Vector2(0.5f, 0.72f), new Vector2(520, 620), new Color(0.75f, 0.85f, 1f, 0.10f));
        var pool = Glow(fx.transform, "Glow_TablePool", glow, new Vector2(0.5f, 0.43f), new Vector2(980, 240), new Color(0.8f, 0.88f, 1f, 0.14f));
        // Red wall lamp + the red wash on the wall around it.
        var red = Glow(fx.transform, "Glow_RedLamp", glow, new Vector2(0.865f, 0.855f), new Vector2(330, 330), new Color(1f, 0.12f, 0.08f, 0.55f));
        var wash = Glow(fx.transform, "Glow_RedWash", glow, new Vector2(0.87f, 0.72f), new Vector2(760, 820), new Color(1f, 0.1f, 0.06f, 0.16f));
        // CCTV recording light.
        var led = Glow(fx.transform, "Glow_CctvLed", glow, new Vector2(0.243f, 0.923f), new Vector2(34, 34), new Color(1f, 0.15f, 0.1f, 1f));

        var f1 = ceil.gameObject.AddComponent<LightFlicker>();
        var s1 = new SerializedObject(f1);
        SetArray(s1, "targets", new Object[] { ceil, cone, pool });
        SetFloats(s1, "baseAlpha", new[] { 0.5f, 0.10f, 0.14f });
        s1.FindProperty("dropoutChance").floatValue = 0.14f;
        s1.ApplyModifiedPropertiesWithoutUndo();

        var f2 = red.gameObject.AddComponent<LightFlicker>();
        var s2 = new SerializedObject(f2);
        SetArray(s2, "targets", new Object[] { red, wash });
        SetFloats(s2, "baseAlpha", new[] { 0.55f, 0.16f });
        s2.FindProperty("jitter").floatValue = 0.2f;
        s2.FindProperty("jitterSpeed").floatValue = 5f;
        s2.FindProperty("dropoutChance").floatValue = 0.06f;
        s2.FindProperty("dropoutLevel").floatValue = 0.35f;
        s2.ApplyModifiedPropertiesWithoutUndo();

        var b = led.gameObject.AddComponent<BlinkLight>();
        var sb = new SerializedObject(b);
        sb.FindProperty("target").objectReferenceValue = led;
        sb.ApplyModifiedPropertiesWithoutUndo();

        // Background breathing + mouse parallax.
        bg.gameObject.AddComponent<BackgroundMotion>();

        // Dust floats over the room but under the logo and buttons.
        var dust = new GameObject("Dust", typeof(RectTransform));
        dust.layer = LayerMask.NameToLayer("UI");
        var drt = (RectTransform)dust.transform;
        drt.SetParent(canvas.transform, false);
        drt.anchorMin = Vector2.zero; drt.anchorMax = Vector2.one; drt.offsetMin = drt.offsetMax = Vector2.zero;
        drt.SetSiblingIndex(bg.GetSiblingIndex() + 1);
        var dm = dust.AddComponent<DustMotes>();
        var sd = new SerializedObject(dm);
        sd.FindProperty("dotSprite").objectReferenceValue = glow;
        sd.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        return $"saved={saved} glow={(glow != null)} order=" + string.Join(",", System.Linq.Enumerable.Select(System.Linq.Enumerable.Range(0, canvas.transform.childCount), i => canvas.transform.GetChild(i).name));
    }
}
