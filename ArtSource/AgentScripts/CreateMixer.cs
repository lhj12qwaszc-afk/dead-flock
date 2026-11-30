// Creates Assets/Audio/DeadFlockMixer.mixer with groups Master > BGM, SFX, Voice
// and exposes each group's volume as "MasterVolume", "BGMVolume", "SFXVolume", "VoiceVolume".
using UnityEditor;
using UnityEditor.Audio;

const string path = "Assets/Audio/DeadFlockMixer.mixer";
var existing = AssetDatabase.LoadMainAssetAtPath(path);
if (existing != null) AssetDatabase.DeleteAsset(path); // replace a partial/old mixer

var mixer = AudioMixerController.CreateMixerControllerAtPath(path);
var master = mixer.masterGroup;

var exposed = new System.Collections.Generic.List<ExposedAudioParameter>();
void Expose(AudioMixerGroupController g, string name)
{
    var guid = g.GetGUIDForVolume();
    mixer.AddExposedParameter(new AudioGroupParameterPath(g, guid));
    var list = new System.Collections.Generic.List<ExposedAudioParameter>(mixer.exposedParameters);
    for (int i = 0; i < list.Count; i++)
        if (list[i].guid == guid) { var p = list[i]; p.name = name; list[i] = p; }
    mixer.exposedParameters = list.ToArray();
}

Expose(master, "MasterVolume");
foreach (var n in new[] { "BGM", "SFX", "Voice" })
{
    var g = mixer.CreateNewGroup(n, false);
    mixer.AddChildToParent(g, master);
    Expose(g, n + "Volume");
}

EditorUtility.SetDirty(mixer);
AssetDatabase.SaveAssets();

var names = new System.Text.StringBuilder();
foreach (var p in mixer.exposedParameters) names.Append(p.name).Append(' ');
var groups = new System.Text.StringBuilder();
foreach (var g in mixer.FindMatchingGroups("Master")) groups.Append(g.name).Append(' ');
return "created " + path + " | groups: " + groups + "| exposed: " + names;
