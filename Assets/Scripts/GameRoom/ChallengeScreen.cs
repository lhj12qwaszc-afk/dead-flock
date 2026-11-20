using System;
using System.Collections;
using DeadFlock.Cards;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UI;

namespace DeadFlock.GameRoom
{
    /// <summary>
    /// 특수 카드 진실·거짓 도전 화면 (기획 124~130번). 낡은 보안 시설 CRT 단말기처럼 생긴 창.
    /// - 발언 단계(30초): 발언자에게만 비밀 카드 그림, 주장 버튼 3개(깃털·못·해골 그림) + '발언 종료'
    /// - 답변 단계(15초): 모두에게 주장 표시, 답변자에게만 '진실 / 거짓'. 마지막 5초는 붉은 숫자 + 경고음
    /// - 결과: 정답이면 화면 전체 녹색, 오답·시간 초과면 붉은색 → 2초 → 가운데 빛줄기로 줄어들며 꺼짐 + 짧은 전자음
    /// 진행 규칙과 시간은 CardTable이 맡고, 이 클래스는 보여 주기만 한다.
    /// </summary>
    public class ChallengeScreen : MonoBehaviour
    {
        static readonly Color Green = new Color(0.36f, 1f, 0.5f);
        static readonly Color Dim = new Color(0.2f, 0.62f, 0.32f);
        static readonly Color Red = new Color(1f, 0.25f, 0.18f);
        static readonly Color ScreenBg = new Color(0.01f, 0.06f, 0.03f, 0.96f);

        Font font;
        Texture2D[] art;          // 안전, 위험, 희귀 위험, 특수
        Canvas canvas;
        RectTransform panel, content, buttonRow;
        Image screen, glow;
        Text title, line1, line2, timer;
        RawImage secretArt;
        AudioSource sfx;
        AudioClip beep, offBlip, onBlip;
        int lastBeep = -1;

        public void Init(Font f, Texture2D[] faceArt, AudioMixerGroup group)
        {
            font = f; art = faceArt;
            sfx = gameObject.AddComponent<AudioSource>(); sfx.spatialBlend = 0f; sfx.outputAudioMixerGroup = group;
            beep = Tone("Beep", 0.12f, 1250f, 0.5f);
            offBlip = Sweep("CrtOff", 0.35f, 2400f, 300f);
            onBlip = Sweep("CrtOn", 0.25f, 400f, 1800f);
            Build();
            canvas.enabled = false;
        }

        // ───────────── 단계별 화면 ─────────────

        public IEnumerator Open()
        {
            canvas.enabled = true;
            SetColor(Green, ScreenBg);
            ClearButtons(); secretArt.gameObject.SetActive(false);
            title.text = "특수 카드 — 진실·거짓 도전"; line1.text = ""; line2.text = ""; timer.text = "";
            sfx.PlayOneShot(onBlip, 0.5f);
            // 켜질 때: 가운데 가로줄 → 위아래로 펼쳐짐
            for (float t = 0; t < 0.35f; t += Time.deltaTime)
            {
                float k = t / 0.35f;
                panel.localScale = new Vector3(Mathf.Clamp01(k * 3f), Mathf.Max(0.01f, (k - 0.33f) * 1.5f), 1);
                yield return null;
            }
            panel.localScale = Vector3.one;
        }

        /// <summary>발언 단계. 발언자 화면에는 비밀 카드와 주장 버튼이 나온다.</summary>
        public void ShowSpeaking(bool iAmSpeaker, string speaker, string target, CardKind secret, Action<CardKind> onClaim, Action onEnd)
        {
            ClearButtons();
            if (iAmSpeaker)
            {
                line1.text = $"비밀 카드를 보고 {target}에게 이 카드가 무엇인지 주장하세요.";
                line2.text = "진실을 말해도, 거짓을 말해도 됩니다. 설득한 뒤 '발언 종료'.";
                ShowArt(secret, "비밀 카드");
                foreach (var k in new[] { CardKind.Safe, CardKind.Danger, CardKind.Special })
                    ArtButton(k, () => onClaim(k));
                TextButton("발언 종료", onEnd, 260);
            }
            else
            {
                secretArt.gameObject.SetActive(false);
                line1.text = $"{speaker}이(가) 비밀 카드를 보고 있습니다.";
                line2.text = $"{speaker}의 발언을 잘 들으십시오.";
            }
        }

