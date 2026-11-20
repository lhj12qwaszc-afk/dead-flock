using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DeadFlock.Cards;
using DeadFlock.Net;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Random = UnityEngine.Random;

namespace DeadFlock.GameRoom
{
    /// <summary>
    /// 게임 방 테이블에서 카드 규칙(CardGame)을 실제로 진행한다.
    /// - 테이블 가운데에 카드 3장을 깔고, 차례·지목·고르기·거부·특수 카드 도전을 진행
    /// - 화면 왼쪽 위에 모두의 체력·거부권, 위쪽 가운데에 지금 상황 안내
    /// - 온라인: 방장이 심판(GameNet). 오프라인(방 없이 씬을 켬): 나 + 컴퓨터 플레이어

    /// </summary>
    public class CardTable : MonoBehaviour
    {
        [SerializeField] GameRoomController room;
        [SerializeField] ExecutionDirector exec;
        [SerializeField] Font font;
        [SerializeField] Material cardBack;
        [SerializeField] Material cardFace;
        [SerializeField] Transform tableCenter;
        [SerializeField] float tableHeight = 0.834f;
        [Tooltip("시험용: 내 차례도 컴퓨터가 대신 둔다")]
        public bool autoPlay;
        [NonSerialized] public int debugCard = -1, debugSeat = -1, debugForceTarget = -1;   // 자동 시험용
        public string Status => statusText ? statusText.text : "";

        CardGame game;
        readonly Transform[] cards = new Transform[CardGame.HandSize];
        readonly bool[] faceUp = new bool[CardGame.HandSize];
        float cardYaw;

        // UI
        Text statusText, timerText, secretText;
        Text[] playerRows;
        RectTransform buttonBar;

        int me;
        int clickedCard = -1, clickedSeat = -1;
        Action pendingButton;

        void Start()
        {
            if (!room) room = FindAnyObjectByType<GameRoomController>();
            if (!exec) exec = FindAnyObjectByType<ExecutionDirector>();
            BuildUi();
            StartCoroutine(Run());
        }

        // ───────────────────────── 진행 ─────────────────────────

        // ───────────────────────── 진행 ─────────────────────────
        //
        // 모든 행동은 GameNet에 "요청"하고, 방장이 확정해 돌려준 행동(Inbox)을 받아서 적용한다.
        // 그래서 내 행동도, 다른 사람 행동도, 오프라인 컴퓨터 행동도 같은 길로 들어온다.

        GameNet net;
        bool aborted;            // 누가 나가서 이번 턴이 취소됨
        string MyId => room.Order[me];

        bool Human(int i) => i == me && !autoPlay;
        bool Bot(int i) => room.IsBot(i) || (i == me && autoPlay);
        string IdOf(int i) => room.Order[i];

        IEnumerator Run()
        {
            while (!room.Seated) yield return null;
            yield return new WaitForSeconds(1.6f);       // 벨트가 잠길 때까지

            me = room.MySeat;
            net = GameNet.Instance;
            net.ConnectionLost += OnConnectionLost;
            net.BeginMatch(room.Order, MyId);

            Say("진행자", net.Online ? "모든 분이 자리에 앉으실 때까지 잠시 기다려 주세요." : "게임을 시작하겠습니다.");
            NetEvent start = default;
            while (true)
            {
                if (net.Inbox.Count > 0) { var e = net.Inbox.Dequeue(); if (e.Op == NetOp.Start) { start = e; break; } }
                yield return null;
            }
            game = new CardGame(room.Order, start.A);
            game.BeginTurn();
            SpawnCards();
            Say("진행자", "게임을 시작하겠습니다. 차례가 된 분은 카드 세 장을 보고 한 분을 지목해 주세요.");
            yield return new WaitForSeconds(2.5f);

            while (game.Phase != Phase.GameOver)
            {
                aborted = false;
                yield return PlayTurn();
                if (game.Phase == Phase.GameOver) break;
                if (aborted) { yield return new WaitForSeconds(1.5f); continue; }   // 다음 턴은 이미 시작됨
                yield return new WaitForSeconds(1.2f);
                game.NextTurn();
            }

            int w = game.Winner;
            RefreshRows();
            ClearButtons(); timerText.text = "";
            statusText.text = w == me ? "당신이 최후의 생존자입니다." : $"최후의 생존자: {room.LabelOf(w)}";
            var s = room.StrapsAt(w); if (s) s.Unlock();   // 기획 80번: 생존자만 벨트가 풀린다
            net.EndMatch();
        }

        // ── 확정된 행동 받기 ──

