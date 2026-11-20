using System.Collections;
using UnityEngine;
using UnityEngine.Audio;

namespace DeadFlock.Lobby
{
    /// <summary>
    /// 대기실 붉은 경고등. 전원 준비 시 처음엔 느리게, 점점 빠르게 깜빡이며
    /// 낮은 웅웅거리는 기계음이 함께 나고, 시작 직전에 소리가 서서히 줄어든다.
    /// </summary>
    public class WarningLight : MonoBehaviour
    {
        [SerializeField] Light lamp;
        [SerializeField] Renderer bulb;
        [SerializeField] Color emission = new Color(1f, 0.08f, 0.04f);
        [SerializeField] float onIntensity = 7f;
        [SerializeField] float onEmission = 6f;

        [Header("Sequence")]
        [SerializeField] float duration = 8f;
        [SerializeField] float startInterval = 1.2f;
        [SerializeField] float endInterval = 0.12f;

        [Header("Hum")]
        [SerializeField] AudioMixerGroup output;
        [SerializeField, Range(0f, 1f)] float humVolume = 0.8f;
        [SerializeField] float humFadeIn = 1f;
        [SerializeField] float humFadeOut = 2f;

        AudioSource hum;
        Material bulbMat;
        Coroutine running;

        public bool IsRunning => running != null;
        public float Duration => duration;

        void Awake()
        {
            if (bulb) bulbMat = bulb.material;
            hum = gameObject.AddComponent<AudioSource>();
            hum.clip = CreateHumClip();
            hum.loop = true;
            hum.playOnAwake = false;
            hum.spatialBlend = 0f;
            hum.outputAudioMixerGroup = output;
            SetLit(0f);
        }

        /// <summary>점멸을 시작하고, 끝나면 onFinished를 부른다.</summary>
        public void Play(System.Action onFinished)
        {
            Stop();
            running = StartCoroutine(Sequence(onFinished));
        }

        public void Stop()
        {
            if (running != null) StopCoroutine(running);
            running = null;
            hum.Stop();
            SetLit(0f);
        }

        IEnumerator Sequence(System.Action onFinished)
        {
            hum.volume = 0f;
            hum.Play();
            float t = 0f;
            float phase = 0f;
            while (t < duration)
            {
                float k = t / duration;
                // 간격이 처음엔 길고 점점 짧아진다 (지수적으로 줄여 가속감을 준다).
                float interval = Mathf.Lerp(startInterval, endInterval, k * k);
                phase += Time.deltaTime / interval;
                float wave = Mathf.Repeat(phase, 1f) < 0.5f ? 1f : 0f;
                SetLit(Mathf.MoveTowards(currentLit, wave, Time.deltaTime * 18f));

                float fadeIn = Mathf.Clamp01(t / humFadeIn);
                float fadeOut = Mathf.Clamp01((duration - t) / humFadeOut);
                hum.volume = humVolume * fadeIn * fadeOut;
                hum.pitch = 1f + 0.06f * k;

                t += Time.deltaTime;
                yield return null;
            }
            hum.Stop();
            SetLit(1f);
            running = null;
            onFinished?.Invoke();
        }

        /// <summary>게임 방 연출용: 점멸 순서 없이 밝기(0~1)를 직접 정한다.</summary>
        public void SetManual(float v) { if (running != null) { StopCoroutine(running); running = null; hum.Stop(); } SetLit(Mathf.Clamp01(v)); }

        float currentLit;

        void SetLit(float v)
        {
            currentLit = v;
            if (lamp) lamp.intensity = onIntensity * v;
            if (bulbMat)
            {
                bulbMat.SetColor("_EmissionColor", emission * (0.05f + onEmission * v));
                bulbMat.SetColor("_BaseColor", Color.Lerp(new Color(0.25f, 0.03f, 0.02f), emission, v));
            }
        }

        /// <summary>낮게 진동하는 기계음 (4초 길이, 이음새 없이 반복되도록 주파수를 맞춤).</summary>
        static AudioClip CreateHumClip()
        {
            const int rate = 44100;
            const float seconds = 4f;
            int n = (int)(rate * seconds);
            var data = new float[n];
            var rng = new System.Random(7);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float s = Mathf.Sin(2f * Mathf.PI * 55f * t) * 0.55f
                        + Mathf.Sin(2f * Mathf.PI * 110f * t) * 0.25f
                        + Mathf.Sin(2f * Mathf.PI * 165f * t) * 0.10f
                        + Mathf.Sin(2f * Mathf.PI * 41.25f * t) * 0.20f;
                float wobble = 0.8f + 0.2f * Mathf.Sin(2f * Mathf.PI * 0.5f * t);
                lp += ((float)rng.NextDouble() * 2f - 1f - lp) * 0.02f; // 낮은 잡음(덜컹거림)
                data[i] = (s * wobble + lp * 0.6f) * 0.45f;
            }
            var clip = AudioClip.Create("WarningHum", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
