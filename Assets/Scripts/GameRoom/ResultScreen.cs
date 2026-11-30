using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DeadFlock.Net;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadFlock.GameRoom
{
    /// <summary>
    /// 수감 기록 결과 화면 (기획 82~97번).
    /// - 오래된 감시 시설 단말기처럼 생긴 녹색 CRT 화면, 줄무늬·깜빡임, 글자가 한 줄씩 찍힘
    /// - 참가자 전원: 수감 번호 / 상태(생존·탈락) / 기록. 생존자 맨 위, 탈락자는 마지막에 탈락한 사람부터
    /// - 버튼 3개: 다시 플레이(재경기 투표) / 대기실로 돌아가기 / 메인 메뉴. 자동으로 넘어가지 않음
    /// - 재경기 투표: 15초, 전원 찬성이면 모두 대기실로 (바로 시작하지 않고 다시 준비). 반대·무응답이 있으면 부결 → 결과 화면에 남음
    /// </summary>
    public class ResultScreen : MonoBehaviour
    {
        public struct Row { public string Number; public bool Me, Alive; public string Record; public string Cards; }   // Cards: 걸린 카드 횟수 (안전 제외)

        static readonly Color Green = new Color(0.36f, 1f, 0.5f);
        static readonly Color Dim = new Color(0.2f, 0.62f, 0.32f);
        static readonly Color Bg = new Color(0.01f, 0.05f, 0.025f, 1f);

        Font font;
        GameNet net;
        string myId;
        RectTransform body, buttons, votePanel;
        Text voteText, voteTimer, notice;
        Image flicker;
        float voteLeft = -1f;
        bool leaving;
        readonly List<string> yesNames = new List<string>();
        Func<string, string> nameOf;

        public void Show(Font f, IList<Row> rows, string roomNumber, string me, Func<string, string> labelOf)
        {
            font = f; myId = me; nameOf = labelOf;
            net = GameNet.Instance;
            net.VoteEvent += OnVote;
            net.ConnectionLost += OnLost;
            Build();
            StartCoroutine(TypeOut(rows, roomNumber));

            var rs = FindAnyObjectByType<RoomService>();
            if (rs != null && rs.InRoom && rs.IsHost) _ = rs.ResetForNextGame();   // 방을 다음 판 준비 상태로
        }

        void OnDestroy()
        {
            if (net == null) return;
            net.VoteEvent -= OnVote; net.ConnectionLost -= OnLost;
        }

        // ───────────── 화면 만들기 ─────────────

        void Build()
        {
            var cgo = new GameObject("ResultUI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            cgo.transform.SetParent(transform, false);
            var canvas = cgo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 90;
            var sc = cgo.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 0.5f;
            var root = (RectTransform)cgo.transform;

            Fill(root, "Bg", Bg);
            // 단말기 테두리
            var frame = Rect(root, "Frame", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1700, 1000));
            var ol = frame.gameObject.AddComponent<Image>(); ol.color = new Color(0, 0, 0, 0);
            var outline = frame.gameObject.AddComponent<Outline>(); outline.effectColor = Dim; outline.effectDistance = new Vector2(3, -3);

            body = Rect(frame, "Body", new Vector2(0, 1), new Vector2(70, -60), new Vector2(1560, 760));
            body.pivot = new Vector2(0, 1);
            var vl = body.gameObject.AddComponent<VerticalLayoutGroup>(); vl.spacing = 8; vl.childControlHeight = false; vl.childControlWidth = true; vl.childForceExpandHeight = false;

            buttons = Rect(frame, "Buttons", new Vector2(0.5f, 0), new Vector2(0, 60), new Vector2(1560, 100));
            var hl = buttons.gameObject.AddComponent<HorizontalLayoutGroup>(); hl.spacing = 40; hl.childAlignment = TextAnchor.MiddleCenter; hl.childControlWidth = hl.childControlHeight = false; hl.childForceExpandWidth = false;
            buttons.gameObject.SetActive(false);

            votePanel = Rect(frame, "Vote", new Vector2(0.5f, 0), new Vector2(0, 50), new Vector2(1560, 180));
            votePanel.gameObject.AddComponent<Image>().color = new Color(0.02f, 0.1f, 0.05f, 1f);
            votePanel.gameObject.AddComponent<Outline>().effectColor = Green;
            voteText = Label(votePanel, new Vector2(0.5f, 1), new Vector2(0, -18), new Vector2(1400, 56), 40, TextAnchor.UpperCenter, Green);
            voteTimer = Label(votePanel, new Vector2(1, 1), new Vector2(-30, -18), new Vector2(200, 56), 44, TextAnchor.UpperRight, Green);
            votePanel.gameObject.SetActive(false);

            notice = Label(frame, new Vector2(0.5f, 0), new Vector2(0, 175), new Vector2(1560, 56), 38, TextAnchor.MiddleCenter, Green);

            // CRT 줄무늬 + 깜빡임
            var lines = new Texture2D(1, 4) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            lines.SetPixels(new[] { new Color(0, 0, 0, 0.35f), new Color(0, 0, 0, 0), new Color(0, 0, 0, 0), new Color(0, 0, 0, 0.15f) }); lines.Apply();
            var scan = new GameObject("Scanlines", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            scan.transform.SetParent(root, false); scan.texture = lines; scan.raycastTarget = false; scan.uvRect = new Rect(0, 0, 1, 270);
            var srt = scan.rectTransform; srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one; srt.offsetMin = srt.offsetMax = Vector2.zero;
            flicker = Fill(root, "Flicker", new Color(0.3f, 1f, 0.5f, 0f)); flicker.raycastTarget = false;
        }

        // 한 줄 = 칸 여러 개 (칸마다 시작 위치가 정해져 있어 글자 폭이 달라도 줄이 맞음)
        // 수감 번호 | 상태 | 기록 | 걸린 카드 (11/30: 걸린 카드 칸 추가 → 앞 칸들을 조금 당김)
        static readonly float[] Cols = { 0f, 360f, 540f, 1110f };

        IEnumerator TypeOut(IList<Row> rows, string roomNumber)
        {
            string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            string rule = new string('─', 60);
            var lines = new List<(string[] cells, Color c, int size)>
            {
                (new[] { "DEAD FLOCK 수감 관리 시스템  v1.3", "", now }, Dim, 32),
                (new[] { rule }, Dim, 26),
                (new[] { $"수감 기록 조회 — 대기실 {(string.IsNullOrEmpty(roomNumber) ? "--" : roomNumber)}" }, Green, 56),
                (new[] { "" }, Green, 14),
                (new[] { "수감 번호", "상태", "기록", "걸린 카드" }, Dim, 38),
                (new[] { rule }, Dim, 26),
            };
            foreach (var r in rows)
                lines.Add((new[] { r.Number + (r.Me && r.Number != "나" ? " (나)" : ""), r.Alive ? "생존" : "탈락", r.Record, r.Cards ?? "" }, r.Alive ? Green : Dim, 48));
            lines.Add((new[] { rule }, Dim, 26));
            lines.Add((new[] { "기록 끝. 다음 행동을 선택하십시오." }, Green, 38));

            foreach (var (cells, c, size) in lines)
            {
                var row = new GameObject("Line", typeof(RectTransform)).GetComponent<RectTransform>();
                row.SetParent(body, false); row.sizeDelta = new Vector2(1560, size + 12);
                for (int k = 0; k < cells.Length; k++)
                {
                    float x = cells.Length == 3 && k == 2 && cells[1] == "" ? 1100f : Cols[Mathf.Min(k, Cols.Length - 1)];
                    int sz = k == 3 ? Mathf.RoundToInt(size * (size >= 48 ? 0.62f : 0.8f)) : size;   // 걸린 카드 칸은 작은 글씨
                    var t = Label(row, new Vector2(0, 0.5f), new Vector2(x, 0), new Vector2(1560 - x, size + 12), sz, TextAnchor.MiddleLeft, c);
                    string text = cells[k];
                    for (int i = 0; i <= text.Length; i += 2) { t.text = text.Substring(0, i) + "█"; yield return null; }
                    t.text = text;
                }
                yield return new WaitForSeconds(0.06f);
            }
            ShowButtons();
        }


        void ShowButtons()
        {
            foreach (Transform c in buttons) Destroy(c.gameObject);
            Button("다시 플레이", () => { net.RequestVoteStart(myId); });
            Button("대기실로 돌아가기", () => StartCoroutine(GoLobby()));
            Button("메인 메뉴", () => StartCoroutine(GoMenu()));
            buttons.gameObject.SetActive(true);
            votePanel.gameObject.SetActive(false);
        }

        // ───────────── 투표 ─────────────

        void OnVote(NetEvent e)
        {
            if (leaving) return;
            switch (e.Op)
            {
                case NetOp.VoteStart:
                    yesNames.Clear();
                    voteLeft = GameNet.VoteSeconds;
                    buttons.gameObject.SetActive(false);
                    votePanel.gameObject.SetActive(true);
                    foreach (Transform c in votePanel) if (c.GetComponent<Button>()) Destroy(c.gameObject);
                    notice.text = "";
                    voteText.text = $"{nameOf(e.Who)}이(가) 재경기를 요청했습니다. 전원 찬성해야 다시 플레이합니다.";
                    if (e.Who != myId)
                    {
                        VoteButton("찬성", new Vector2(-170, 45), true);
                        VoteButton("반대", new Vector2(170, 45), false);
                    }
                    break;
                case NetOp.Vote:
                    if (e.Who == myId) foreach (Transform c in votePanel) if (c.GetComponent<Button>()) Destroy(c.gameObject);
                    if (e.A == 1) yesNames.Add(nameOf(e.Who));
                    voteText.text = e.A == 1 ? $"찬성: {string.Join(", ", yesNames)}" : $"{nameOf(e.Who)}이(가) 반대했습니다.";
                    break;
                case NetOp.VoteResult:
                    voteLeft = -1f; voteTimer.text = "";
                    if (e.A == 1) { voteText.text = "재경기 투표 통과. 대기실로 이동합니다."; StartCoroutine(After(1.5f, GoLobby)); }
                    else { votePanel.gameObject.SetActive(false); notice.text = "재경기 투표가 부결되었습니다."; ShowButtons(); StartCoroutine(After(3f, () => { notice.text = ""; return null; })); }
                    break;
            }
        }

        void VoteButton(string label, Vector2 pos, bool yes)
        {
            var b = Button(label, () => net.RequestVote(myId, yes), votePanel);
            var rt = (RectTransform)b.transform; rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0); rt.anchoredPosition = pos;
        }

        IEnumerator After(float s, Func<IEnumerator> next) { yield return new WaitForSeconds(s); var n = next(); if (n != null) yield return n; }

        void Update()
        {
            if (voteLeft > 0) { voteLeft -= Time.deltaTime; voteTimer.text = Mathf.CeilToInt(Mathf.Max(0, voteLeft)).ToString(); }
            if (flicker) flicker.color = new Color(0.3f, 1f, 0.5f, UnityEngine.Random.value < 0.06f ? 0.04f : 0.012f);
        }

        // ───────────── 이동 ─────────────

        IEnumerator GoLobby()
        {
            if (leaving) yield break;
            leaving = true;
            net.RequestLeave(myId);
            notice.text = "대기실로 이동합니다…";
            yield return new WaitForSeconds(0.4f);
            net.EndMatch();
            var rs = FindAnyObjectByType<RoomService>();
            if (rs != null && rs.InRoom) { var t = rs.SetReady(false); while (!t.IsCompleted) yield return null; }
            SceneManager.LoadScene("Lobby");
        }

        IEnumerator GoMenu()
        {
            if (leaving) yield break;
            leaving = true;
            net.RequestLeave(myId);
            notice.text = "메인 메뉴로 이동합니다…";
            yield return new WaitForSeconds(0.4f);
            net.EndMatch();
            var rs = FindAnyObjectByType<RoomService>();
            if (rs != null && rs.InRoom) { var t = rs.LeaveRoom(); while (!t.IsCompleted) yield return null; }
            SceneManager.LoadScene("MainMenu");
        }

        void OnLost()
        {
            if (leaving) return;
            buttons.gameObject.SetActive(false); votePanel.gameObject.SetActive(false);
            notice.text = "방장과의 연결이 끊겼습니다. 잠시 후 메인 메뉴로 돌아갑니다.";
        }

        // ───────────── UI 도우미 ─────────────

        static RectTransform Rect(RectTransform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false); rt.anchorMin = rt.anchorMax = rt.pivot = anchor; rt.anchoredPosition = pos; rt.sizeDelta = size;
            return rt;
        }

        static Image Fill(RectTransform parent, string name, Color c)
        {
            var img = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            img.transform.SetParent(parent, false); img.color = c;
            var rt = img.rectTransform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            return img;
        }

        Text Label(RectTransform parent, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize, TextAnchor align, Color c)
        {
            var t = new GameObject("Text", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            var rt = t.rectTransform; rt.SetParent(parent, false); rt.anchorMin = rt.anchorMax = rt.pivot = anchor; rt.anchoredPosition = pos; rt.sizeDelta = size;
            t.font = font; t.fontSize = fontSize; t.alignment = align; t.color = c; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        Button Button(string label, Action onClick, RectTransform parent = null)
        {
            var go = new GameObject("Btn", typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline));
            var rt = (RectTransform)go.transform; rt.SetParent(parent ? parent : buttons, false); rt.sizeDelta = new Vector2(Mathf.Max(260, label.Length * 42 + 100), 90);
            go.GetComponent<Image>().color = new Color(0.02f, 0.12f, 0.05f, 1f);
            var o = go.GetComponent<Outline>(); o.effectColor = Green; o.effectDistance = new Vector2(2, -2);
            var b = go.GetComponent<Button>();
            var cb = b.colors; cb.highlightedColor = new Color(2.2f, 3.5f, 2.4f); cb.pressedColor = new Color(0.7f, 0.7f, 0.7f); b.colors = cb;
            b.onClick.AddListener(() => onClick());
            var t = Label(rt, new Vector2(0.5f, 0.5f), Vector2.zero, rt.sizeDelta, 40, TextAnchor.MiddleCenter, Green);
            t.text = "> " + label;
            return b;
        }
    }
}