        /// <summary>맨 앞에 쌓인 '나감' 처리. 이번 턴이 취소되면 true.</summary>
        bool PumpForfeit()
        {
            while (!aborted && net.Inbox.Count > 0 && net.Inbox.Peek().Op == NetOp.Forfeit)
                HandleForfeit(net.Inbox.Dequeue().A);
            return aborted;
        }

        void HandleForfeit(int p)
        {
            if (!game.Players[p].Alive) return;
            bool involved = game.Forfeit(p);
            var bird = room.BirdAt(p); if (bird) bird.SetActive(false);
            RefreshRows();
            statusText.text = $"{room.LabelOf(p)}의 연결이 끊겨 탈락했습니다.";
            if (involved || game.Phase == Phase.GameOver)
            {
                aborted = true;
                ClearButtons(); timerText.text = ""; secretText.text = "";
                if (zoomedCard >= 0) { zoomedCard = -1; ZoomLight(false); }
            }
        }

        /// <summary>원하는 종류의 확정 행동이 올 때까지 기다린다 (그 사이 '나감'은 바로 처리).</summary>
        IEnumerator Await(Action<NetEvent> got, params NetOp[] ops)
        {
            while (true)
            {
                if (PumpForfeit()) yield break;
                if (net.Inbox.Count > 0)
                {
                    var e = net.Inbox.Dequeue();
                    if (ops.Contains(e.Op)) { got(e); yield break; }
                    Debug.LogWarning($"[CardTable] 예상하지 못한 행동: {e}");
                }
                yield return null;
            }
        }

        IEnumerator PlayTurn()
        {
            if (PumpForfeit()) yield break;
            int atk = game.Attacker;
            ResetCards();
            RefreshRows();
            // 공격자만 3장의 앞면을 본다 (이 화면 주인이 공격자일 때만 앞면을 보여 줌)
            if (atk == me) for (int i = 0; i < cards.Length; i++) Flip(i, true, 0.35f);

            // 1) 지목
            if (Human(atk))
            {
                statusText.text = "당신의 차례입니다. 카드를 확인하고 지목할 상대를 클릭하세요.";
                clickedSeat = -1;
                while (!(clickedSeat >= 0 && game.CanTarget(clickedSeat)))
                {
                    if (PumpForfeit()) yield break;
                    clickedSeat = PollSeatClick(); yield return null;
                }
                net.Request(new NetEvent(NetOp.Target, clickedSeat, MyId));
            }
            else if (Bot(atk))
            {
                statusText.text = $"{room.LabelOf(atk)}의 차례입니다. 카드를 보고 있습니다…";
                yield return new WaitForSeconds(Random.Range(1.5f, 2.6f));
                var options = Enumerable.Range(0, game.Players.Count).Where(game.CanTarget).ToList();
                net.Request(new NetEvent(NetOp.Target, game.CanTarget(debugForceTarget) ? debugForceTarget : options[Random.Range(0, options.Count)], IdOf(atk)));
            }
            else statusText.text = $"{room.LabelOf(atk)}의 차례입니다. 카드를 보고 있습니다…";

            yield return Await(e => game.ChooseTarget(e.A), NetOp.Target);
            if (aborted) yield break;
            int tgt = game.Target;
            RefreshRows();

            // 2) 고르기 / 거부
            if (Human(tgt))
            {
                // 카드 고르기 화면 (기획 98~102번):
                // 테이블의 카드 클릭 → 눈앞으로 크게 확대 → '확정 / 취소' → 확정하면 천천히 뒤집히며 더 커짐
                bool refused = false;
                while (true)
                {
                    statusText.text = $"{room.LabelOf(atk)}이(가) 당신을 지목했습니다. 카드 한 장을 고르세요.";
                    ClearButtons();
                    if (game.CanRefuse) AddButton("선택 거부 (체력 1칸)", () => refused = true);
                    clickedCard = -1;
                    while (clickedCard < 0 && !refused)
                    {
                        if (PumpForfeit()) { ClearHover(); yield break; }
                        HoverCards();
                        clickedCard = PollCardClick();
                        TakeButton()?.Invoke();
                        yield return null;
                    }
                    ClearHover();
                    if (refused) break;

                    yield return ZoomIn(clickedCard);
                    statusText.text = "이 카드를 고르시겠습니까?";
                    ClearButtons();
                    bool? ok = null;
                    AddButton("확정", () => ok = true);
                    AddButton("취소", () => ok = false);
                    while (ok == null)
                    {
                        if (PumpForfeit()) { ResetCards(); yield break; }
                        TakeButton()?.Invoke();
                        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) ok = false;
                        yield return null;
                    }
                    ClearButtons();
                    if (ok == true) break;
                    yield return ZoomOut(clickedCard, false);   // 취소 → 테이블로 돌려놓고 다시 고르기
                }
                ClearButtons();
                zoomedCard = refused ? -1 : clickedCard;
                net.Request(refused ? new NetEvent(NetOp.Refuse, 0, MyId) : new NetEvent(NetOp.Pick, clickedCard, MyId));
            }
            else
            {
                statusText.text = $"{room.LabelOf(atk)}이(가) {(tgt == me ? "당신을" : room.LabelOf(tgt) + "을(를)")} 지목했습니다.";
                if (Bot(tgt))
                {
                    yield return new WaitForSeconds(Random.Range(1.8f, 3.2f));
                    var p = game.Players[tgt];
                    bool refuse = room.IsBot(tgt) && game.CanRefuse && p.Hp >= 2 && Random.value < 0.15f;
                    net.Request(refuse ? new NetEvent(NetOp.Refuse, 0, IdOf(tgt)) : new NetEvent(NetOp.Pick, Random.Range(0, CardGame.HandSize), IdOf(tgt)));
                }
            }

