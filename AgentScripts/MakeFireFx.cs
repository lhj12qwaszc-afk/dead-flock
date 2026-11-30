using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// 11/30: 일반 처형 '새 구이'용 입자 재질을 만든다.
// - Assets/Textures/FX/SoftDot.png : 가장자리가 부드러운 둥근 점
// - Assets/Materials/FX/Fire_Additive.mat (더하기 섞기: 불길) / Smoke_Alpha.mat (보통 섞기: 연기·탄 깃털)
// 둘 다 URP 'Particles/Unlit' 셰이더. 장면에서 재질을 참조해야 빌드에도 셰이더가 들어간다.
// 마지막으로 GameRoom 장면의 ExecutionDirector.fireMat / smokeMat 에 연결한다.
public static class MakeFireFx
{
    public static string Run()
    {
        Directory.CreateDirectory("Assets/Textures/FX"); Directory.CreateDirectory("Assets/Materials/FX");
        const string texPath = "Assets/Textures/FX/SoftDot.png";
        const int N = 128;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - d); a = a * a * (3f - 2f * a);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        File.WriteAllBytes(texPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceSynchronousImport);
        var ti = (TextureImporter)AssetImporter.GetAtPath(texPath);
        ti.alphaIsTransparency = true; ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Clamp; ti.SaveAndReimport();
        var dot = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (!sh) return "URP Particles/Unlit 셰이더 없음";
        var fire = MakeMat("Assets/Materials/FX/Fire_Additive.mat", sh, dot, additive: true);
        var smoke = MakeMat("Assets/Materials/FX/Smoke_Alpha.mat", sh, dot, additive: false);
        AssetDatabase.SaveAssets();

        var scene = EditorSceneManager.OpenScene("Assets/Scenes/GameRoom.unity");
        var ed = Object.FindAnyObjectByType<DeadFlock.GameRoom.ExecutionDirector>();
        if (!ed) return "ExecutionDirector 없음";
        var so = new SerializedObject(ed);
        so.FindProperty("fireMat").objectReferenceValue = fire;
        so.FindProperty("smokeMat").objectReferenceValue = smoke;
        so.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        return "ok";
    }

    static Material MakeMat(string path, Shader sh, Texture2D tex, bool additive)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh;
        m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Surface", 1f);                       // 투명
        m.SetFloat("_Blend", additive ? 2f : 0f);         // 2 = 더하기, 0 = 보통
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", (float)CullMode.Off);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        m.SetOverrideTag("RenderType", "Transparent");
        EditorUtility.SetDirty(m);
        return m;
    }
}
