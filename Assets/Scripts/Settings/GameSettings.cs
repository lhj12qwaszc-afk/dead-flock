using UnityEngine;
using UnityEngine.Audio;

namespace DeadFlock.Settings
{
    /// <summary>믹서에 노출된 볼륨 이름과 같다 (MasterVolume, BGMVolume ...).</summary>
    public enum VolumeChannel { Master, BGM, SFX, Voice }

    /// <summary>
    /// 플레이어 설정을 PlayerPrefs에 저장하고 실제 게임에 적용한다.
    /// 볼륨(0~1), 전체 화면, 해상도, 고개 기울이기 키.
    /// </summary>
    public static class GameSettings
    {
        const string Prefix = "DeadFlock.";
        const string FullscreenKey = Prefix + "Fullscreen";
        const string ResWKey = Prefix + "ResWidth";
        const string ResHKey = Prefix + "ResHeight";
        const string HeadTiltKey = Prefix + "Bind.HeadTilt";

        public const string DefaultHeadTiltBinding = "<Keyboard>/q";

        static string VolumeKey(VolumeChannel c) => Prefix + "Volume." + c;

        // ---------- 볼륨 ----------

        public static float DefaultVolume(VolumeChannel c) => c == VolumeChannel.BGM ? 0.8f : 1f;

        public static float GetVolume(VolumeChannel c) => PlayerPrefs.GetFloat(VolumeKey(c), DefaultVolume(c));

        public static void SetVolume(AudioMixer mixer, VolumeChannel c, float value)
        {
            value = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(VolumeKey(c), value);
            ApplyVolume(mixer, c, value);
        }

        public static void ApplyVolume(AudioMixer mixer, VolumeChannel c, float value)
        {
            if (mixer != null) mixer.SetFloat(c + "Volume", ToDecibel(value));
        }

        /// <summary>저장된 볼륨을 믹서에 모두 적용한다. 믹서는 Awake가 아닌 Start 이후에 호출해야 반영된다.</summary>
        public static void ApplyAllVolumes(AudioMixer mixer)
        {
            foreach (VolumeChannel c in System.Enum.GetValues(typeof(VolumeChannel)))
                ApplyVolume(mixer, c, GetVolume(c));
        }

        /// <summary>0~1 슬라이더 값을 귀에 자연스러운 dB 값으로 바꾼다 (0이면 완전 음소거).</summary>
        static float ToDecibel(float v) => v <= 0.0001f ? -80f : Mathf.Log10(v) * 20f;

        // ---------- 화면 ----------

        public static bool GetFullscreen() => PlayerPrefs.GetInt(FullscreenKey, 1) == 1;

        public static void SetFullscreen(bool on)
        {
            PlayerPrefs.SetInt(FullscreenKey, on ? 1 : 0);
            Screen.fullScreenMode = on ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
        }

        public static Vector2Int GetResolution()
        {
            var cur = Screen.currentResolution;
            return new Vector2Int(PlayerPrefs.GetInt(ResWKey, cur.width), PlayerPrefs.GetInt(ResHKey, cur.height));
        }

        public static void SetResolution(int width, int height)
        {
            PlayerPrefs.SetInt(ResWKey, width);
            PlayerPrefs.SetInt(ResHKey, height);
            Screen.SetResolution(width, height, GetFullscreen() ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }

        // ---------- 키 ----------

        public static string HeadTiltBinding
        {
            get => PlayerPrefs.GetString(HeadTiltKey, DefaultHeadTiltBinding);
            set => PlayerPrefs.SetString(HeadTiltKey, value);
        }

        // ---------- 공통 ----------

        public static void Save() => PlayerPrefs.Save();

        /// <summary>모든 설정을 처음 값으로 되돌리고 바로 적용한다.</summary>
        public static void ResetToDefaults(AudioMixer mixer)
        {
            foreach (VolumeChannel c in System.Enum.GetValues(typeof(VolumeChannel)))
                PlayerPrefs.DeleteKey(VolumeKey(c));
            PlayerPrefs.DeleteKey(FullscreenKey);
            PlayerPrefs.DeleteKey(ResWKey);
            PlayerPrefs.DeleteKey(ResHKey);
            PlayerPrefs.DeleteKey(HeadTiltKey);
            ApplyAllVolumes(mixer);
            ApplyDisplay();
            Save();
        }

        static void ApplyDisplay()
        {
            var r = GetResolution();
            Screen.SetResolution(r.x, r.y, GetFullscreen() ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }

        /// <summary>게임을 켤 때 저장된 화면 설정을 적용한다 (에디터에서는 건너뜀).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ApplyDisplayOnBoot()
        {
            if (Application.isEditor) return;
            if (PlayerPrefs.HasKey(FullscreenKey) || PlayerPrefs.HasKey(ResWKey)) ApplyDisplay();
        }
    }
}