        /// <summary>발언자가 주장을 골랐을 때 (발언자 화면에만).</summary>
        public void ShowMyClaim(CardKind claim)
        {
            line2.text = $"내 주장: \"이 카드는 {KindName(claim)} 카드입니다.\"  — 설득한 뒤 '발언 종료'.";
            foreach (Transform b in buttonRow)
            {
                if (!b.name.StartsWith("Claim_")) continue;
                bool mine = b.name == "Claim_" + claim;
                b.GetComponent<Outline>().effectColor = mine ? Color.white : Dim;
                b.localScale = Vector3.one * (mine ? 1.12f : 1f);
            }
        }

        /// <summary>답변 단계. 모두에게 주장을 보여 주고, 답변자에게만 진실/거짓 버튼.</summary>
        public void ShowAnswering(bool iAmTarget, string speaker, string target, CardKind claim, Action<bool> onAnswer)
        {
            ClearButtons();
            ShowArt(claim, $"{speaker}의 주장");
            line1.text = $"{speaker}의 주장: \"이 카드는 {KindName(claim)} 카드입니다.\"";
            if (iAmTarget)
            {
                line2.text = "진실입니까, 거짓입니까? 틀리면 즉시 처형됩니다.";
                TextButton("진실", () => { ClearButtons(); onAnswer(true); }, 300);
                TextButton("거짓", () => { ClearButtons(); onAnswer(false); }, 300);
            }
            else line2.text = $"{target}이(가) 판단하고 있습니다. 지금은 {target}만 말할 수 있습니다.";
        }

        /// <summary>남은 시간 표시. 답변 단계의 마지막 5초는 붉은 숫자 + 1초마다 경고음 (기획 125번).</summary>
        public void SetTimer(float t, bool answering)
        {
            int s = Mathf.CeilToInt(Mathf.Max(0, t));
            timer.text = s.ToString("00");
            bool warn = answering && s <= 5;
            timer.color = warn ? Red : Green;
            if (warn && s != lastBeep && s > 0) { lastBeep = s; sfx.PlayOneShot(beep, 0.6f); }
            if (!warn) lastBeep = -1;
        }

        /// <summary>판정: 정답 녹색 / 오답 붉은색 화면 2초 → CRT 꺼짐 (기획 126~130번).</summary>
        public IEnumerator ShowResult(bool won, CardKind secret, bool claimWasTrue, string speaker, string target, bool timedOut)
        {
            ClearButtons(); timer.text = "";
            ShowArt(secret, "비밀 카드의 정체");
            title.text = won ? "판정: 정답" : timedOut ? "판정: 시간 초과" : "판정: 오답";
            line1.text = $"비밀 카드는 {KindName(secret)} 카드. {speaker}의 주장은 {(claimWasTrue ? "진실" : "거짓")}이었습니다.";
            string who = target == "당신" ? "당신은" : target + "은(는)";
            line2.text = won ? $"{who} 살아남았습니다." : $"{who} 틀렸습니다.";
            var c = won ? Green : Red;
            SetColor(c, won ? new Color(0.02f, 0.2f, 0.07f, 0.97f) : new Color(0.25f, 0.02f, 0.02f, 0.97f));
            yield return new WaitForSeconds(2f);
            yield return Shutdown();
        }

        /// <summary>오래된 CRT가 꺼지듯: 세로로 눌려 가느다란 빛줄기 → 가로로 줄어들며 점 → 사라짐.</summary>
        public IEnumerator Shutdown()
        {
            if (!canvas.enabled) yield break;
            sfx.PlayOneShot(offBlip, 0.6f);
            glow.color = new Color(1, 1, 1, 0);
            for (float t = 0; t < 0.22f; t += Time.deltaTime)
            {
                float k = t / 0.22f;
                panel.localScale = new Vector3(1f + k * 0.05f, Mathf.Lerp(1f, 0.006f, k * k), 1);
                glow.color = new Color(1, 1, 1, k * 0.9f);
                yield return null;
            }
            for (float t = 0; t < 0.18f; t += Time.deltaTime)
            {
                float k = t / 0.18f;
                panel.localScale = new Vector3(Mathf.Lerp(1.05f, 0.004f, k), 0.006f, 1);
                yield return null;
            }
            yield return new WaitForSeconds(0.08f);
            canvas.enabled = false;
            panel.localScale = Vector3.one;
            glow.color = new Color(1, 1, 1, 0);
        }

