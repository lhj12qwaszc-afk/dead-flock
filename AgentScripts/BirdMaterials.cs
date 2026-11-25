using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// Builds URP Lit materials for the bird FBX files from their extracted textures and remaps the FBX materials to them.
public static class BirdMaterials
{
    const string Dir = "Assets/Characters/Models";
    const string MatDir = "Assets/Characters/Materials";
    static readonly string[] Birds = { "Pigeon", "Crow", "Owl", "Seagull" };

    public static string Run()
    {
        var sb = new StringBuilder();
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Characters", "Materials");
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        foreach (var b in Birds)
        {
            string fbx = $"{Dir}/{b}.fbx";
            // normal maps
            foreach (var role in new[] { "Body", "Head", "Boot", "Patch" })
            {
                string np = $"{Dir}/{b}_Textures/{b}_{role}_Normal.png";
                if (AssetImporter.GetAtPath(np) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap)
                { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
            }
            var imp = (ModelImporter)AssetImporter.GetAtPath(fbx);
            // clear old remaps so we read the original source material names
            foreach (var kv in imp.GetExternalObjectMap().Where(k => k.Key.type == typeof(Material)).ToList())
                imp.RemoveRemap(kv.Key);
            imp.SaveAndReimport();
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            var map = new Dictionary<string, string>(); // source material -> role
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                string role = r.name.Contains("Head") ? "Head" : r.name.Contains("Boot") ? "Boot" : r.name.Contains("Patch") ? "Patch" : "Body";
                foreach (var m in r.sharedMaterials) if (m) map[m.name] = role;
            }
            foreach (var kv in map)
            {
                string mp = $"{MatDir}/{b}_{kv.Value}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(mp);
                if (mat == null) { mat = new Material(lit); AssetDatabase.CreateAsset(mat, mp); }
                var bc = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{b}_Textures/{b}_{kv.Value}_BaseColor.png");
                var nm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{b}_Textures/{b}_{kv.Value}_Normal.png");
                mat.SetTexture("_BaseMap", bc);
                // 이름표 천은 죄수복과 비슷한 어두운 색으로 (흰 글자가 잘 보이게)
                mat.SetColor("_BaseColor", kv.Value == "Patch" ? new Color(0.24f, 0.25f, 0.27f) : Color.white);
                if (nm) { mat.SetTexture("_BumpMap", nm); mat.EnableKeyword("_NORMALMAP"); }
                mat.SetFloat("_Smoothness", kv.Value == "Head" ? 0.35f : 0.2f);
                mat.SetFloat("_BumpScale", kv.Value == "Body" ? 0.45f : 1f);   // 옷 주름 요철을 약하게
                mat.SetFloat("_Metallic", 0f);
                EditorUtility.SetDirty(mat);
                imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), mat);
                sb.Append($"{b}:{kv.Key}->{kv.Value}(tex={(bc != null)},nrm={(nm != null)}) ");
            }
            imp.SaveAndReimport();
            sb.AppendLine();
        }
        AssetDatabase.SaveAssets();
        return sb.ToString();
    }
}
