using System.Collections;
using UnityEngine;
using DeadFlock.Settings;
using UnityEngine.Audio;

namespace DeadFlock.UI
{
    /// <summary>
    /// 메인 메뉴 배경음과 버튼 효과음.
    /// BGM은 서서히 커지고, 게임 시작 시 서서히 줄어든다.
    /// 효과음은 파일마다 크기가 달라 클립별 볼륨으로 맞춘다.
    /// </summary>
    public class MainMenuAudio : MonoBehaviour
    {
        [System.Serializable]
        public struct Sfx
        {
            public AudioClip clip;
            [Range(0f, 1f)] public float volume;
        }

        [Header("Mixer")]
        [SerializeField] AudioMixerGroup bgmGroup;
        [SerializeField] AudioMixerGroup sfxGroup;

        [Header("BGM")]
        [SerializeField] AudioClip bgm;
        [SerializeField, Range(0f, 1f)] float bgmVolume = 0.6f;
        [SerializeField] float bgmFadeIn = 2.5f;

        [Header("SFX")]
        public Sfx hover = new Sfx { volume = 0.35f };
        public Sfx start = new Sfx { volume = 0.9f };
        public Sfx settings = new Sfx { volume = 1f };
        public Sfx credits = new Sfx { volume = 0.7f };
        public Sfx quit = new Sfx { volume = 0.9f };
        public Sfx click = new Sfx { volume = 0.8f };

        AudioSource bgmSource;
        AudioSource sfxSource;
        Coroutine fade;

        void Awake()
        {
            bgmSource = gameObject.AddComponent<AudioSource>();
            bgmSource.outputAudioMixerGroup = bgmGroup;
            bgmSource.clip = bgm;
            bgmSource.loop = true;
            bgmSource.playOnAwake = false;
            bgmSource.spatialBlend = 0f;
            bgmSource.volume = 0f;

            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.outputAudioMixerGroup = sfxGroup;
            sfxSource.playOnAwake = false;
            sfxSource.spatialBlend = 0f;
        }

        void Start()
        {
            // 저장된 볼륨 설정을 믹서에 적용 (믹서 값은 Awake에서는 반영되지 않아 Start에서 한다).
            if (sfxGroup != null) GameSettings.ApplyAllVolumes(sfxGroup.audioMixer);

            if (bgm == null) return;
            bgmSource.Play();
            FadeBgm(bgmVolume, bgmFadeIn);
        }

        public void Play(Sfx s)
        {
            if (s.clip != null) sfxSource.PlayOneShot(s.clip, s.volume);
        }

        public void PlayHover() => Play(hover);

        /// <summary>BGM을 target 볼륨까지 duration초 동안 바꾼다.</summary>
        public void FadeBgm(float target, float duration)
        {
            if (fade != null) StopCoroutine(fade);
            fade = StartCoroutine(FadeRoutine(target, duration));
        }

        IEnumerator FadeRoutine(float target, float duration)
        {
            float from = bgmSource.volume;
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                bgmSource.volume = Mathf.Lerp(from, target, t / duration);
                yield return null;
            }
            bgmSource.volume = target;
            if (target <= 0f) bgmSource.Stop();
            fade = null;
        }
    }
}