            TurnOutcome o = null;
            yield return Await(e => o = e.Op == NetOp.Refuse ? game.Refuse() : game.Pick(e.A), NetOp.Pick, NetOp.Refuse);
            if (aborted) { if (zoomedCard >= 0) ResetCards(); yield break; }

            // 3) 결과 공개 (모두에게 동시에, 기획 103번)
            if (o.Refused)
            {
                statusText.text = $"{Name(tgt)} 선택을 거부했습니다. 체력 1칸이 줄어듭니다.";
                room.PlayClank();
            }
            else
            {
                int idx = game.PickedIndex;
                statusText.text = "";
                if (zoomedCard == idx)
                {
                    // 내가 고른 카드: 눈앞에서 천천히 뒤집히며 더 커진다
                    yield return ZoomFlip(idx, 1.6f);
                }
                else
                {
                    // 다른 사람이 고른 카드: 테이블 위로 떠올라 천천히 뒤집힌다 (모두에게 동시에 공개)
                    yield return Lift(idx);
                    if (faceUp[idx]) yield return new WaitForSeconds(0.6f);
                    else { Flip(idx, true, 1.4f); yield return new WaitForSeconds(1.5f); }
                }
                statusText.text = ResultLine(tgt, o);
                if (o.Card == CardKind.Danger) room.PlayClank();
                if (o.Card == CardKind.RareDanger) { room.PlayClank(); yield return new WaitForSeconds(0.25f); room.PlayClank(); }
                if (zoomedCard == idx)
                {
                    yield return new WaitForSeconds(1.4f);
                    yield return ZoomOut(idx, true);    // 결과를 보여 준 뒤 테이블에 앞면으로 내려놓음
                }
                zoomedCard = -1;
            }
            RefreshRows();

            // 4) 특수 카드: 진실·거짓 도전
            if (o.ChallengeStarted)
            {
                yield return new WaitForSeconds(1.2f);
                if (exec) yield return exec.SpecialDarken();       // 특수 카드 발동: 조명 소등
                yield return Challenge(atk, tgt, r => o = r);
                if (aborted) { if (exec) yield return exec.SpecialSurvive(); yield break; }
                RefreshRows();
                if (o.ChallengeWon == true && exec) { yield return new WaitForSeconds(1.2f); yield return exec.SpecialSurvive(); }
            }

            yield return new WaitForSeconds(o.Card == CardKind.Special && o.Eliminated ? 0.6f : 1.6f);

            // 5) 탈락 — 처형 연출 (일반 3초 / 희귀 5초 / 특수 8초)
            if (o.Eliminated)
            {
                statusText.text = tgt == me ? "" : $"{room.LabelOf(tgt)} 탈락.";
                ClearButtons(); timerText.text = "";
                if (exec) yield return exec.Execute(tgt, o.Card, tgt == me);
                else { yield return new WaitForSeconds(o.ExecutionSeconds); var bird = room.BirdAt(tgt); if (bird) bird.SetActive(false); }
                statusText.text = tgt == me ? "당신은 탈락했습니다. 남은 게임을 지켜봅니다." : "";
                yield return new WaitForSeconds(0.8f);
            }
        }