        public void Close() { StopAllCoroutines(); canvas.enabled = false; panel.localScale = Vector3.one; }

        // ───────────── 만들기 ─────────────

        void Build()
        {
            var cgo = new GameObject("ChallengeUI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            cgo.transform.SetParent(transform, false);
            canvas = cgo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 60;
            var sc = cgo.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 0.5f;
            var root = (RectTransform)cgo.transform;

            panel = R(root, "Monitor", new Vector2(0.5f, 0.5f), new Vector2(0, 20), new Vector2(1240, 720));
            var bezel = panel.gameObject.AddComponent<Image>(); bezel.color = new Color(0.09f, 0.085f, 0.075f, 1f);   // 낡은 모니터 테두리
            panel.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(8, -8);

            var scr = R(panel, "Screen", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1180, 660));
            screen = scr.gameObject.AddComponent<Image>(); screen.color = ScreenBg;
            scr.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, 0.8f);

            content = scr;
            title = T(scr, new Vector2(0.5f, 1), new Vector2(0, -30), new Vector2(1100, 60), 40, TextAnchor.UpperCenter);
            timer = T(scr, new Vector2(1, 1), new Vector2(-34, -24), new Vector2(200, 90), 72, TextAnchor.UpperRight);
            secretArt = new GameObject("Art", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            var art = secretArt.rectTransform; art.SetParent(scr, false); art.anchorMin = art.anchorMax = art.pivot = new Vector2(0.5f, 1); art.anchoredPosition = new Vector2(0, -100); art.sizeDelta = new Vector2(124, 186);
            var artLabel = T(art, new Vector2(0.5f, 0), new Vector2(0, -34), new Vector2(400, 30), 24, TextAnchor.UpperCenter); artLabel.name = "ArtLabel";
            line1 = T(scr, new Vector2(0.5f, 0), new Vector2(0, 262), new Vector2(1100, 50), 32, TextAnchor.MiddleCenter);
            line2 = T(scr, new Vector2(0.5f, 0), new Vector2(0, 216), new Vector2(1100, 44), 26, TextAnchor.MiddleCenter);

            buttonRow = R(scr, "Buttons", new Vector2(0.5f, 0), new Vector2(0, 28), new Vector2(1100, 140));
            var hl = buttonRow.gameObject.AddComponent<HorizontalLayoutGroup>(); hl.spacing = 28; hl.childAlignment = TextAnchor.MiddleCenter;
            hl.childControlWidth = hl.childControlHeight = false; hl.childForceExpandWidth = hl.childForceExpandHeight = false;

            // 줄무늬 + 꺼질 때 하얀 빛
            var lines = new Texture2D(1, 4) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            lines.SetPixels(new[] { new Color(0, 0, 0, 0.35f), new Color(0, 0, 0, 0), new Color(0, 0, 0, 0), new Color(0, 0, 0, 0.12f) }); lines.Apply();
            var scan = new GameObject("Scanlines", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            scan.transform.SetParent(scr, false); scan.texture = lines; scan.raycastTarget = false; scan.uvRect = new Rect(0, 0, 1, 165);
            Stretch(scan.rectTransform);
            glow = new GameObject("Glow", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            glow.transform.SetParent(scr, false); glow.color = new Color(1, 1, 1, 0); glow.raycastTarget = false; Stretch(glow.rectTransform);
        }

        void SetColor(Color text, Color bg)
        {
            screen.color = bg;
            title.color = text; line1.color = text; line2.color = Color.Lerp(text, Color.black, 0.25f);
            timer.color = text;
            var al = secretArt.transform.Find("ArtLabel"); if (al) al.GetComponent<Text>().color = text;
        }

        void ShowArt(CardKind k, string label)
        {
            int i = (int)k;
            secretArt.texture = art != null && i < art.Length ? art[i] : null;
            secretArt.color = secretArt.texture ? Color.white : new Color(0, 0, 0, 0);
            secretArt.gameObject.SetActive(true);
            secretArt.transform.Find("ArtLabel").GetComponent<Text>().text = label;
        }

        void ClearButtons() { foreach (Transform c in buttonRow) Destroy(c.gameObject); }

        Button TextButton(string label, Action onClick, float width)
        {
            var b = MakeButton(width, 96, onClick);
            var t = T((RectTransform)b.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(width, 96), 36, TextAnchor.MiddleCenter);
            t.text = "> " + label; t.color = Green;
            return b;
        }

        // 그림 버튼: 카드 그림 + 아래에 작은 이름
        void ArtButton(CardKind k, Action onClick)
        {
            var b = MakeButton(150, 130, onClick);
            b.gameObject.name = "Claim_" + k;
            var img = new GameObject("Icon", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            var rt = img.rectTransform; rt.SetParent(b.transform, false); rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1); rt.anchoredPosition = new Vector2(0, -8); rt.sizeDelta = new Vector2(60, 90);
            img.texture = art != null && (int)k < art.Length ? art[(int)k] : null; img.raycastTarget = false;
            var t = T((RectTransform)b.transform, new Vector2(0.5f, 0), new Vector2(0, 6), new Vector2(150, 30), 22, TextAnchor.LowerCenter);
            t.text = KindName(k) + " 주장"; t.color = Green;
        }

        Button MakeButton(float w, float h, Action onClick)
        {
            var go = new GameObject("Btn", typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline));
            var rt = (RectTransform)go.transform; rt.SetParent(buttonRow, false); rt.sizeDelta = new Vector2(w, h);
            go.GetComponent<Image>().color = new Color(0.02f, 0.12f, 0.05f, 1f);
            var o = go.GetComponent<Outline>(); o.effectColor = Dim; o.effectDistance = new Vector2(2, -2);
            var b = go.GetComponent<Button>();
            var cb = b.colors; cb.highlightedColor = new Color(2.2f, 3.5f, 2.4f); cb.pressedColor = new Color(0.7f, 0.7f, 0.7f); b.colors = cb;
            b.onClick.AddListener(() => onClick());
            return b;
        }

        static RectTransform R(RectTransform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false); rt.anchorMin = rt.anchorMax = rt.pivot = anchor; rt.anchoredPosition = pos; rt.sizeDelta = size;
            return rt;
        }

