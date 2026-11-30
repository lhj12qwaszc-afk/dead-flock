using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// 11/30: 회복 카드 그림(Card_Heal.png)을 다른 카드와 같은 가져오기 설정으로 맞추고,
// GameRoom 장면의 CardTable.faceTextures 맨 뒤(CardKind.Heal 자리)에 넣는다.
public static class AddHealCard
{
    public static string Run()
    {
        const string safe = "Assets/Textures/Cards/Card_Safe.png", heal = "Assets/Textures/Cards/Card_Heal.png";
        AssetDatabase.ImportAsset(heal, ImportAssetOptions.ForceSynchronousImport);
        var src = (TextureImporter)AssetImporter.GetAtPath(safe);
        var dst = (TextureImporter)AssetImporter.GetAtPath(heal);
        if (dst == null) return "Card_Heal.png 없음";
        var settings = new TextureImporterSettings(); src.ReadTextureSettings(settings); dst.SetTextureSettings(settings);
        dst.maxTextureSize = src.maxTextureSize; dst.textureCompression = src.textureCompression;
        dst.SaveAndReimport();

        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(heal);
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/GameRoom.unity");
        var table = Object.FindAnyObjectByType<DeadFlock.GameRoom.CardTable>();
        if (!table) return "CardTable 없음";
        var so = new SerializedObject(table);
        var arr = so.FindProperty("faceTextures");
        int heIdx = (int)DeadFlock.Cards.CardKind.Heal;
        if (arr.arraySize <= heIdx) arr.arraySize = heIdx + 1;
        arr.GetArrayElementAtIndex(heIdx).objectReferenceValue = tex;
        so.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        return "ok: faceTextures=" + string.Join(",", Enumerable.Range(0, arr.arraySize).Select(i => arr.GetArrayElementAtIndex(i).objectReferenceValue ? arr.GetArrayElementAtIndex(i).objectReferenceValue.name : "null"));
    }
}