        IEnumerator Challenge(int atk, int tgt, Action<TurnOutcome> done)
        {
            Say("진행자", "특수 카드입니다. 마지막 기회를 드리겠습니다.");
            yield return new WaitForSeconds(2f);

            // 발언 (30초) — 공격자만 비밀 카드 종류를 본다. 시간이 다 되면 방장이 '발언 종료'를 보낸다.
            float t = CardGame.SpeakSeconds;
            bool speakingDone = false, timeoutSent = false;
            float botAt = Bot(atk) ? CardGame.SpeakSeconds - Random.Range(2.5f, 5f) : -1f;
            if (Human(atk))
            {
                secretText.text = $"비밀 카드: {KindName(game.SecretCard)}";
                statusText.text = $"{room.LabelOf(tgt)}에게 이 카드가 무엇이라고 주장할지 고르고, 설득한 뒤 '발언 종료'를 누르세요.";
                ClearButtons();
                foreach (var k in new[] { CardKind.Safe, CardKind.Danger, CardKind.Special })
                    AddButton($"\"{KindName(k)}\" 주장", () => net.Request(new NetEvent(NetOp.Claim, (int)k, MyId)));
                AddButton("발언 종료", () => net.Request(new NetEvent(NetOp.EndSpeak, 0, MyId)));
            }
            else statusText.text = $"{room.LabelOf(atk)}이(가) 비밀 카드를 보고 발언하고 있습니다…";

            while (!speakingDone)
            {
                if (PumpForfeit()) yield break;
                while (net.Inbox.Count > 0 && net.Inbox.Peek().Op != NetOp.Forfeit)
                {
                    var e = net.Inbox.Dequeue();
                    if (e.Op == NetOp.Claim)
                    {
                        game.SetClaim((CardKind)e.A);
                        if (Human(atk)) statusText.text = $"주장: \"이 카드는 {KindName(game.Claim.Value)} 카드입니다.\"  설득한 뒤 '발언 종료'를 누르세요.";
                    }
                    else if (e.Op == NetOp.EndSpeak) { game.EndSpeaking(); speakingDone = true; break; }
                }
                if (speakingDone) break;
                TakeButton()?.Invoke();
                t -= Time.deltaTime;
                timerText.text = Mathf.CeilToInt(Mathf.Max(0, t)).ToString();
                if (botAt > 0 && t <= botAt)
                {
                    botAt = -1f;
                    var claim = Random.value < 0.5f ? game.SecretCard : (CardKind)new[] { 0, 1, 3 }.Where(x => x != (int)game.SecretCard).ElementAt(Random.Range(0, 2));
                    net.Request(new NetEvent(NetOp.Claim, (int)claim, IdOf(atk)));
                    net.Request(new NetEvent(NetOp.EndSpeak, 0, IdOf(atk)));
                }
                if (t <= 0 && !timeoutSent && net.IsAuthority) { timeoutSent = true; net.Request(new NetEvent(NetOp.EndSpeak)); }   // 기획 120번
                yield return null;
            }
            ClearButtons(); secretText.text = "";

            // 답변 (15초)
            string claimLine = $"{room.LabelOf(atk)}의 주장: \"이 카드는 {KindName(game.Claim.Value)} 카드입니다.\"";
            t = CardGame.AnswerSeconds;
            timeoutSent = false;
            botAt = Bot(tgt) ? CardGame.AnswerSeconds - Random.Range(2f, 6f) : -1f;
            if (Human(tgt))
            {
                statusText.text = claimLine + "  진실일까요, 거짓일까요?";
                AddButton("진실", () => { net.Request(new NetEvent(NetOp.Answer, 1, MyId)); ClearButtons(); });
                AddButton("거짓", () => { net.Request(new NetEvent(NetOp.Answer, 0, MyId)); ClearButtons(); });
            }
            else statusText.text = claimLine + $"  {(tgt == me ? "당신이" : room.LabelOf(tgt) + "이(가)")} 판단하고 있습니다…";

            TurnOutcome r = null; int said = -1;
            while (r == null)
            {
                if (PumpForfeit()) yield break;
                if (net.Inbox.Count > 0 && net.Inbox.Peek().Op == NetOp.Answer)
                {
                    var e = net.Inbox.Dequeue(); said = e.A;
                    r = game.Answer(e.A == 2 ? (bool?)null : e.A == 1);
                    break;
                }
                TakeButton()?.Invoke();
                t -= Time.deltaTime;
                timerText.text = Mathf.CeilToInt(Mathf.Max(0, t)).ToString();
                if (botAt > 0 && t <= botAt) { botAt = -1f; net.Request(new NetEvent(NetOp.Answer, Random.value < 0.5f ? 1 : 0, IdOf(tgt))); }
                if (t <= 0 && !timeoutSent && net.IsAuthority) { timeoutSent = true; net.Request(new NetEvent(NetOp.Answer, 2)); }   // 기획 117번
                yield return null;
            }
            ClearButtons(); timerText.text = "";

            string saidLine = r.TimedOut ? "시간이 다 되었습니다." : $"\"{(said == 1 ? "진실" : "거짓")}\"을 골랐습니다.";
            statusText.text = $"{saidLine} 비밀 카드는 {KindName(game.SecretCard)} — 주장은 {(game.ClaimIsTrue ? "진실" : "거짓")}이었습니다. " +
                              (r.ChallengeWon == true ? $"{Name(tgt)} 살아남았습니다." : $"{Name(tgt)} 틀렸습니다.");
            done(r);
        }

