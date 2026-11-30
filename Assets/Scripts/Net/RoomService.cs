using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace DeadFlock.Net
{
    /// <summary>
    /// 온라인 방: 방 만들기 / 코드로 참가 / 방 목록 / 준비 / 방장 권한(시작·인원·내보내기·비밀번호).
    /// 씬이 바뀌어도 살아 있는 하나뿐인 객체. 화면 쪽은 이 클래스의 이벤트만 듣는다.
    ///
    /// 저장하는 값
    ///  - 플레이어: "num"(수감 번호 A-001~999, 대기실 입장 때 배정), "ready"("1"/"0")
    ///  - 방: "state"("wait" / "start")
    /// </summary>
    public class RoomService : MonoBehaviour
    {
        public const int MinPlayers = 2, MaxPlayersLimit = 4, PinLength = 4;

        // 방 비밀번호는 숫자 4자리. 서버는 8자 이상을 요구해서, 보낼 때만 고정 글자를 앞에 붙인다.
        static string ServerPin(string pin) => string.IsNullOrEmpty(pin) ? null : "dfroom-" + pin;
        public static bool IsValidPin(string pin) => pin != null && pin.Length == PinLength && System.Text.RegularExpressions.Regex.IsMatch(pin, "^[0-9]+$");
        const string SessionType = "deadflock-room";
        const string KeyNumber = "num", KeyReady = "ready", KeyState = "state", KeyPin = "pin", KeyLock = "lock", KeySeats = "seats", KeyBird = "bird", KeyBirds = "birds";

        // 고를 수 있는 새 (게임 방 birdPrefabs 순서와 같음)
        public static readonly string[] BirdNames = { "비둘기", "까마귀", "올빼미", "갈매기" };
        // 방 없이 시험할 때 고른 새 (-1 = 안 고름)
        public static int OfflineBird = -1;

        static RoomService instance;
        public static RoomService Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = new GameObject("RoomService").AddComponent<RoomService>();
                    DontDestroyOnLoad(instance.gameObject);
                }
                return instance;
            }
        }

        public ISession Current { get; private set; }
        public bool InRoom => Current != null;
        public bool IsHost => Current != null && Current.IsHost;
        public string MyId => Current?.CurrentPlayer?.Id;

        /// <summary>방 안의 상태(사람·준비·속성)가 바뀔 때마다.</summary>
        public event Action RoomChanged;
        /// <summary>방장이 시작을 눌렀을 때 (모든 참가자에게 한 번).</summary>
        public event Action GameStarting;
        /// <summary>방에서 나가게 됐을 때 (내보내짐 / 방 사라짐). 이유 문구 포함.</summary>
        public event Action<string> Kicked;

        bool startRaised;
        Task initTask;

        // ---------- 준비 ----------

        public Task EnsureSignedIn()
        {
            if (initTask == null || initTask.IsFaulted) initTask = InitInternal();
            return initTask;
        }

        static async Task InitInternal()
        {
            await InitServicesAsync();
            // 로그인 화면을 거치지 않고 대기실을 바로 켠 시험용일 때만 임시 계정으로 접속.
            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        /// <summary>온라인 서비스 시작 (로그인은 하지 않음). 로그인 화면도 이걸 쓴다.</summary>
        public static async Task InitServicesAsync()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                var opts = new InitializationOptions();
#if UNITY_EDITOR
                // 같은 컴퓨터에서 여러 창으로 시험할 때 창마다 다른 플레이어가 되도록.
                opts.SetProfile(ProfileForThisEditor());
#else
                // 온라인 시험용 자동 플레이어(-dfauto)는 따로 된 임시 계정으로
                if (Environment.GetCommandLineArgs().Contains("-dfauto")) opts.SetProfile("auto" + UnityEngine.Random.Range(0, 100000));
#endif
                await UnityServices.InitializeAsync(opts);
            }
        }

#if UNITY_EDITOR
        static string ProfileForThisEditor()
        {
            // Multiplayer Play Mode의 가상 플레이어 창은 실행 인자에 고유 태그가 붙는다.
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i].Contains("vpId")) return "p" + Mathf.Abs(args[i + 1].GetHashCode() % 100000);
            return "main";
        }
