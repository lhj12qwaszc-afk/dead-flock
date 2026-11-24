using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// Sets up the 4 bird character FBX files exported from Blender (ArtSource/Characters/Assembled/All_Characters.blend):
// Humanoid rig, embedded textures extracted, URP materials.
public static class ImportBirdCharacters
{
    const string Dir = "Assets/Characters/Models";
    static readonly string[] Birds = { "Pigeon", "Crow", "Owl", "Seagull" };

    public static string Run()
    {
        var sb = new StringBuilder();
        AssetDatabase.Refresh();
        foreach (var b in Birds)
        {
            string path = $"{Dir}/{b}.fbx";
            var imp = AssetImporter.GetAtPath(path) as ModelImporter;
            if (imp == null) { sb.AppendLine($"{b}: missing"); continue; }
            imp.animationType = ModelImporterAnimationType.Human;
            imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            imp.importAnimation = false;
            imp.importBlendShapes = false;
            imp.importCameras = false;
            imp.importLights = false;
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            imp.materialLocation = ModelImporterMaterialLocation.InPrefab;
            imp.SaveAndReimport();

            string texDir = $"{Dir}/{b}_Textures";
            if (!AssetDatabase.IsValidFolder(texDir)) AssetDatabase.CreateFolder(Dir, $"{b}_Textures");
            imp.ExtractTextures(texDir);
            AssetDatabase.Refresh();
            imp.SaveAndReimport();

            var avatar = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var smrs = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var bounds = new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in smrs) bounds.Encapsulate(r.bounds);
            int boneCount = smrs.Length > 0 ? smrs.Max(r => r.bones.Length) : 0;
            sb.AppendLine($"{b}: avatar={(avatar != null ? (avatar.isValid + "/" + avatar.isHuman) : "none")} renderers={smrs.Length} bones={boneCount} size={bounds.size} center={bounds.center} mats={string.Join(",", smrs.SelectMany(r => r.sharedMaterials).Select(m => m ? m.shader.name : "null").Distinct())}");
        }
        return sb.ToString();
    }
}