        // ── 방장과 연결이 끊겼을 때 ──
        void OnConnectionLost()
        {
            StopAllCoroutines();
            ClearButtons(); timerText.text = ""; secretText.text = "";
            statusText.text = "방장과의 연결이 끊겼습니다. 잠시 후 메인 메뉴로 돌아갑니다.";
            StartCoroutine(BackToMenu());
        }

        IEnumerator BackToMenu()
        {
            yield return new WaitForSeconds(3f);
            if (net) { net.ConnectionLost -= OnConnectionLost; net.EndMatch(); }
            var rs = FindAnyObjectByType<RoomService>();
            if (rs != null && rs.InRoom) { var task = rs.LeaveRoom(); while (!task.IsCompleted) yield return null; }
            UnityEngine.SceneManagement.SceneManager.LoadScene("MainMenu");
        }

        void OnDestroy() { if (net) net.ConnectionLost -= OnConnectionLost; }


        // ───────────────────────── 문구 ─────────────────────────

        string Name(int i) => i == me ? "당신은" : room.LabelOf(i) + "은(는)";

        string ResultLine(int tgt, TurnOutcome o) => o.Card switch
        {
            CardKind.Safe => $"안전 카드. {Name(tgt)} 무사합니다.",
            CardKind.Danger => $"위험 카드. {Name(tgt)} 체력 1칸을 잃었습니다.",
            CardKind.RareDanger => $"희귀 위험 카드. {Name(tgt)} 체력 2칸을 잃었습니다.",
            CardKind.Special => "특수 카드…",
            _ => ""
        };

        static string KindName(CardKind k) => k switch
        {
            CardKind.Safe => "안전", CardKind.Danger => "위험", CardKind.RareDanger => "희귀 위험", _ => "특수"
        };

        static Color KindColor(CardKind k) => k switch
        {
            CardKind.Safe => new Color(0.78f, 0.75f, 0.64f),
            CardKind.Danger => new Color(0.55f, 0.08f, 0.06f),
            CardKind.RareDanger => new Color(0.75f, 0.28f, 0.04f),
            _ => new Color(0.22f, 0.08f, 0.3f)
        };

        void Say(string who, string line) => statusText.text = $"[{who}] {line}";

        // ───────────────────────── 카드 3D ─────────────────────────

        static readonly float[] Slots = { -0.27f, 0f, 0.27f };

        Vector3 CardHome(int i)
        {
            // 카드는 내 자리 쪽을 향해 가로로 나란히
            var c = tableCenter ? tableCenter.position : Vector3.zero;
            var mine = room.SeatAt(me);
            var right = Vector3.Cross(Vector3.up, (c - mine.position).WithY(0).normalized);
            return new Vector3(c.x, tableHeight, c.z) + right * Slots[i];
        }

        void SpawnCards()
        {
            var mine = room.SeatAt(me);
            var face = Quaternion.LookRotation((Vector3.zero - mine.position).WithY(0).normalized);
            for (int i = 0; i < cards.Length; i++)
            {
                var root = new GameObject($"Card_{i + 1}").transform;
                root.SetParent(transform, false);
                root.SetPositionAndRotation(CardHome(i), face); cardYaw = face.eulerAngles.y;
                var col = root.gameObject.AddComponent<BoxCollider>(); col.size = new Vector3(0.19f, 0.02f, 0.27f);

                var back = GameObject.CreatePrimitive(PrimitiveType.Quad); back.name = "Back";
                Destroy(back.GetComponent<Collider>());
                back.transform.SetParent(root, false); back.transform.localPosition = new Vector3(0, 0.002f, 0);
                back.transform.localEulerAngles = new Vector3(90, 0, 0); back.transform.localScale = new Vector3(0.17f, 0.25f, 1);
                back.GetComponent<Renderer>().sharedMaterial = cardBack;

                var f = GameObject.CreatePrimitive(PrimitiveType.Quad); f.name = "Face";
                Destroy(f.GetComponent<Collider>());
                f.transform.SetParent(root, false); f.transform.localPosition = new Vector3(0, -0.002f, 0);
                f.transform.localEulerAngles = new Vector3(-90, 0, 0); f.transform.localScale = new Vector3(0.17f, 0.25f, 1);
                f.GetComponent<Renderer>().sharedMaterial = cardFace;

                var label = new GameObject("Label").AddComponent<TextMesh>();
                label.transform.SetParent(root, false);
                label.transform.localPosition = new Vector3(0, -0.004f, 0);
                label.transform.localRotation = Quaternion.Euler(0, 0, 180) * Quaternion.Euler(90, 0, 0);
                label.gameObject.SetActive(false);
                label.font = font; label.GetComponent<MeshRenderer>().sharedMaterial = font ? font.material : null;
                label.fontSize = 64; label.characterSize = 0.008f; label.anchor = TextAnchor.MiddleCenter; label.alignment = TextAlignment.Center;
                label.color = Color.white;
                cards[i] = root;
            }
        }