#endif

        // ---------- 방 만들기 / 참가 / 목록 ----------

        public async Task CreateRoom(string roomName, int maxPlayers, string password)
        {
            await EnsureSignedIn();
            await LeaveRoom();
            var opts = new SessionOptions
            {
                Type = SessionType,
                Name = string.IsNullOrWhiteSpace(roomName) ? await NextRoomName() : roomName,
                MaxPlayers = Mathf.Clamp(maxPlayers, MinPlayers, MaxPlayersLimit),
                IsPrivate = false,
                Password = ServerPin(password),
                SessionProperties = new Dictionary<string, SessionProperty>
                {
                    [KeyState] = new SessionProperty("wait"),
                    // 방장만 볼 수 있게 숫자 비밀번호를 따로 보관 (서버 비밀번호는 다시 읽을 수 없음)
                    [KeyPin] = new SessionProperty(password ?? "", VisibilityPropertyOptions.Private),
                },
                PlayerProperties = MyStartProperties(),
            };
            GameNet.Ensure();               // 게임 중 행동을 주고받을 네트워크 (Relay)
            opts.WithRelayNetwork();
            Attach(await MultiplayerService.Instance.CreateSessionAsync(opts));
        }

        /// <summary>방 이름은 만든 순서대로 "대기실 01", "대기실 02"… (지금 열린 방 중 가장 큰 번호 + 1, 99 다음은 01).</summary>
        public async Task<string> NextRoomName()
        {
            int max = 0;
            try
            {
                var res = await MultiplayerService.Instance.QuerySessionsAsync(new QuerySessionsOptions { Count = 100 });
                foreach (var s in res.Sessions)
                {
                    var m = System.Text.RegularExpressions.Regex.Match(s.Name ?? "", @"(\d+)");
                    if (m.Success && int.TryParse(m.Groups[1].Value, out var n)) max = Mathf.Max(max, n);
                }
            }
            catch (Exception e) { Debug.LogWarning("[Room] 방 번호 조회 실패: " + e.Message); }
            int next = max % 99 + 1;
            return $"대기실 {next:00}";
        }

        /// <summary>방 이름에서 번호만 ("대기실 07" → "07").</summary>
        public string RoomNumber
        {
            get
            {
                var m = System.Text.RegularExpressions.Regex.Match(Current?.Name ?? "", @"(\d+)");
                return m.Success ? m.Groups[1].Value : "";
            }
        }

        public async Task JoinByCode(string code, string password = null)
        {
            await EnsureSignedIn();
            await LeaveRoom();
            var opts = new JoinSessionOptions { Type = SessionType, Password = ServerPin(password), PlayerProperties = MyStartProperties() };
            GameNet.Ensure();
            Attach(await MultiplayerService.Instance.JoinSessionByCodeAsync(code.Trim().ToUpperInvariant(), opts));
        }

        public async Task JoinById(string id, string password = null)
        {
            await EnsureSignedIn();
            await LeaveRoom();
            var opts = new JoinSessionOptions { Type = SessionType, Password = ServerPin(password), PlayerProperties = MyStartProperties() };
            GameNet.Ensure();
            Attach(await MultiplayerService.Instance.JoinSessionByIdAsync(id, opts));
        }

        public async Task<IList<ISessionInfo>> ListRooms()
        {
            await EnsureSignedIn();
            var q = new QuerySessionsOptions
            {
                Count = 50,
                FilterOptions = new List<FilterOption>
                {
                    new FilterOption(FilterField.AvailableSlots, "0", FilterOperation.Greater),
                    new FilterOption(FilterField.IsLocked, "false", FilterOperation.Equal),
                },
                SortOptions = new List<SortOption> { new SortOption(SortOrder.Descending, SortField.CreationTime) },
            };
            var res = await MultiplayerService.Instance.QuerySessionsAsync(q);
            return res.Sessions;
        }

        public async Task LeaveRoom()
        {
            if (Current == null) return;
            var s = Current;
            Detach();
            try { await s.LeaveAsync(); } catch (Exception e) { Debug.LogWarning("[Room] 나가기 오류: " + e.Message); }
        }

        // ---------- 대기실 안 ----------

        public async Task SetReady(bool ready)
        {
            if (Current == null) return;
            Current.CurrentPlayer.SetProperty(KeyReady, new PlayerProperty(ready ? "1" : "0", VisibilityPropertyOptions.Member));   // 처음 만들 때와 같은 공개 범위여야 저장됨
            await Current.SaveCurrentPlayerDataAsync();
        }

        public async Task Kick(string playerId)
        {
            if (!IsHost || playerId == MyId) return;
            await Current.AsHost().RemovePlayerAsync(playerId);
        }

        public async Task SetMaxPlayers(int max)
        {
            if (!IsHost) return;
            var h = Current.AsHost();
            max = Mathf.Clamp(max, Mathf.Max(MinPlayers, h.PlayerCount), MaxPlayersLimit);
            // 정원은 만든 뒤 바꿀 수 없어서, 정원보다 적게 받고 싶으면 남는 자리를 잠근다.
            h.SetProperty("cap", new SessionProperty(max.ToString()));
            h.IsLocked = ManualLocked || h.PlayerCount >= max;
            await h.SavePropertiesAsync();
        }

        public async Task SetPassword(string password)
        {
            if (!IsHost) return;
            var h = Current.AsHost();
            h.Password = ServerPin(password);
            h.SetProperty(KeyPin, new SessionProperty(password ?? "", VisibilityPropertyOptions.Private));
            await h.SavePropertiesAsync();
        }

        /// <summary>방장이 직접 잠갔는지 (자리가 남아도 아무도 못 들어옴).</summary>
        public bool ManualLocked => Current != null && Current.Properties.TryGetValue(KeyLock, out var l) && l.Value == "1";

        public async Task SetManualLock(bool locked)
        {
            if (!IsHost) return;
            var h = Current.AsHost();
            h.SetProperty(KeyLock, new SessionProperty(locked ? "1" : "0"));
            h.IsLocked = locked || h.PlayerCount >= Capacity;
            await h.SavePropertiesAsync();
        }

        public async Task StartGame()
        {
            if (!IsHost) return;
            var h = Current.AsHost();
            h.IsLocked = true; // 시작 후에는 아무도 못 들어옴
            // 기획 74번: 매 게임 랜덤 좌석. 플레이어 순서를 섞어 좌석 순서로 저장한다.
            var ids = h.Players.Select(p => p.Id).OrderBy(_ => UnityEngine.Random.value).ToList();
            h.SetProperty(KeySeats, new SessionProperty(string.Join(",", ids)));
            h.SetProperty(KeyBirds, new SessionProperty(string.Join(",", AssignBirds(ids))));
            h.SetProperty(KeyState, new SessionProperty("start"));
            await h.SavePropertiesAsync();
        }

        // ---------- 읽기 도우미 ----------

        /// <summary>방장에게만 보이는 방 비밀번호 (없으면 null).</summary>
        /// <summary>게임이 끝나면 방장이 방을 다음 판 준비 상태로 되돌린다 (시작 전 상태, 좌석 비움, 잠금은 인원 규칙대로).</summary>
        public async Task ResetForNextGame()
        {
            if (!IsHost) return;
            var h = Current.AsHost();
            h.SetProperty(KeyState, new SessionProperty("wait"));
            h.SetProperty(KeySeats, new SessionProperty(""));
            h.SetProperty(KeyBirds, new SessionProperty(""));
            h.IsLocked = ManualLocked || h.PlayerCount >= Capacity;
            try { await h.SavePropertiesAsync(); } catch (Exception e) { Debug.LogWarning(e.Message); }
        }

        public string HostPin => IsHost && Current.Properties.TryGetValue(KeyPin, out var p) && !string.IsNullOrEmpty(p.Value) ? p.Value : null;

        public int Capacity
        {
            get
            {
                if (Current == null) return 0;
                if (Current.Properties.TryGetValue("cap", out var c) && int.TryParse(c.Value, out var n)) return n;
                return Current.MaxPlayers;
            }
        }

        /// <summary>게임 방 좌석 순서 (플레이어 ID). 시작 전이면 빈 목록.</summary>
        public List<string> SeatOrder => Current != null && Current.Properties.TryGetValue(KeySeats, out var s) && !string.IsNullOrEmpty(s.Value) ? s.Value.Split(',').ToList() : new List<string>();

        public IReadOnlyList<IReadOnlyPlayer> Players => Current?.Players ?? (IReadOnlyList<IReadOnlyPlayer>)Array.Empty<IReadOnlyPlayer>();
        public static string NumberOf(IReadOnlyPlayer p) => p.Properties.TryGetValue(KeyNumber, out var v) ? v.Value : "A-???";

        // ---------- 닉네임 (11/30 지인 피드백: 번호 대신 직접 정한 이름) ----------
        public const int NickMax = 8;
        const string KeyNick = "nick", PrefNick = "df_nick";
        /// <summary>이 컴퓨터에 저장된 내 닉네임 (없으면 빈 문자열).</summary>
        public static string SavedNick => CleanNick(PlayerPrefs.GetString(PrefNick, ""));
        /// <summary>화면에 보일 이름: 닉네임이 있으면 닉네임, 없으면 수감 번호.</summary>
        public static string NameOf(IReadOnlyPlayer p) =>
            p.Properties.TryGetValue(KeyNick, out var v) && !string.IsNullOrWhiteSpace(v.Value) ? CleanNick(v.Value) : NumberOf(p);
        public static string CleanNick(string s)
        {
            s = (s ?? "").Replace("\n", " ").Replace("\r", " ").Replace(",", " ").Trim();
            return s.Length > NickMax ? s.Substring(0, NickMax) : s;
        }
        /// <summary>내 닉네임을 정함: 이 컴퓨터에 저장하고, 방에 있으면 모두에게 알림.</summary>
        public async Task SetNick(string nick)
        {
            nick = CleanNick(nick);
            PlayerPrefs.SetString(PrefNick, nick); PlayerPrefs.Save();
            if (Current == null) return;
            Current.CurrentPlayer.SetProperty(KeyNick, new PlayerProperty(nick, VisibilityPropertyOptions.Member));
            await Current.SaveCurrentPlayerDataAsync();
        }
        public static bool IsReady(IReadOnlyPlayer p) => p.Properties.TryGetValue(KeyReady, out var v) && v.Value == "1";
        public bool IsHostPlayer(IReadOnlyPlayer p) => Current != null && p.Id == Current.Host;
        public bool AllReady => Current != null && Current.Players.All(IsReady);

        // ---------- 새 고르기 (먼저 고른 사람 우선) ----------
        // 플레이어 값 "bird" = "번호|고른 시각(ms)". 같은 새를 동시에 고르면 시각이 빠른 쪽이 가진다.

        public static int BirdOf(IReadOnlyPlayer p)
        {
            if (p.Properties.TryGetValue(KeyBird, out var v) && !string.IsNullOrEmpty(v.Value) && int.TryParse(v.Value.Split('|')[0], out var b)) return b;
            return -1;
        }
        static long BirdTime(IReadOnlyPlayer p)
        {
            if (p.Properties.TryGetValue(KeyBird, out var v) && v.Value != null)
            { var parts = v.Value.Split('|'); if (parts.Length > 1 && long.TryParse(parts[1], out var t)) return t; }
            return long.MaxValue;
        }

        /// <summary>이 새를 가진 사람의 ID (없으면 null).</summary>
        public string BirdOwner(int bird) => Players.Where(p => BirdOf(p) == bird).OrderBy(BirdTime).Select(p => p.Id).FirstOrDefault();

        /// <summary>새를 고른다 (-1 = 고르기 취소). 다른 사람이 이미 가진 새면 false.</summary>
        public async Task<bool> SetBird(int bird)
        {
            if (Current == null) return false;
            var owner = bird >= 0 ? BirdOwner(bird) : null;
            if (owner != null && owner != MyId) return false;
            string val = bird < 0 ? "" : bird + "|" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            Current.CurrentPlayer.SetProperty(KeyBird, new PlayerProperty(val, VisibilityPropertyOptions.Member));
            await Current.SaveCurrentPlayerDataAsync();
            return true;
        }

        // 시작할 때 방장이 최종 배정: 먼저 고른 사람이 그 새를 갖고, 안 고른(또는 밀린) 사람은 남은 새 중 무작위.
        List<int> AssignBirds(List<string> seatIds)
        {
            var got = new Dictionary<string, int>();
            var used = new HashSet<int>();
            foreach (var p in Players.Where(p => BirdOf(p) >= 0).OrderBy(BirdTime))
            {
                int b = BirdOf(p);
                if (b < BirdNames.Length && used.Add(b)) got[p.Id] = b;
            }
            var left = Enumerable.Range(0, BirdNames.Length).Where(b => !used.Contains(b)).OrderBy(_ => UnityEngine.Random.value).ToList();
            return seatIds.Select(id =>
            {
                if (got.TryGetValue(id, out var b)) return b;
                if (left.Count == 0) return 0;
                b = left[0]; left.RemoveAt(0); return b;
            }).ToList();
        }

        /// <summary>게임 방 좌석별 새 번호 (SeatOrder와 같은 순서). 시작 전이면 빈 목록.</summary>
        public List<int> SeatBirds => Current != null && Current.Properties.TryGetValue(KeyBirds, out var s) && !string.IsNullOrEmpty(s.Value)
            ? s.Value.Split(',').Select(x => int.TryParse(x, out var b) ? b : 0).ToList() : new List<int>();

        // ---------- 내부 ----------

        Dictionary<string, PlayerProperty> MyStartProperties() => new Dictionary<string, PlayerProperty>
        {
            [KeyNumber] = new PlayerProperty(RandomNumber(), VisibilityPropertyOptions.Member),
            [KeyReady] = new PlayerProperty("0", VisibilityPropertyOptions.Member),
            [KeyBird] = new PlayerProperty("", VisibilityPropertyOptions.Member),
            [KeyNick] = new PlayerProperty(SavedNick, VisibilityPropertyOptions.Member),
        };

        static string RandomNumber() => "A-" + UnityEngine.Random.Range(1, 1000).ToString("000");

        void Attach(ISession s)
        {
            Current = s;
            startRaised = false;
            s.Changed += OnChanged;
            s.RemovedFromSession += OnRemoved;
            s.Deleted += OnDeleted;
            FixDuplicateNumber();
            RoomChanged?.Invoke();
        }

        void Detach()
        {
            if (Current == null) return;
            Current.Changed -= OnChanged;
            Current.RemovedFromSession -= OnRemoved;
            Current.Deleted -= OnDeleted;
            Current = null;
            RoomChanged?.Invoke();
        }

        // 같은 방 안에 같은 번호가 있으면 늦게 들어온 쪽이 다시 뽑는다 (기획 41번: 중복 금지).
        async void FixDuplicateNumber()
        {
            if (Current == null) return;
            var mine = NumberOf(Current.CurrentPlayer);
            var taken = new HashSet<string>(Current.Players.Where(p => p.Id != MyId).Select(NumberOf));
            if (!taken.Contains(mine)) return;
            string n; do n = RandomNumber(); while (taken.Contains(n));
            Current.CurrentPlayer.SetProperty(KeyNumber, new PlayerProperty(n, VisibilityPropertyOptions.Member));
            try { await Current.SaveCurrentPlayerDataAsync(); } catch (Exception e) { Debug.LogWarning(e.Message); }
        }

        void OnChanged()
        {
            if (Current == null) return;
            if (startRaised && Current.Properties.TryGetValue(KeyState, out var st0) && st0.Value != "start") startRaised = false;   // 다음 판 시작을 다시 알 수 있게
            if (!startRaised && Current.Properties.TryGetValue(KeyState, out var st) && st.Value == "start")
            {
                startRaised = true;
                GameStarting?.Invoke();
            }
            if (IsHost) KeepCapacityLock();
            RoomChanged?.Invoke();
        }

        async void KeepCapacityLock()
        {
            var h = Current.AsHost();
            if (Current.Properties.TryGetValue(KeyState, out var st) && st.Value == "start") return;
            bool shouldLock = ManualLocked || h.PlayerCount >= Capacity;
            if (h.IsLocked == shouldLock) return;
            h.IsLocked = shouldLock;
            try { await h.SavePropertiesAsync(); } catch (Exception e) { Debug.LogWarning(e.Message); }
        }

        void OnRemoved() { Detach(); Kicked?.Invoke("방장이 당신을 내보냈습니다"); }
        void OnDeleted() { Detach(); Kicked?.Invoke("방이 사라졌습니다"); }

        /// <summary>오류를 화면에 보여 줄 한국어 문장으로.</summary>
        public static string Explain(Exception e)
        {
            if (e is SessionException se)
            {
                switch (se.Error)
                {
                    case SessionError.SessionNotFound: return "방을 찾을 수 없습니다";
                    case SessionError.Forbidden: return "들어갈 수 없는 방입니다 (가득 찼거나, 잠겼거나, 비밀번호가 틀림)";
                    case SessionError.NotAuthorized: return "접속 권한이 없습니다";
                    case SessionError.RateLimitExceeded: return "요청이 너무 많습니다. 잠시 후 다시 시도하세요";
                    case SessionError.InvalidCreateSessionOptions:
                    case SessionError.InvalidParameter: return "입력값을 확인하세요 (비밀번호는 숫자 4자리)";
                }
            }
            if (e.Message != null && e.Message.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0)
                return e.Message.IndexOf("requires", StringComparison.OrdinalIgnoreCase) >= 0 ? "비밀번호가 걸린 방입니다" : "비밀번호가 맞지 않습니다";
            if (e is ServicesInitializationException || e is AuthenticationException || e.Message.Contains("project"))
                return "온라인 서비스에 연결할 수 없습니다 (프로젝트 연결 확인)";
            if (e is RequestFailedException) return "서버 요청이 실패했습니다";
            return "오류: " + e.Message;
        }
    }
}
