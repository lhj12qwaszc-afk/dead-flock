using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Moves the settings UI images from Assets/Settings into Assets/Sprites/Settings/<group>
// and imports them as UI sprites.
public static class OrganizeSettingsSprites
{
    const string Src = "Assets/Settings/";
    const string Dst = "Assets/Sprites/Settings/";

    static readonly Dictionary<string, string> Group = new Dictionary<string, string>
    {
        { "Settings_Panel_BG", "Panel" }, { "Settings_TitlePlate", "Panel" },
        { "Slider_Track", "Slider" }, { "Slider_Fill", "Slider" }, { "Slider_Handle", "Slider" },
        { "Toggle_Off", "Toggle" }, { "Toggle_On", "Toggle" },
        { "Dropdown_Box", "Dropdown" }, { "Dropdown_List", "Dropdown" },
        { "KeySlot_Normal", "KeyBind" }, { "KeySlot_Waiting", "KeyBind" },
        { "SmallBtn_Normal", "Buttons" }, { "SmallBtn_Selected", "Buttons" },
    };

    public static string Main()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
        var log = new List<string>();
        foreach (var kv in Group)
        {
            string from = Src + kv.Key + ".png";
            string to = Dst + kv.Value + "/" + kv.Key + ".png";
            if (AssetDatabase.LoadMainAssetAtPath(from) != null)
            {
                string err = AssetDatabase.MoveAsset(from, to);
                if (!string.IsNullOrEmpty(err)) { log.Add("ERR " + kv.Key + ": " + err); continue; }
            }
            var imp = (TextureImporter)AssetImporter.GetAtPath(to);
            if (imp == null) { log.Add("MISSING " + to); continue; }
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = false;
            imp.maxTextureSize = 2048;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
            var sp = AssetDatabase.LoadAssetAtPath<Sprite>(to);
            log.Add(kv.Key + " -> " + kv.Value + " " + (sp != null ? sp.rect.size.ToString() : "no sprite"));
        }
        if (AssetDatabase.IsValidFolder("Assets/Settings") && AssetDatabase.FindAssets("", new[] { "Assets/Settings" }).Length == 0)
            AssetDatabase.DeleteAsset("Assets/Settings");
        return string.Join("\n", log);
    }
}