        void ResetCards()
        {
            for (int i = 0; i < cards.Length; i++)
            {
                var c = cards[i];
                c.position = CardHome(i);
                c.rotation = Quaternion.Euler(0, cardYaw, 0);
                c.localScale = Vector3.one;
                faceUp[i] = false;
                var kind = game.Cards[i];
                var face = c.Find("Face");
                var mpb = new MaterialPropertyBlock(); mpb.SetColor("_BaseColor", KindColor(kind));
                face.GetComponent<Renderer>().SetPropertyBlock(mpb);
                var tm = c.GetComponentInChildren<TextMesh>(true);
                tm.gameObject.SetActive(false);
                tm.text = kind == CardKind.RareDanger ? "희귀\n위험" : KindName(kind);
                tm.color = kind == CardKind.Safe ? new Color(0.1f, 0.09f, 0.08f) : new Color(0.95f, 0.9f, 0.85f);
            }
        }

        void Flip(int i, bool up, float time)
        {
            if (faceUp[i] == up) return;
            faceUp[i] = up;
            StartCoroutine(FlipCo(cards[i], up, time));
        }

        IEnumerator FlipCo(Transform c, bool up, float time)
        {
            float yaw = cardYaw;
            float a = up ? 0 : 180, b = up ? 180 : 0;
            var basePos = c.position; var label = c.GetComponentInChildren<TextMesh>(true).gameObject;
            for (float t = 0; t < time; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / time);
                c.rotation = Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(0, 0, Mathf.Lerp(a, b, k));
                label.SetActive(up ? k > 0.5f : k < 0.5f);
                c.position = basePos + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.06f;
                yield return null;
            }
            c.rotation = Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(0, 0, b);
            label.SetActive(up);
            c.position = basePos;
        }

        IEnumerator Lift(int i)
        {
            var c = cards[i]; var from = c.position; var to = from + Vector3.up * 0.09f;
            for (float t = 0; t < 0.6f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / 0.6f);
                c.position = Vector3.Lerp(from, to, k); c.localScale = Vector3.one * Mathf.Lerp(1f, 1.3f, k);
                yield return null;
            }
            c.position = to; c.localScale = Vector3.one * 1.3f;
        }

        // ── 카드 고르기 화면: 마우스 올림 / 확대 / 확정 후 뒤집기 ──

        int hoveredCard = -1, zoomedCard = -1;
        Light zoomLight;

        void ZoomLight(bool on)
        {
            if (!zoomLight)
            {
                zoomLight = new GameObject("CardZoomLight").AddComponent<Light>();
                zoomLight.type = LightType.Point; zoomLight.range = 1.0f; zoomLight.intensity = 0.22f;
                zoomLight.color = new Color(1f, 0.9f, 0.78f); zoomLight.shadows = LightShadows.None;
            }
            var cam = Camera.main.transform;
            zoomLight.transform.position = cam.position + cam.forward * 0.12f + cam.up * 0.12f;
            zoomLight.enabled = on;
        }

        void HoverCards()
        {
            hoveredCard = RayHit(out var hit) ? Array.IndexOf(cards, hit.collider.transform) : -1;
            for (int i = 0; i < cards.Length; i++)
            {
                bool h = i == hoveredCard;
                var c = cards[i];
                c.position = Vector3.Lerp(c.position, CardHome(i) + Vector3.up * (h ? 0.025f : 0f), Time.deltaTime * 14f);
                c.localScale = Vector3.Lerp(c.localScale, Vector3.one * (h ? 1.08f : 1f), Time.deltaTime * 14f);
            }
        }

        void ClearHover()
        {
            hoveredCard = -1;
            for (int i = 0; i < cards.Length; i++) { cards[i].position = CardHome(i); cards[i].localScale = Vector3.one; }
        }

        // 눈앞 확대 자세: 카드 뒷면(+Y)이 카메라를 보고, 카드 세로(+Z)가 화면 위쪽
        void ZoomPose(out Vector3 pos, out Quaternion rot)
        {
            var cam = Camera.main.transform;
            pos = cam.position + cam.forward * 0.5f - cam.up * 0.03f;
            rot = Quaternion.LookRotation(cam.up, -cam.forward);
        }

        Quaternion TableRot(bool up) => Quaternion.Euler(0, cardYaw, 0) * (up ? Quaternion.Euler(0, 0, 180) : Quaternion.identity);

        IEnumerator MoveCard(Transform c, Vector3 p0, Quaternion r0, float s0, Vector3 p1, Quaternion r1, float s1, float time, float arc = 0f)
        {
            for (float t = 0; t < time; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / time);
                c.SetPositionAndRotation(Vector3.Lerp(p0, p1, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * arc, Quaternion.Slerp(r0, r1, k));
                c.localScale = Vector3.one * Mathf.Lerp(s0, s1, k);
                yield return null;
            }
            c.SetPositionAndRotation(p1, r1); c.localScale = Vector3.one * s1;
        }

        IEnumerator ZoomIn(int i)
        {
            ZoomPose(out var p, out var r);
            ZoomLight(true);
            var c = cards[i];
            yield return MoveCard(c, c.position, c.rotation, c.localScale.x, p, r, 1f, 0.45f, 0.08f);
        }

        IEnumerator ZoomOut(int i, bool up)
        {
            var c = cards[i];
            faceUp[i] = up;
            yield return MoveCard(c, c.position, c.rotation, c.localScale.x, CardHome(i), TableRot(up), 1f, 0.45f, 0.06f);
            ZoomLight(false);
        }

        // 확정: 눈앞에서 천천히 뒤집히며 조금 더 커짐 (기획 102번)
        IEnumerator ZoomFlip(int i, float time)
        {
            var c = cards[i];
            var label = c.GetComponentInChildren<TextMesh>(true).gameObject;
            var r0 = c.rotation; var r1 = r0 * Quaternion.Euler(0, 0, 180);
            var p0 = c.position; var cam = Camera.main.transform; var p1 = p0 - cam.forward * 0.04f;
            for (float t = 0; t < time; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / time);
                c.SetPositionAndRotation(Vector3.Lerp(p0, p1, k), Quaternion.Slerp(r0, r1, k));
                c.localScale = Vector3.one * Mathf.Lerp(1f, 1.25f, k);
                label.SetActive(k > 0.5f);
                yield return null;
            }
            c.SetPositionAndRotation(p1, r1); c.localScale = Vector3.one * 1.25f;
            label.SetActive(true);
            faceUp[i] = true;
        }

        // ───────────────────────── 입력 ─────────────────────────

        bool ClickedThisFrame => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame
                                 && !(EventSystem.current && EventSystem.current.IsPointerOverGameObject());

        bool RayHit(out RaycastHit hit)
        {
            hit = default;
            var cam = Camera.main; if (!cam || Mouse.current == null) return false;
            return Physics.Raycast(cam.ScreenPointToRay(Mouse.current.position.ReadValue()), out hit, 20f);
        }

        int PollCardClick()
        {
            if (debugCard >= 0) { var d = debugCard; debugCard = -1; return d; }
            if (!ClickedThisFrame || !RayHit(out var hit)) return -1;
            return Array.IndexOf(cards, hit.collider.transform);
        }

        int PollSeatClick()
        {
            if (debugSeat >= 0) { var d = debugSeat; debugSeat = -1; return d; }
            if (!ClickedThisFrame || !RayHit(out var hit)) return -1;
            var seatsRoot = room.SeatAt(0).parent;
            for (var t = hit.collider.transform; t; t = t.parent)
                if (t.parent == seatsRoot) return t.GetSiblingIndex();
            return -1;
        }


        Action TakeButton() { var a = pendingButton; pendingButton = null; return a; }

        // ───────────────────────── 화면 표시 ─────────────────────────

        void BuildUi()
        {
            var cgo = new GameObject("CardUI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            cgo.transform.SetParent(transform, false);
            var canvas = cgo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 50;
            var sc = cgo.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 0.5f;
            if (!FindAnyObjectByType<EventSystem>())
                new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));

            var root = (RectTransform)cgo.transform;
            statusText = MakeText(root, "Status", new Vector2(0.5f, 1), new Vector2(0, -60), new Vector2(1500, 120), 34, TextAnchor.UpperCenter);
            timerText = MakeText(root, "Timer", new Vector2(0.5f, 1), new Vector2(0, -175), new Vector2(300, 90), 64, TextAnchor.UpperCenter);
            timerText.color = new Color(0.9f, 0.2f, 0.15f);
            secretText = MakeText(root, "Secret", new Vector2(0.5f, 0), new Vector2(0, 230), new Vector2(900, 70), 40, TextAnchor.MiddleCenter);
            secretText.color = new Color(1f, 0.85f, 0.5f);

            var list = new GameObject("Players", typeof(RectTransform)).GetComponent<RectTransform>();
            list.SetParent(root, false); list.anchorMin = list.anchorMax = list.pivot = new Vector2(0, 0); list.anchoredPosition = new Vector2(40, 40 + 4 * 44);
            playerRows = new Text[4];
            for (int i = 0; i < 4; i++)
            {
                playerRows[i] = MakeText(list, "Row" + i, new Vector2(0, 1), new Vector2(0, -i * 44), new Vector2(560, 44), 28, TextAnchor.MiddleLeft);
                ((RectTransform)playerRows[i].transform).pivot = new Vector2(0, 1);
            }

            buttonBar = new GameObject("Buttons", typeof(RectTransform), typeof(HorizontalLayoutGroup)).GetComponent<RectTransform>();
            buttonBar.SetParent(root, false); buttonBar.anchorMin = buttonBar.anchorMax = new Vector2(0.5f, 0); buttonBar.pivot = new Vector2(0.5f, 0);
            buttonBar.anchoredPosition = new Vector2(0, 90); buttonBar.sizeDelta = new Vector2(1400, 90);
            var hl = buttonBar.GetComponent<HorizontalLayoutGroup>(); hl.spacing = 24; hl.childAlignment = TextAnchor.MiddleCenter;
            hl.childControlWidth = hl.childControlHeight = false; hl.childForceExpandWidth = hl.childForceExpandHeight = false;
        }

        Text MakeText(RectTransform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize, TextAnchor align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Shadow));
            var rt = (RectTransform)go.transform; rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = new Vector2(anchor.x, anchor.y); rt.anchoredPosition = pos; rt.sizeDelta = size;
            var t = go.GetComponent<Text>(); t.font = font; t.fontSize = fontSize; t.alignment = align; t.color = new Color(0.92f, 0.9f, 0.86f);
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false;
            go.GetComponent<Shadow>().effectDistance = new Vector2(2, -2);
            return t;
        }

        void AddButton(string label, Action onClick)
        {
            var go = new GameObject("Btn", typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline));
            var rt = (RectTransform)go.transform; rt.SetParent(buttonBar, false); rt.sizeDelta = new Vector2(Mathf.Max(220, label.Length * 30 + 60), 76);
            go.GetComponent<Image>().color = new Color(0.08f, 0.07f, 0.07f, 0.88f);
            var ol = go.GetComponent<Outline>(); ol.effectColor = new Color(0.6f, 0.12f, 0.1f, 0.9f); ol.effectDistance = new Vector2(2, -2);
            var b = go.GetComponent<Button>();
            var cb = b.colors; cb.highlightedColor = new Color(1.6f, 0.9f, 0.9f); cb.pressedColor = new Color(0.7f, 0.7f, 0.7f); b.colors = cb;
            b.onClick.AddListener(() => pendingButton = onClick);
            var t = MakeText(rt, "Label", new Vector2(0.5f, 0.5f), Vector2.zero, rt.sizeDelta, 30, TextAnchor.MiddleCenter);
            ((RectTransform)t.transform).pivot = new Vector2(0.5f, 0.5f);
            t.text = label;
        }

        void ClearButtons() { foreach (Transform c in buttonBar) Destroy(c.gameObject); pendingButton = null; }

        void RefreshRows()
        {
            for (int i = 0; i < playerRows.Length; i++)
            {
                if (game == null || i >= game.Players.Count) { playerRows[i].text = ""; continue; }
                var p = game.Players[i];
                string hearts = new string('■', p.Hp) + new string('□', CardGame.StartHp - p.Hp);
                string role = !p.Alive ? "  탈락" : i == game.Attacker ? "  ◀ 차례" : i == game.Target ? "  ◀ 지목됨" : "";
                string name = room.LabelOf(i) == "나" ? "나" : room.LabelOf(i) + (i == me ? " (나)" : "");
                playerRows[i].text = $"{name,-10} {hearts}  거부권 {(p.VetoUsed ? 0 : 1)}{role}";
                playerRows[i].color = !p.Alive ? new Color(0.45f, 0.42f, 0.4f) : i == game.Attacker ? new Color(1f, 0.82f, 0.5f) : new Color(0.92f, 0.9f, 0.86f);
            }
        }
    }

    static class VecExt { public static Vector3 WithY(this Vector3 v, float y) { v.y = y; return v; } }
}