        static void Stretch(RectTransform rt) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; }

        Text T(RectTransform parent, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize, TextAnchor align)
        {
            var t = new GameObject("Text", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            var rt = t.rectTransform; rt.SetParent(parent, false); rt.anchorMin = rt.anchorMax = rt.pivot = anchor; rt.anchoredPosition = pos; rt.sizeDelta = size;
            t.font = font; t.fontSize = fontSize; t.alignment = align; t.color = Green; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        static string KindName(CardKind k) => k switch { CardKind.Safe => "안전", CardKind.Danger => "위험", CardKind.RareDanger => "희귀 위험", _ => "특수" };

        // ── 코드로 만든 소리 ──
        static AudioClip Tone(string name, float sec, float freq, float vol)
        {
            int n = (int)(44100 * sec); var d = new float[n];
            for (int i = 0; i < n; i++) { float t = i / 44100f; d[i] = Mathf.Sign(Mathf.Sin(2 * Mathf.PI * freq * t)) * vol * Mathf.Clamp01((sec - t) * 30f) * Mathf.Clamp01(t * 200f); }
            var c = AudioClip.Create(name, n, 1, 44100, false); c.SetData(d, 0); return c;
        }

        static AudioClip Sweep(string name, float sec, float f0, float f1)
        {
            int n = (int)(44100 * sec); var d = new float[n]; float ph = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / 44100f, k = t / sec;
                ph += 2 * Mathf.PI * Mathf.Lerp(f0, f1, k) / 44100f;
                d[i] = Mathf.Sin(ph) * 0.45f * (1 - k) + (UnityEngine.Random.value - 0.5f) * 0.08f * (1 - k);
            }
            var c = AudioClip.Create(name, n, 1, 44100, false); c.SetData(d, 0); return c;
        }

    }
}
