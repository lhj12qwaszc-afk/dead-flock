using System;
using System.Collections.Generic;
using System.Linq;
using DeadFlock.Cards;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace DeadFlock.Net
{
    public enum NetOp : byte { Start = 1, Target, Pick, Refuse, Claim, EndSpeak, Answer, Forfeit, Hello, VoteStart, Vote, VoteResult, Leave, Shuffle }   // Shuffle: 지목당한 사람이 카드 섞기 (11/30)

    /// <summary>게임 중 주고받는 행동 하나. A의 뜻: 지목 자리 / 카드 번호 / 주장 종류 / 답(0 거짓, 1 진실, 2 시간 초과) / 시작 seed / 나간 자리.</summary>
    public struct NetEvent
    {
        public NetOp Op; public int A; public string Who;
        public NetEvent(NetOp op, int a = 0, string who = null) { Op = op; A = a; Who = who; }
        public override string ToString() => $"{Op}({A}) by {Who}";
    }

    /// <summary>
    /// 카드 게임 온라인 동기화.
    ///
    /// 방식: 방장이 심판. 모든 행동(지목·고르기·거부·주장·답)은 방장에게 "요청"으로 보내고,
    /// 방장은 자기가 가진 심판용 CardGame에 적용해 보고 규칙에 맞으면 모두에게 같은 순서로 "확정"을 보낸다.
    /// 모든 컴퓨터는 같은 seed로 CardGame을 만들고 확정된 행동을 같은 순서로 적용하므로 카드·체력·차례가 똑같아진다.
    /// 시간 초과(발언 30초·답변 15초)도 방장이 판정해서 보낸다. 게임 중 나간 사람은 방장이 탈락 처리한다.
    ///
    /// 오프라인(방 없이 게임 방 씬을 바로 켠 경우)에서는 같은 흐름을 이 컴퓨터 안에서만 돈다.
    /// </summary>
    public class GameNet : MonoBehaviour
    {
        const string ReqMsg = "df.req", EvMsg = "df.ev", LookMsg = "df.look";

        static GameNet instance;
        public static GameNet Instance => instance ? instance : Ensure();

        /// <summary>NetworkManager + UnityTransport + GameNet을 한 번만 만든다 (씬이 바뀌어도 유지).</summary>
        public static GameNet Ensure()
        {
            if (instance) return instance;
            var go = new GameObject("Net");
            DontDestroyOnLoad(go);
            var transport = go.AddComponent<UnityTransport>();
            transport.DisconnectTimeoutMS = 10000;   // 게임 중 나간 사람을 10초 안에 알아챔 (기본 30초)
            var nm = go.AddComponent<NetworkManager>();
            nm.NetworkConfig ??= new NetworkConfig();
            nm.NetworkConfig.NetworkTransport = transport;
            nm.NetworkConfig.EnableSceneManagement = false;   // 씬은 각자 넘어간다 (대기실 → 복도 → 게임 방)
            nm.NetworkConfig.ConnectionApproval = false;
            instance = go.AddComponent<GameNet>();
            instance.nm = nm;
            nm.OnClientDisconnectCallback += instance.OnDisconnect;
            return instance;
        }

        NetworkManager nm;
        CustomMessagingManager registeredOn;

        public bool Online => nm && nm.IsListening;
        public bool IsAuthority => !Online || nm.IsServer;

        /// <summary>확정된 행동이 순서대로 쌓인다. 게임 화면(CardTable)이 하나씩 꺼내 적용한다.</summary>
        public readonly Queue<NetEvent> Inbox = new Queue<NetEvent>();

        /// <summary>방장과의 연결이 끊김 (방장이 아닌 사람에게만).</summary>
        public event Action ConnectionLost;

        // ── 심판 (방장 / 오프라인) ──
        CardGame referee;
        List<string> order;
        readonly HashSet<string> hello = new HashSet<string>();
        readonly Dictionary<ulong, string> clientPlayer = new Dictionary<ulong, string>();
        float helloDeadline;
        bool matchOpen, started;

        // ───────────── 게임 시작 / 끝 ─────────────

        /// <summary>게임 방에 들어와 앉았을 때. 방장은 모두가 들어올 때까지(최대 25초) 기다렸다 시작을 보낸다.</summary>
        public void BeginMatch(IReadOnlyList<string> seatOrder, string myId)
        {
            Inbox.Clear();
            order = seatOrder.ToList();
            this.myId = myId;
            referee = null; started = false; matchOpen = true;
            voteOpen = false; votes.Clear(); left.Clear();
            if (IsAuthority)
            {
                helloDeadline = Time.unscaledTime + 25f;
                hello.Add(myId);
                if (!Online) foreach (var id in order) hello.Add(id);   // 오프라인: 컴퓨터 플레이어는 바로 준비
            }
            else Send(new NetEvent(NetOp.Hello, 0, myId));
        }

        public void EndMatch()
        {
            matchOpen = false; started = false; referee = null; order = null;
            hello.Clear(); Inbox.Clear();
            voteOpen = false; votes.Clear(); left.Clear();
        }

        // ───────────── 행동 요청 ─────────────

        /// <summary>
        /// 행동 요청. who = 행동하는 플레이어 ID (내 행동이면 내 ID, 오프라인 컴퓨터면 그 ID).
        /// who가 null이면 방장 판정(시간 초과 등) — 방장에게서만 의미가 있다.
        /// </summary>
        public void Request(NetEvent e)
        {
            if (IsAuthority) Process(e, e.Who, internalCall: e.Who == null);
            else if (e.Who != null) Send(e);
        }

        void Process(NetEvent e, string sender, bool internalCall)
        {
            if (!started || referee == null) return;
            if (!internalCall && !Allowed(e, sender)) { Debug.Log($"[GameNet] 거절: {e} (보낸 사람 {sender})"); return; }
            if (!Apply(referee, e)) { Debug.Log($"[GameNet] 규칙에 안 맞음: {e}"); return; }
            if (referee.Phase == Phase.Resolved) referee.NextTurn();   // 화면 쪽도 연출 뒤 NextTurn을 부른다
            Broadcast(e);
        }

        bool Allowed(NetEvent e, string sender)
        {
            if (sender == null || order == null) return false;
            int s = order.IndexOf(sender);
            switch (e.Op)
            {
                case NetOp.Target: case NetOp.Claim: case NetOp.EndSpeak: return s == referee.Attacker;
                case NetOp.Pick: case NetOp.Refuse: case NetOp.Shuffle: return s == referee.Target;
                case NetOp.Answer: return s == referee.Target && e.A != 2;
                default: return false;   // Start / Forfeit는 방장만
            }
        }

        /// <summary>확정된 행동을 CardGame에 적용 (심판과 화면이 같은 함수를 쓴다). 규칙에 안 맞으면 false.</summary>
        public static bool Apply(CardGame g, NetEvent e)
        {
            try
            {
                switch (e.Op)
                {
                    case NetOp.Target: g.ChooseTarget(e.A); return true;
                    case NetOp.Pick: g.Pick(e.A); return true;
                    case NetOp.Refuse: g.Refuse(); return true;
                    case NetOp.Shuffle: if (!g.CanShuffle) return false; g.Shuffle(); return true;
                    case NetOp.Claim: g.SetClaim((CardKind)e.A); return true;
                    case NetOp.EndSpeak: if (g.Phase != Phase.Speaking) return false; g.EndSpeaking(); return true;
                    case NetOp.Answer: g.Answer(e.A == 2 ? (bool?)null : e.A == 1); return true;
                    case NetOp.Forfeit: return g.Players[e.A].Alive && (g.Forfeit(e.A) || true);
                    default: return false;
                }
            }
            catch (InvalidOperationException) { return false; }
        }

        void Broadcast(NetEvent e)
        {
            Inbox.Enqueue(e);
            if (!Online) return;
            foreach (var id in nm.ConnectedClientsIds)
                if (id != NetworkManager.ServerClientId) SendTo(EvMsg, id, e);
        }

        // ───────────── 매 프레임 ─────────────

        void Update()
        {
            if (nm && nm.CustomMessagingManager != null && registeredOn != nm.CustomMessagingManager)
            {
                registeredOn = nm.CustomMessagingManager;
                registeredOn.RegisterNamedMessageHandler(ReqMsg, OnRequest);
                registeredOn.RegisterNamedMessageHandler(EvMsg, OnEvent);
                registeredOn.RegisterNamedMessageHandler(LookMsg, OnLook);
            }

            if (IsAuthority && voteOpen) CheckVote();

            // 방장: 모두 들어왔거나 25초가 지나면 시작. 안 들어온 사람은 탈락 처리.
            if (IsAuthority && matchOpen && !started && order != null &&
                (order.All(hello.Contains) || Time.unscaledTime > helloDeadline))
            {
                started = true;
                int seed = UnityEngine.Random.Range(int.MinValue, int.MaxValue);
                referee = new CardGame(order, seed);
                referee.BeginTurn();
                Broadcast(new NetEvent(NetOp.Start, seed));
                for (int i = 0; i < order.Count; i++)
                    if (!hello.Contains(order[i])) Process(new NetEvent(NetOp.Forfeit, i), null, true);
            }
        }

        // ───────────── 재경기 투표 (기획 93~97번) ─────────────
        //
        // 누군가 '다시 플레이'를 누르면 투표 시작 (누른 사람은 찬성). 15초 안에 남아 있는 전원이 찬성해야 통과.
        // 반대가 하나라도 있거나 15초 안에 답하지 않은 사람이 있으면 부결. 방장이 집계해서 결과를 보낸다.

        /// <summary>투표 시작(A=투표를 연 자리) / 누가 투표함(A=1 찬성, 0 반대) / 결과(A=1 통과, 0 부결).</summary>
        public event Action<NetEvent> VoteEvent;
        public const float VoteSeconds = 15f;

        readonly Dictionary<string, bool> votes = new Dictionary<string, bool>();
        readonly HashSet<string> left = new HashSet<string>();   // 결과 화면을 떠났거나 연결이 끊긴 사람
        bool voteOpen; float voteEnd;
        string myId;

        public void RequestVoteStart(string me) => SendVote(new NetEvent(NetOp.VoteStart, 0, me));
        public void RequestVote(string me, bool yes) => SendVote(new NetEvent(NetOp.Vote, yes ? 1 : 0, me));
        /// <summary>결과 화면을 떠남 (대기실·메인 메뉴로). 투표 대상에서 빠진다.</summary>
        public void RequestLeave(string me) => SendVote(new NetEvent(NetOp.Leave, 0, me));

        void SendVote(NetEvent e)
        {
            if (IsAuthority) HandleVote(e);
            else Send(e);
        }

        void HandleVote(NetEvent e)
        {
            if (order == null || e.Who == null) return;
            switch (e.Op)
            {
                case NetOp.Leave:
                    left.Add(e.Who);
                    break;
                case NetOp.VoteStart:
                    if (voteOpen) { HandleVote(new NetEvent(NetOp.Vote, 1, e.Who)); return; }
                    voteOpen = true; voteEnd = Time.unscaledTime + VoteSeconds; votes.Clear();
                    BroadcastVote(new NetEvent(NetOp.VoteStart, order.IndexOf(e.Who), e.Who));
                    HandleVote(new NetEvent(NetOp.Vote, 1, e.Who));
                    return;
                case NetOp.Vote:
                    if (!voteOpen || votes.ContainsKey(e.Who)) return;
                    votes[e.Who] = e.A == 1;
                    BroadcastVote(new NetEvent(NetOp.Vote, e.A, e.Who));
                    break;
            }
            CheckVote();
        }

        IEnumerable<string> Voters => order.Where(id => !left.Contains(id) && (id == myId || (Online && clientPlayer.ContainsValue(id))));   // 오프라인 컴퓨터는 투표 안 함

        void CheckVote()
        {
            if (!voteOpen) return;
            var voters = Voters.ToList();
            bool anyNo = votes.Any(v => !v.Value);
            bool allYes = voters.Count > 0 && voters.All(id => votes.TryGetValue(id, out var y) && y);
            bool timeUp = Time.unscaledTime > voteEnd;
            if (anyNo || allYes || timeUp)
            {
                voteOpen = false;
                BroadcastVote(new NetEvent(NetOp.VoteResult, allYes && !anyNo ? 1 : 0));
            }
        }

        void BroadcastVote(NetEvent e)
        {
            VoteEvent?.Invoke(e);
            if (!Online) return;
            foreach (var id in nm.ConnectedClientsIds)
                if (id != NetworkManager.ServerClientId) SendTo(EvMsg, id, e);
        }

        // ───────────── 보내기 / 받기 ─────────────

        void Send(NetEvent e)
        {
            if (!Online) return;
            SendTo(ReqMsg, NetworkManager.ServerClientId, e);
        }

        // ───────────── 고개 방향 (11/30): 둘러보는 방향을 다른 사람 화면의 내 새에 보여 줌 ─────────────
        // 규칙과 상관없는 꾸밈 정보라 심판을 거치지 않고, 잃어버려도 되는 빠른 전송으로 보낸다.
        // 참가자 → 방장 → 나머지 모두에게 전달.

        /// <summary>다른 사람의 고개 방향을 받음 (플레이어 ID, 좌우 각도, 위아래 각도).</summary>
        public event Action<string, float, float> LookReceived;

        public void SendLook(string me, float yaw, float pitch)
        {
            if (!Online || nm.CustomMessagingManager == null || string.IsNullOrEmpty(me)) return;
            if (nm.IsServer) { foreach (var id in nm.ConnectedClientsIds) if (id != NetworkManager.ServerClientId) SendLookTo(id, me, yaw, pitch); }
            else SendLookTo(NetworkManager.ServerClientId, me, yaw, pitch);
        }

        void SendLookTo(ulong client, string who, float yaw, float pitch)
        {
            using var w = new FastBufferWriter(64, Allocator.Temp);
            w.WriteValueSafe(who); w.WriteValueSafe((short)Mathf.RoundToInt(yaw * 10f)); w.WriteValueSafe((short)Mathf.RoundToInt(pitch * 10f));
            nm.CustomMessagingManager.SendNamedMessage(LookMsg, client, w, NetworkDelivery.UnreliableSequenced);
        }

        void OnLook(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out string who); r.ReadValueSafe(out short y); r.ReadValueSafe(out short p);
            float yaw = y / 10f, pitch = p / 10f;
            LookReceived?.Invoke(who, yaw, pitch);
            if (nm.IsServer)   // 방장: 보낸 사람 말고 나머지에게 전달
                foreach (var id in nm.ConnectedClientsIds)
                    if (id != NetworkManager.ServerClientId && id != sender) SendLookTo(id, who, yaw, pitch);
        }

        void SendTo(string msg, ulong client, NetEvent e)
        {
            using var w = new FastBufferWriter(256, Allocator.Temp);
            w.WriteValueSafe((byte)e.Op);
            w.WriteValueSafe(e.A);
            w.WriteValueSafe(e.Who ?? "");
            nm.CustomMessagingManager.SendNamedMessage(msg, client, w, NetworkDelivery.ReliableSequenced);
        }

        static NetEvent Read(FastBufferReader r)
        {
            r.ReadValueSafe(out byte op); r.ReadValueSafe(out int a); r.ReadValueSafe(out string who);
            return new NetEvent((NetOp)op, a, string.IsNullOrEmpty(who) ? null : who);
        }

        // 방장이 받음: 다른 사람의 요청
        void OnRequest(ulong sender, FastBufferReader r)
        {
            if (!nm.IsServer) return;
            var e = Read(r);
            if (e.Op == NetOp.VoteStart || e.Op == NetOp.Vote || e.Op == NetOp.Leave) { if (clientPlayer.TryGetValue(sender, out var vw)) HandleVote(new NetEvent(e.Op, e.A, vw)); return; }
            if (e.Op == NetOp.Hello) { if (e.Who != null) { clientPlayer[sender] = e.Who; hello.Add(e.Who); } return; }
            clientPlayer.TryGetValue(sender, out var who);
            Process(e, who, internalCall: false);
        }

        // 모두가 받음: 방장이 확정한 행동
        void OnEvent(ulong sender, FastBufferReader r)
        {
            if (nm.IsServer) return;
            var ev = Read(r);
            if (ev.Op == NetOp.VoteStart || ev.Op == NetOp.Vote || ev.Op == NetOp.VoteResult) { VoteEvent?.Invoke(ev); return; }
            Inbox.Enqueue(ev);
        }

        void OnDisconnect(ulong clientId)
        {
            if (nm.IsServer)
            {
                // 게임 중 누가 나감 → 탈락
                if (clientPlayer.TryGetValue(clientId, out var who))
                {
                    clientPlayer.Remove(clientId);
                    left.Add(who);
                    if (started && order != null) { int s = order.IndexOf(who); if (s >= 0) Process(new NetEvent(NetOp.Forfeit, s), null, true); }
                    else hello.Remove(who);
                }
            }
            else if (clientId == nm.LocalClientId || clientId == NetworkManager.ServerClientId)
            {
                if (matchOpen) ConnectionLost?.Invoke();
            }
        }
    }
}
