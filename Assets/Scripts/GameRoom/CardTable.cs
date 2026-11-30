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
    /// - 테이블 가운데에 카드 5장을 깔고, 차례·지목·고르기·거부·특수 카드 도전을 진행
    /// - 화면 왼쪽 위에 모두의 체력·거부권, 위쪽 가운데에 지금 상황 안내
    /// - 온라인: 방장이 심판(GameNet). 오프라인(방 없이 씬을 켬): 나 + 컴퓨터 플레이어

    /// </summary>
    public class CardTable : MonoBehaviour
    {
        [SerializeField] GameRoomController room;
        [SerializeField] ExecutionDirector exec;
        [SerializeField] Font font;
        public Font UiFont => font;
        [SerializeField] Material cardBack;
        [SerializeField] Material cardFace;
        [SerializeField] Texture2D[] faceTextures;   // 앞면 그림: 안전, 위험, 희귀 위험, 특수, 회복 (CardKind 순서)
        [SerializeField] Texture2D[] hudIcons;       // 참가자 목록: 체력 있음, 체력 없음, 거부권, 차례, 지목됨, 탈락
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
        RectTransform playerPanel;
        HudRow[] rows;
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

        /// <summary>확대한 카드의 확정/취소를 기다리는 중 (Esc = 카드 취소). 일시 메뉴가 Esc를 양보한다.</summary>
        public static bool EscCancelsCard;
        GameNet net;
        HostVoice voice;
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
            voice = HostVoice.Create(gameObject, room.SfxGroup);
            net = GameNet.Instance;
            net.ConnectionLost += OnConnectionLost;
            net.BeginMatch(room.Order, MyId);

            Say("진행자", net.Online ? "모든 분이 자리에 앉으실 때까지 잠시 기다려 주세요." : "게임을 시작하겠습니다.", net.Online ? HostVoice.Wait : null);
            NetEvent start = default;
            while (true)
            {
                if (net.Inbox.Count > 0) { var e = net.Inbox.Dequeue(); if (e.Op == NetOp.Start) { start = e; break; } }
                yield return null;
            }
            game = new CardGame(room.Order, start.A);
            game.BeginTurn();
            SpawnCards();
            Say("진행자", "게임을 시작하겠습니다. 차례가 된 분은 카드 세 장을 보고 한 분을 지목해 주세요.", HostVoice.Start_);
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
            Say("진행자", w == me ? "축하드립니다. 당신이 최후의 생존자입니다." : $"수고 많으셨습니다. 최후의 생존자는 {room.LabelOf(w)}입니다.", w == me ? HostVoice.WinMe : HostVoice.WinOther);
            yield return new WaitForSeconds(2f);

            // 기획 80·81번: 생존자만 벨트가 풀리고, 모두의 화면이 생존자를 비추는 CCTV로 바뀐다
            if (w == me) room.ShowMyBody();
            if (exec && exec.Cctv) { yield return exec.Cctv.Begin(room.SeatAt(w), w + 1); yield return new WaitForSeconds(0.8f); }
            var s = room.StrapsAt(w); if (s) s.Unlock();
            room.PlayClank();
            yield return new WaitForSeconds(3.5f);

            // 기획 82~97번: 수감 기록 결과 화면
            var rows = new List<ResultScreen.Row>
            {
                new ResultScreen.Row { Number = room.LabelOf(w), Me = w == me, Alive = true, Record = "최후의 생존자", Cards = CardsLine(w) }
            };
            for (int i = elimOrder.Count - 1; i >= 0; i--)   // 마지막에 탈락한 사람부터 (기획 88번)
            {
                int p = elimOrder[i];
                rows.Add(new ResultScreen.Row { Number = room.LabelOf(p), Me = p == me, Alive = false, Record = $"{elimCause[p]} ({elimTurn[p]}턴)", Cards = CardsLine(p) });
            }
            var rsv = FindAnyObjectByType<RoomService>();
            gameObject.AddComponent<ResultScreen>().Show(font, rows, rsv != null && rsv.InRoom ? rsv.RoomNumber : "", MyId,
                id => { int i = room.Order.ToList().IndexOf(id); return i < 0 ? "누군가" : i == me ? "당신" : room.LabelOf(i); });
        }

        // 사람마다 고른 카드 종류별 횟수 (결과 화면 '걸린 카드', 안전 카드는 빼고 보여 줌)
        readonly Dictionary<int, int[]> pickCounts = new Dictionary<int, int[]>();
        int[] PickCount(int p)
        {
            if (!pickCounts.TryGetValue(p, out var c)) pickCounts[p] = c = new int[System.Enum.GetValues(typeof(CardKind)).Length];
            return c;
        }
        string CardsLine(int p)
        {
            var c = PickCount(p);
            return $"위험 {c[(int)CardKind.Danger]}  희귀 {c[(int)CardKind.RareDanger]}  특수 {c[(int)CardKind.Special]}  회복 {c[(int)CardKind.Heal]}";
        }

        // 탈락 기록 (결과 화면용)
        readonly List<int> elimOrder = new List<int>();
        readonly Dictionary<int, string> elimCause = new Dictionary<int, string>();
        readonly Dictionary<int, int> elimTurn = new Dictionary<int, int>();
        void Record(int p, string cause)
        {
            if (elimOrder.Contains(p)) return;
            elimOrder.Add(p); elimCause[p] = cause; elimTurn[p] = game.Turn;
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
            Record(p, "연결 끊김");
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
                    if (e.Op == NetOp.Shuffle) { if (GameNet.Apply(game, e)) yield return ShuffleAnim(); continue; }   // 지목당한 사람이 카드를 섞음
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
            // 공격자만 5장의 앞면을 본다 (이 화면 주인이 공격자일 때만 앞면을 보여 줌)
            if (atk == me) for (int i = 0; i < cards.Length; i++) Flip(i, true, 0.35f);

            // 1) 지목
            if (Human(atk))
            {
                statusText.text = "당신의 차례입니다. 카드를 확인하고 지목할 상대를 클릭하세요.";
                voice?.Play(HostVoice.YourTurn);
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
                voice?.Play(HostVoice.Targeted);
                while (true)
                {
                    statusText.text = $"{room.LabelOf(atk)}이(가) 당신을 지목했습니다. 카드 한 장을 고르세요." + (game.CanShuffle ? "  (고르기 전에 한 번 섞을 수 있습니다)" : "");
                    ClearButtons();
                    bool shuffleAsked = false;
                    if (game.CanShuffle) AddButton("카드 섞기", () => { if (!shuffleAsked) { shuffleAsked = true; net.Request(new NetEvent(NetOp.Shuffle, 0, MyId)); } });
                    if (game.CanRefuse) AddButton("선택 거부 (체력 1칸)", () => refused = true);
                    clickedCard = -1;
                    bool reshown = false;
                    while (clickedCard < 0 && !refused)
                    {
                        if (PumpForfeit()) { ClearHover(); yield break; }
                        if (net.Inbox.Count > 0 && net.Inbox.Peek().Op == NetOp.Shuffle)
                        {
                            ClearHover();
                            if (GameNet.Apply(game, net.Inbox.Dequeue())) yield return ShuffleAnim();
                            reshown = true; break;   // 섞기 버튼 없이 다시 고르기 화면
                        }
                        HoverCards();
                        clickedCard = PollCardClick();
                        TakeButton()?.Invoke();
                        yield return null;
                    }
                    ClearHover();
                    if (refused) break;
                    if (reshown) continue;

                    yield return ZoomIn(clickedCard);
                    statusText.text = "이 카드를 고르시겠습니까?";
                    ClearButtons();
                    bool? ok = null;
                    AddButton("확정", () => ok = true);
                    AddButton("취소", () => ok = false);
                    EscCancelsCard = true;   // 이때 Esc는 카드 취소 (일시 메뉴 안 띄움)
                    while (ok == null)
                    {
                        if (PumpForfeit()) { EscCancelsCard = false; ResetCards(); yield break; }
                        TakeButton()?.Invoke();
                        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) ok = false;
                        yield return null;
                    }
                    EscCancelsCard = false;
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
                    // 컴퓨터도 가끔(35%) 고르기 전에 카드를 섞음 — 섞기 연출은 아래 Await에서 모두 함께 봄
                    if (room.IsBot(tgt) && game.CanShuffle && Random.value < 0.35f)
                    {
                        net.Request(new NetEvent(NetOp.Shuffle, 0, IdOf(tgt)));
                        yield return new WaitForSeconds(1.6f);
                    }
                    var p = game.Players[tgt];
                    bool refuse = room.IsBot(tgt) && game.CanRefuse && p.Hp >= 2 && Random.value < 0.15f;
                    net.Request(refuse ? new NetEvent(NetOp.Refuse, 0, IdOf(tgt)) : new NetEvent(NetOp.Pick, Random.Range(0, CardGame.HandSize), IdOf(tgt)));
                }
            }

            TurnOutcome o = null;
            yield return Await(e => o = e.Op == NetOp.Refuse ? game.Refuse() : game.Pick(e.A), NetOp.Pick, NetOp.Refuse);
            if (aborted) { if (zoomedCard >= 0) ResetCards(); yield break; }
            if (!o.Refused && o.Card.HasValue) PickCount(tgt)[(int)o.Card.Value]++;   // 결과 화면 '걸린 카드' 기록

            // 3) 결과 공개 (모두에게 동시에, 기획 103번)
            if (o.Refused)
            {
                statusText.text = $"{Name(tgt)} 선택을 거부했습니다. 체력 1칸이 줄어듭니다.";
                voice?.Play(HostVoice.Refuse);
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
                voice?.Play(o.Card == CardKind.Safe ? HostVoice.Safe : o.Card == CardKind.Danger ? HostVoice.Danger : o.Card == CardKind.RareDanger ? HostVoice.Rare : null);
                if (o.Card == CardKind.Danger) room.PlayClank();
                if (o.Card == CardKind.RareDanger) { room.PlayClank(); yield return new WaitForSeconds(0.25f); room.PlayClank(); }
                if (zoomedCard == idx)
                {
                    yield return new WaitForSeconds(1.4f);
                    yield return ZoomOut(idx, true);    // 결과를 보여 준 뒤 테이블에 앞면으로 내려놓음
                }
                zoomedCard = -1;
            }

            // 결과가 나온 뒤 남은 카드도 모두 앞면으로 — 이번 턴에 어떤 카드들이 있었는지 모두에게 공개 (11/29 테스트 피드백)
            bool revealed = false;
            for (int i = 0; i < cards.Length; i++) if (!faceUp[i]) { Flip(i, true, 0.7f); revealed = true; }
            if (revealed) yield return new WaitForSeconds(1.1f);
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
                Record(tgt, o.Refused ? "선택 거부" : o.Card == CardKind.Special ? "특수 카드" : o.Card == CardKind.RareDanger ? "희귀 위험 카드" : "위험 카드");
                statusText.text = tgt == me ? "" : $"{room.LabelOf(tgt)} 탈락.";
                if (tgt != me) voice?.Play(HostVoice.Out);
                ClearButtons(); timerText.text = "";
                if (exec) yield return exec.Execute(tgt, o.Card, tgt == me);
                else { yield return new WaitForSeconds(o.ExecutionSeconds); var bird = room.BirdAt(tgt); if (bird) bird.SetActive(false); }
                statusText.text = tgt == me ? "당신은 탈락했습니다. 남은 게임을 지켜봅니다." : "";
                if (tgt == me) voice?.Play(HostVoice.MeOut);
                yield return new WaitForSeconds(0.8f);
            }
        }

        // 특수 카드 도전 화면 (CRT 단말기)
        ChallengeScreen crt;
        ChallengeScreen Crt
        {
            get
            {
                if (crt) return crt;
                crt = new GameObject("ChallengeScreen").AddComponent<ChallengeScreen>();
                crt.transform.SetParent(transform, false);
                crt.Init(font, faceTextures, room.SfxGroup);
                return crt;
            }
        }

        string Who(int i) => i == me ? "당신" : room.LabelOf(i);

        IEnumerator Challenge(int atk, int tgt, Action<TurnOutcome> done)
        {
            Say("진행자", "특수 카드입니다. 마지막 기회를 드리겠습니다.", HostVoice.Special);
            yield return new WaitForSeconds(1.6f);
            statusText.text = "";
            yield return Crt.Open();

            // 발언 (30초) — 공격자만 비밀 카드 종류를 본다. 시간이 다 되면 방장이 '발언 종료'를 보낸다.
            float t = CardGame.SpeakSeconds;
            bool speakingDone = false, timeoutSent = false;
            float botAt = Bot(atk) ? CardGame.SpeakSeconds - Random.Range(2.5f, 5f) : -1f;
            Crt.ShowSpeaking(Human(atk), Who(atk), Who(tgt), game.SecretCard,
                k => net.Request(new NetEvent(NetOp.Claim, (int)k, MyId)),
                () => net.Request(new NetEvent(NetOp.EndSpeak, 0, MyId)));

            while (!speakingDone)
            {
                if (PumpForfeit()) { Crt.Close(); yield break; }
                while (net.Inbox.Count > 0 && net.Inbox.Peek().Op != NetOp.Forfeit)
                {
                    var e = net.Inbox.Dequeue();
                    if (e.Op == NetOp.Claim)
                    {
                        game.SetClaim((CardKind)e.A);
                        if (Human(atk)) Crt.ShowMyClaim(game.Claim.Value);
                    }
                    else if (e.Op == NetOp.EndSpeak) { game.EndSpeaking(); speakingDone = true; break; }
                }
                if (speakingDone) break;
                t -= Time.deltaTime;
                Crt.SetTimer(t, false);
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

            // 답변 (15초) — 마지막 5초는 붉은 숫자 + 경고음
            t = CardGame.AnswerSeconds;
            timeoutSent = false;
            botAt = Bot(tgt) ? CardGame.AnswerSeconds - Random.Range(2f, 6f) : -1f;
            Crt.ShowAnswering(Human(tgt), Who(atk), Who(tgt), game.Claim.Value,
                yes => net.Request(new NetEvent(NetOp.Answer, yes ? 1 : 0, MyId)));

            TurnOutcome r = null;
            while (r == null)
            {
                if (PumpForfeit()) { Crt.Close(); yield break; }
                if (net.Inbox.Count > 0 && net.Inbox.Peek().Op == NetOp.Answer)
                {
                    var e = net.Inbox.Dequeue();
                    r = game.Answer(e.A == 2 ? (bool?)null : e.A == 1);
                    break;
                }
                t -= Time.deltaTime;
                Crt.SetTimer(t, true);
                if (botAt > 0 && t <= botAt) { botAt = -1f; net.Request(new NetEvent(NetOp.Answer, Random.value < 0.5f ? 1 : 0, IdOf(tgt))); }
                if (t <= 0 && !timeoutSent && net.IsAuthority) { timeoutSent = true; net.Request(new NetEvent(NetOp.Answer, 2)); }   // 기획 117번
                yield return null;
            }

            // 판정: 녹색/붉은색 2초 → CRT 꺼짐
            yield return Crt.ShowResult(r.ChallengeWon == true, game.SecretCard, game.ClaimIsTrue, Who(atk), Who(tgt), r.TimedOut);
            statusText.text = r.ChallengeWon == true ? $"{Name(tgt)} 살아남았습니다." : $"{Name(tgt)} 틀렸습니다.";
            voice?.Play(r.ChallengeWon == true ? HostVoice.Survive : HostVoice.Wrong);
            done(r);
        }


        // ── 방장과 연결이 끊겼을 때 ──
        void OnConnectionLost()
        {
            StopAllCoroutines();
            if (crt) crt.Close();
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
            CardKind.Heal => o.Healed > 0 ? $"회복 카드. {Name(tgt)} 체력 1칸을 되찾았습니다." : $"회복 카드. 체력이 가득 차 있어 {Name(tgt)} 그대로입니다.",
            _ => ""
        };

        static string KindName(CardKind k) => k switch
        {
            CardKind.Safe => "안전", CardKind.Danger => "위험", CardKind.RareDanger => "희귀 위험", CardKind.Heal => "회복", _ => "특수"
        };

        static Color KindColor(CardKind k) => k switch
        {
            CardKind.Safe => new Color(0.78f, 0.75f, 0.64f),
            CardKind.Danger => new Color(0.55f, 0.08f, 0.06f),
            CardKind.RareDanger => new Color(0.75f, 0.28f, 0.04f),
            CardKind.Heal => new Color(0.12f, 0.4f, 0.18f),
            _ => new Color(0.22f, 0.08f, 0.3f)
        };

        void Say(string who, string line, string voiceKey = null) { statusText.text = $"[{who}] {line}"; voice?.Play(voiceKey); }

        // ───────────────────────── 카드 3D ─────────────────────────

        // 카드 5장이 테이블(지름 1.3m) 가운데 가로로 나란히 — 카드 폭 0.17m, 간격 0.035m (11/30: 3장 → 5장)
        static readonly float[] Slots = { -0.41f, -0.205f, 0f, 0.205f, 0.41f };

        int viewSeat = -1;   // 관전 중 남의 자리 시점이면 그 자리, 아니면 -1 (내 자리)

        /// <summary>관전: 카드 줄을 보고 있는 사람 자리 쪽으로 돌려서, 그 사람이 실제로 보는 배치와 같게.</summary>
        public void SetViewSeat(int seat)
        {
            viewSeat = seat;
            var mine = room.SeatAt(seat >= 0 ? seat : me);
            cardYaw = Quaternion.LookRotation((Vector3.zero - mine.position).WithY(0).normalized).eulerAngles.y;
            for (int i = 0; i < cards.Length; i++)
            {
                if (!cards[i]) continue;
                cards[i].position = CardHome(i);
                cards[i].rotation = TableRot(faceUp[i]);
            }
        }

        Vector3 CardHome(int i)
        {
            // 카드는 내 자리 쪽을 향해 가로로 나란히
            var c = tableCenter ? tableCenter.position : Vector3.zero;
            var mine = room.SeatAt(viewSeat >= 0 ? viewSeat : me);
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
                back.transform.localEulerAngles = new Vector3(90, 0, 0); back.transform.localScale = new Vector3(0.17f, 0.255f, 1);
                back.GetComponent<Renderer>().sharedMaterial = cardBack;

                var f = GameObject.CreatePrimitive(PrimitiveType.Quad); f.name = "Face";
                Destroy(f.GetComponent<Collider>());
                f.transform.SetParent(root, false); f.transform.localPosition = new Vector3(0, -0.002f, 0);
                f.transform.localEulerAngles = new Vector3(-90, 0, 0); f.transform.localScale = new Vector3(0.17f, 0.255f, 1);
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

        // 카드 섞기 연출 (11/30): 5장이 가운데로 모였다가 → 섞이는 소리 → 새 순서로 다시 펼쳐짐.
        // 앞면을 보고 있던 공격자는 섞인 뒤에도 앞면 그대로(자리만 바뀜), 나머지는 뒷면 그대로.
        IEnumerator ShuffleAnim()
        {
            statusText.text = $"{room.LabelOf(game.Target)}이(가) 카드를 섞습니다…";
            var from = cards.Select(c => c.position).ToArray();
            var c0 = new Vector3(tableCenter ? tableCenter.position.x : 0f, tableHeight, tableCenter ? tableCenter.position.z : 0f);
            for (float t = 0; t < 0.35f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / 0.35f);
                for (int i = 0; i < cards.Length; i++) cards[i].position = Vector3.Lerp(from[i], c0 + Vector3.up * (0.004f * i + 0.02f * Mathf.Sin(k * Mathf.PI)), k);
                yield return null;
            }
            // 모인 채로 몇 번 엇갈리며 섞임
            for (int n = 0; n < 4; n++)
            {
                int a = Random.Range(0, cards.Length);
                for (float t = 0; t < 0.12f; t += Time.deltaTime)
                {
                    float k = Mathf.Sin(t / 0.12f * Mathf.PI);
                    cards[a].position = c0 + Vector3.up * 0.03f + Quaternion.Euler(0, cardYaw, 0) * Vector3.right * 0.12f * k * (n % 2 == 0 ? 1 : -1);
                    yield return null;
                }
                cards[a].position = c0 + Vector3.up * 0.004f * a;
            }
            for (int i = 0; i < cards.Length; i++) ApplyFace(i);   // 섞인 순서대로 앞면 그림을 다시 입힘
            var at = cards.Select(c => c.position).ToArray();
            for (float t = 0; t < 0.4f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / 0.4f);
                for (int i = 0; i < cards.Length; i++) { cards[i].position = Vector3.Lerp(at[i], CardHome(i), k); cards[i].rotation = TableRot(faceUp[i]); }
                yield return null;
            }
            for (int i = 0; i < cards.Length; i++) { cards[i].position = CardHome(i); cards[i].rotation = TableRot(faceUp[i]); }
            statusText.text = $"{room.LabelOf(game.Target)}이(가) 카드를 섞었습니다.";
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
                ApplyFace(i);
            }
        }

        // i번째 자리 카드의 앞면 그림을 지금 규칙 상태(game.Cards[i])에 맞춤
        void ApplyFace(int i)
        {
            {
                var c = cards[i];
                var kind = game.Cards[i];
                var face = c.Find("Face");
                var mpb = new MaterialPropertyBlock();
                if (faceTextures != null && (int)kind < faceTextures.Length && faceTextures[(int)kind]) { mpb.SetTexture("_BaseMap", faceTextures[(int)kind]); mpb.SetVector("_BaseMap_ST", new Vector4(-1, -1, 1, 1)); mpb.SetColor("_BaseColor", CardTint); }   // 뒤집혀 놓이는 면이라 그림을 180° 돌림
                else mpb.SetColor("_BaseColor", KindColor(kind));   // 그림이 없을 때만 단색 + 글자
                face.GetComponent<Renderer>().SetPropertyBlock(mpb);
                var tm = c.GetComponentInChildren<TextMesh>(true);
                tm.gameObject.SetActive(false);
                bool hasArt = faceTextures != null && (int)kind < faceTextures.Length && faceTextures[(int)kind];
                tm.text = hasArt ? "" : kind == CardKind.RareDanger ? "희귀\n위험" : KindName(kind);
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
        static readonly Color CardTint = new Color(0.42f, 0.42f, 0.42f);   // 머리 위 조명에 그림이 날아가지 않게 (재질 색과 같게)

        void ZoomLight(bool on)
        {
            if (!zoomLight)
            {
                zoomLight = new GameObject("CardZoomLight").AddComponent<Light>();
                zoomLight.type = LightType.Point; zoomLight.range = 1.0f; zoomLight.intensity = 0.5f;   // 카드 색을 0.42로 낮춘 만큼 보정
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

            // 참가자 목록: 왼쪽 아래 어두운 철판 위에 [표식] 이름 [체력 병 5개] [자물쇠]
            playerPanel = new GameObject("Players", typeof(RectTransform), typeof(Image), typeof(Outline)).GetComponent<RectTransform>();
            playerPanel.SetParent(root, false); playerPanel.anchorMin = playerPanel.anchorMax = playerPanel.pivot = new Vector2(0, 0);
            playerPanel.anchoredPosition = new Vector2(32, 32);
            var pimg = playerPanel.GetComponent<Image>(); pimg.color = new Color(0.085f, 0.09f, 0.095f, 0.86f); pimg.raycastTarget = false;
            var pol = playerPanel.GetComponent<Outline>(); pol.effectColor = new Color(0.32f, 0.31f, 0.29f, 0.8f); pol.effectDistance = new Vector2(2, -2);
            rows = new HudRow[4];
            for (int i = 0; i < 4; i++)
            {
                var r = new HudRow();
                r.root = new GameObject("Row" + i, typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
                r.root.SetParent(playerPanel, false); r.root.anchorMin = r.root.anchorMax = r.root.pivot = new Vector2(0, 1);
                r.root.anchoredPosition = new Vector2(0, -RowPad - i * RowH); r.root.sizeDelta = new Vector2(PanelW, RowH);
                r.group = r.root.GetComponent<CanvasGroup>();
                if (i > 0)
                {
                    var line = Icon(r.root, null, new Vector2(PanelW / 2f, 0), new Vector2(PanelW - 28, 1));
                    line.color = new Color(0.3f, 0.29f, 0.27f, 0.5f);
                }
                r.mark = Icon(r.root, null, new Vector2(34, -RowH / 2f), new Vector2(36, 36));
                r.name = MakeText(r.root, "Name", new Vector2(0, 1), new Vector2(62, -RowH / 2f + 18), new Vector2(190, 36), 26, TextAnchor.MiddleLeft);
                r.name.horizontalOverflow = HorizontalWrapMode.Overflow;
                r.hp = new RawImage[CardGame.StartHp];
                for (int h = 0; h < r.hp.Length; h++) r.hp[h] = Icon(r.root, Hud(0), new Vector2(272 + h * 34, -RowH / 2f), new Vector2(34, 34));
                r.veto = Icon(r.root, Hud(2), new Vector2(272 + r.hp.Length * 34 + 22, -RowH / 2f), new Vector2(32, 32));
                rows[i] = r;
            }
            playerPanel.gameObject.SetActive(false);

            buttonBar = new GameObject("Buttons", typeof(RectTransform), typeof(HorizontalLayoutGroup)).GetComponent<RectTransform>();
            buttonBar.SetParent(root, false); buttonBar.anchorMin = buttonBar.anchorMax = new Vector2(0.5f, 0); buttonBar.pivot = new Vector2(0.5f, 0);
            buttonBar.anchoredPosition = new Vector2(0, 90); buttonBar.sizeDelta = new Vector2(1400, 90);
            var hl = buttonBar.GetComponent<HorizontalLayoutGroup>(); hl.spacing = 24; hl.childAlignment = TextAnchor.MiddleCenter;
            hl.childControlWidth = hl.childControlHeight = false; hl.childForceExpandWidth = hl.childForceExpandHeight = false;
        }

        Text MakeText(RectTransform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize, TextAnchor align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));   // 그림자 없음: 작은 화면에서 글자가 번져 보여서 뺌
            var rt = (RectTransform)go.transform; rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = new Vector2(anchor.x, anchor.y); rt.anchoredPosition = pos; rt.sizeDelta = size;
            var t = go.GetComponent<Text>(); t.font = font; t.fontSize = fontSize; t.alignment = align; t.color = new Color(0.92f, 0.9f, 0.86f);
            t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false;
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

        const float PanelW = 500, RowH = 54, RowPad = 10;

        class HudRow { public RectTransform root; public CanvasGroup group; public RawImage mark, veto; public RawImage[] hp; public Text name; }

        Texture2D Hud(int i) => hudIcons != null && i < hudIcons.Length ? hudIcons[i] : null;

        RawImage Icon(RectTransform parent, Texture tex, Vector2 center, Vector2 size)
        {
            var go = new GameObject("Icon", typeof(RectTransform), typeof(RawImage));
            var rt = (RectTransform)go.transform; rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0.5f, 0.5f); rt.anchoredPosition = center; rt.sizeDelta = size;
            var ri = go.GetComponent<RawImage>(); ri.texture = tex; ri.raycastTarget = false;
            return ri;
        }

        void LateUpdate()
        {
            // 차례 화살표 깜빡임
            if (rows == null || game == null) return;
            for (int i = 0; i < rows.Length && i < game.Players.Count; i++)
            {
                if (rows[i].mark.enabled && rows[i].mark.texture == Hud(3))
                    rows[i].mark.color = new Color(1, 1, 1, 0.65f + 0.35f * Mathf.Sin(Time.time * 4f));
                // 음성 채팅: 말하는 사람 이름을 초록색으로 (11/30)
                bool talk = speaking.Contains(i);
                if (talk) rows[i].name.color = new Color(0.45f, 1f, 0.55f);
                else if (wasSpeaking.Contains(i)) RefreshRows();
            }
            wasSpeaking.Clear(); wasSpeaking.UnionWith(speaking);
        }

        readonly HashSet<int> speaking = new HashSet<int>(), wasSpeaking = new HashSet<int>();
        /// <summary>음성 채팅에서 이 자리 사람이 말하는 중인지 (VoiceChat이 알려 줌).</summary>
        public void SetSpeaking(int seat, bool on) { if (on) speaking.Add(seat); else speaking.Remove(seat); }

        void RefreshRows()
        {
            int n = game == null ? 0 : game.Players.Count;
            playerPanel.gameObject.SetActive(n > 0);
            playerPanel.sizeDelta = new Vector2(PanelW, RowPad * 2 + n * RowH);
            var bone = new Color(0.9f, 0.87f, 0.8f);
            for (int i = 0; i < rows.Length; i++)
            {
                var r = rows[i];
                r.root.gameObject.SetActive(i < n);
                if (i >= n) continue;
                var p = game.Players[i];
                bool turn = p.Alive && i == game.Attacker, targeted = p.Alive && i == game.Target && game.Phase != Phase.Targeting;

                r.group.alpha = p.Alive ? 1f : 0.5f;
                r.name.text = room.LabelOf(i) == "나" ? "나" : room.LabelOf(i) + (i == me ? " (나)" : "");
                r.name.color = !p.Alive ? new Color(0.55f, 0.52f, 0.5f) : turn ? new Color(1f, 0.9f, 0.7f) : bone;

                // 표식: 탈락 > 지목됨 > 차례 (없으면 숨김). 차례 화살표는 살짝 숨쉬듯 깜빡임
                Texture2D m = !p.Alive ? Hud(5) : targeted ? Hud(4) : turn ? Hud(3) : null;
                r.mark.texture = m; r.mark.enabled = m;
                r.mark.rectTransform.sizeDelta = !p.Alive ? new Vector2(70, 70) : new Vector2(36, 36);   // X 그림은 여백이 커서 크게
                r.mark.color = turn && !targeted ? new Color(1, 1, 1, 0.7f + 0.3f * Mathf.Sin(Time.time * 4f)) : Color.white;

                for (int h = 0; h < r.hp.Length; h++)
                {
                    bool full = h < p.Hp;
                    r.hp[h].texture = full ? Hud(0) : Hud(1);
                    r.hp[h].color = full ? Color.white : new Color(0.75f, 0.75f, 0.75f, 0.65f);
                }
                // 거부권을 쓰면 자물쇠가 어둡고 흐려짐
                r.veto.color = p.VetoUsed ? new Color(0.35f, 0.34f, 0.33f, 0.6f) : Color.white;
            }
        }
    }

    static class VecExt { public static Vector3 WithY(this Vector3 v, float y) { v.y = y; return v; } }
}
