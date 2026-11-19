using System.Collections;
using DeadFlock.Settings;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadFlock.UI
{
    /// <summary>
    /// 게임을 켜면 가장 먼저 나오는 화면: 진행자의 환영 방송.
    /// 어두운 화면에 지직거리는 방송 잡음이 깔리고, 진행자의 대사가 한 글자씩 찍힌 뒤 메인 메뉴로 넘어간다.
    /// 아무 키나 누르면 바로 넘어간다. 진행자는 모습 없이 목소리(여기선 글자)로만, 끝까지 친절하게.
    /// </summary>
    public class IntroBroadcast : MonoBehaviour
    {
        [SerializeField] string nextScene = "MainMenu";
        [SerializeField] Text lineText;
        [SerializeField] Text onAirText;
        [SerializeField] Graphic onAirDot;
        [SerializeField] CanvasGroup screen;
        [SerializeField] RawImage noise;
        [SerializeField] Text skipHint;
        [SerializeField] AudioMixerGroup sfxGroup;

        [TextArea] [SerializeField] string[] lines =
        {
            "어서 오세요, 여러분.",
            "오늘도 즐거운 게임이 되길 바랍니다.",
            "부디… 끝까지 살아남으시길.",
        };
        [SerializeField] float charDelay = 0.075f;
        [SerializeField] float lineHold = 1.4f;

        AudioSource staticSrc, tickSrc;
        AudioClip tick;
        Texture2D noiseTex;
        bool leaving;
        float startTime;

        void Awake()
        {
            if (sfxGroup) GameSettings.ApplyAllVolumes(sfxGroup.audioMixer);
            staticSrc = gameObject.AddComponent<AudioSource>();
            staticSrc.clip = MakeStatic(); staticSrc.loop = true; staticSrc.volume = 0f; staticSrc.outputAudioMixerGroup = sfxGroup; staticSrc.Play();
            tickSrc = gameObject.AddComponent<AudioSource>();
            tickSrc.outputAudioMixerGroup = sfxGroup; tickSrc.volume = 0.35f;
            tick = MakeTick();

            noiseTex = new Texture2D(256, 144, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            if (noise) noise.texture = noiseTex;
            lineText.text = "";
            screen.alpha = 0f;
            if (skipHint) skipHint.color = new Color(skipHint.color.r, skipHint.color.g, skipHint.color.b, 0f);
        }

        void Start()
        {
            startTime = Time.unscaledTime;
            StartCoroutine(Run());
        }

        void Update()
        {
            AnimateNoise();
            if (onAirDot) onAirDot.color = new Color(0.9f, 0.1f, 0.08f, Mathf.Repeat(Time.unscaledTime, 1.1f) < 0.65f ? 1f : 0.15f);
            // 글자가 낡은 모니터처럼 아주 조금 떨린다
            var c = lineText.color; c.a = 0.88f + Mathf.PerlinNoise(Time.unscaledTime * 9f, 0.3f) * 0.12f; lineText.color = c;
            if (skipHint && Time.unscaledTime - startTime > 1.5f && !leaving)
            {
                var s = skipHint.color; s.a = Mathf.MoveTowards(s.a, 0.45f, Time.unscaledDeltaTime); skipHint.color = s;
            }
            if (!leaving && AnyPressed()) StartCoroutine(Leave(0.5f));
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Fade(0f, 1f, 1f, 0.22f);
            yield return new WaitForSecondsRealtime(0.6f);
            foreach (var line in lines)
            {
                if (leaving) yield break;
                yield return Type(line);
                yield return new WaitForSecondsRealtime(lineHold);
                if (leaving) yield break;
                lineText.text = "";
                yield return new WaitForSecondsRealtime(0.35f);
            }
            if (!leaving) yield return Leave(1.2f);
        }

        IEnumerator Type(string line)
        {
            for (int i = 1; i <= line.Length; i++)
            {
                if (leaving) yield break;
                lineText.text = line.Substring(0, i);
                char ch = line[i - 1];
                if (!char.IsWhiteSpace(ch)) { tickSrc.pitch = Random.Range(0.85f, 1.15f); tickSrc.PlayOneShot(tick); }
                float d = charDelay * (ch == ',' || ch == '.' || ch == '…' ? 4f : 1f);
                yield return new WaitForSecondsRealtime(d);
            }
        }

        IEnumerator Leave(float time)
        {
            if (leaving) yield break;
            leaving = true;
            yield return Fade(screen.alpha, 0f, time, 0f);
            SceneManager.LoadScene(nextScene);
        }

        IEnumerator Fade(float from, float to, float time, float staticTo)
        {
            float s0 = staticSrc.volume;
            for (float t = 0; t < time; t += Time.unscaledDeltaTime)
            {
                float k = t / time;
                screen.alpha = Mathf.Lerp(from, to, k);
                staticSrc.volume = Mathf.Lerp(s0, staticTo, k);
                yield return null;
            }
            screen.alpha = to; staticSrc.volume = staticTo;
        }

        static bool AnyPressed()
        {
            if (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) return true;
            if (Mouse.current != null && (Mouse.current.leftButton.wasPressedThisFrame || Mouse.current.rightButton.wasPressedThisFrame)) return true;
            if (Gamepad.current != null && (Gamepad.current.buttonSouth.wasPressedThisFrame || Gamepad.current.startButton.wasPressedThisFrame)) return true;
            return false;
        }

        // ---------- 화면 잡음 ----------

        void AnimateNoise()
        {
            if (!noiseTex || Time.frameCount % 2 != 0) return;
            var px = noiseTex.GetPixels32();
            int w = noiseTex.width;
            int band = Random.Range(0, noiseTex.height);
            for (int i = 0; i < px.Length; i++)
            {
                int y = i / w;
                byte v = (byte)Random.Range(0, 255);
                byte a = (byte)(Mathf.Abs(y - band) < 3 ? 40 : (y % 2 == 0 ? 11 : 5)); // 지나가는 띠 + 주사선
                px[i] = new Color32(v, v, v, a);
            }
            noiseTex.SetPixels32(px);
            noiseTex.Apply(false);
        }

        // ---------- 소리 (코드로 만듦) ----------

        static AudioClip MakeStatic()
        {
            const int rate = 44100; int n = rate * 3;
            var d = new float[n];
            var r = new System.Random(7);
            float lp = 0f, hum;
            for (int i = 0; i < n; i++)
            {
                float white = (float)(r.NextDouble() * 2 - 1);
                lp += (white - lp) * 0.35f;
                hum = Mathf.Sin(2 * Mathf.PI * 60f * i / rate) * 0.25f + Mathf.Sin(2 * Mathf.PI * 120f * i / rate) * 0.1f;
                float crackle = r.NextDouble() < 0.0008 ? (float)(r.NextDouble() * 2 - 1) * 0.8f : 0f;
                d[i] = (lp * 0.35f + hum * 0.3f + crackle) * 0.6f;
            }
            var c = AudioClip.Create("BroadcastStatic", n, 1, rate, false); c.SetData(d, 0); return c;
        }

        static AudioClip MakeTick()
        {
            const int rate = 44100; int n = rate / 40;
            var d = new float[n];
            var r = new System.Random(3);
            for (int i = 0; i < n; i++)
            {
                float env = Mathf.Exp(-i / (rate * 0.004f));
                d[i] = ((float)(r.NextDouble() * 2 - 1) * 0.5f + Mathf.Sin(2 * Mathf.PI * 1800f * i / rate) * 0.5f) * env * 0.6f;
            }
            var c = AudioClip.Create("Tick", n, 1, rate, false); c.SetData(d, 0); return c;
        }
    }
}
