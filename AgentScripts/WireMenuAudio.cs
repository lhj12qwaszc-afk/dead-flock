using DeadFlock.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;

public static class WireMenuAudio
{
    const string Dir = "Assets/Audio/MainMenu/";
    const string MixerPath = "Assets/Audio/DeadFlockMixer.mixer";
    const string ScenePath = "Assets/Scenes/MainMenu.unity";

    static AudioClip Clip(string p)
    {
        var c = AssetDatabase.LoadAssetAtPath<AudioClip>(Dir + p);
        if (c == null) throw new System.Exception("Clip not found: " + p);
        return c;
    }

    static void Import(string p, AudioClipLoadType load, AudioCompressionFormat fmt, float quality)
    {
        var imp = (AudioImporter)AssetImporter.GetAtPath(Dir + p);
        var s = imp.defaultSampleSettings;
        s.loadType = load; s.compressionFormat = fmt; s.quality = quality;
        imp.defaultSampleSettings = s;
        imp.loadInBackground = load == AudioClipLoadType.Streaming;
        imp.SaveAndReimport();
    }

    public static string Main()
    {
        // Import settings: BGM streams from disk, short SFX are decompressed in memory.
        Import("BGM/BGM_MainMenu.mp3", AudioClipLoadType.Streaming, AudioCompressionFormat.Vorbis, 0.7f);
        foreach (var n in new[] { "Hover", "Click", "Start", "Settings", "Credits", "Quit" })
            Import($"SFX/SFX_Button_{n}.wav", AudioClipLoadType.DecompressOnLoad, AudioCompressionFormat.ADPCM, 1f);

        var mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
        if (mixer == null) throw new System.Exception("Mixer not found");
        AudioMixerGroup Group(string n) => mixer.FindMatchingGroups("Master/" + n)[0];

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var root = GameObject.Find("MainMenu");
        var audio = root.GetComponent<MainMenuAudio>() ?? root.AddComponent<MainMenuAudio>();

        var so = new SerializedObject(audio);
        so.FindProperty("bgmGroup").objectReferenceValue = Group("BGM");
        so.FindProperty("sfxGroup").objectReferenceValue = Group("SFX");
        so.FindProperty("bgm").objectReferenceValue = Clip("BGM/BGM_MainMenu.mp3");
        void Sfx(string field, string file, float vol)
        {
            var p = so.FindProperty(field);
            p.FindPropertyRelative("clip").objectReferenceValue = Clip("SFX/" + file);
            p.FindPropertyRelative("volume").floatValue = vol;
        }
        Sfx("hover", "SFX_Button_Hover.wav", 0.35f);
        Sfx("start", "SFX_Button_Start.wav", 0.9f);
        Sfx("settings", "SFX_Button_Settings.wav", 1f);
        Sfx("credits", "SFX_Button_Credits.wav", 0.7f);
        Sfx("quit", "SFX_Button_Quit.wav", 0.9f);
        so.ApplyModifiedPropertiesWithoutUndo();

        var ctrl = root.GetComponent<MainMenuController>();
        var cso = new SerializedObject(ctrl);
        cso.FindProperty("menuAudio").objectReferenceValue = audio;
        cso.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);

        var check = new SerializedObject(audio);
        return $"saved={saved} bgmGroup={check.FindProperty("bgmGroup").objectReferenceValue?.name} sfxGroup={check.FindProperty("sfxGroup").objectReferenceValue?.name} " +
               $"bgm={check.FindProperty("bgm").objectReferenceValue?.name} hover={check.FindProperty("hover.clip").objectReferenceValue?.name} " +
               $"quit={check.FindProperty("quit.clip").objectReferenceValue?.name} ctrl.menuAudio={(new SerializedObject(ctrl).FindProperty("menuAudio").objectReferenceValue != null)}";
    }
}
