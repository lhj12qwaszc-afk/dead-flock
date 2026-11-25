using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace DeadFlock.GameRoom
{
    /// <summary>
    /// 진행자 목소리. Resources/HostVoice 의 녹음 파일을 이름(키)으로 찾아 재생한다.
    /// 맨 목소리에 낮은 음 + 방송 스피커(좁은 음역, 살짝 찌그러짐) + 방 울림을 입힌다.
    /// 파일이 없는 키는 조용히 넘어간다(글자만 나옴).
    /// </summary>
    public class HostVoice : MonoBehaviour
    {
        public const string Wait = "01_wait", Start_ = "02_start", YourTurn = "03_your_turn", Targeted = "04_targeted",
            Refuse = "05_refuse", Safe = "06_safe", Danger = "07_danger", Rare = "08_rare", Special = "09_special",
            Survive = "10_survive", Wrong = "11_wrong", Out = "12_out", MeOut = "13_me_out", WinMe = "14_win_me", WinOther = "15_win_other";

        AudioSource src;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();

        public static HostVoice Create(GameObject owner, AudioMixerGroup group)
        {
            var go = new GameObject("HostVoice");
            go.transform.SetParent(owner.transform, false);
            var v = go.AddComponent<HostVoice>();
            v.src = go.AddComponent<AudioSource>();
            v.src.playOnAwake = false; v.src.spatialBlend = 0f; v.src.volume = 1f;
            v.src.pitch = 0.9f;                                   // 낮고 느리게
            v.src.outputAudioMixerGroup = group;
            go.AddComponent<AudioHighPassFilter>().cutoffFrequency = 320f;   // 천장 스피커 느낌: 저음·고음을 깎는다
            go.AddComponent<AudioLowPassFilter>().cutoffFrequency = 3800f;
            go.AddComponent<AudioDistortionFilter>().distortionLevel = 0.25f;
            var rv = go.AddComponent<AudioReverbFilter>();
            rv.reverbPreset = AudioReverbPreset.Room;
            foreach (var c in Resources.LoadAll<AudioClip>("HostVoice")) v.clips[c.name] = c;
            return v;
        }

        public void Play(string key)
        {
            if (string.IsNullOrEmpty(key) || !src || !clips.TryGetValue(key, out var c)) return;
            src.Stop();                 // 앞 대사가 남아 있으면 끊고 새 대사
            src.clip = c;
            src.Play();
        }
    }
}
