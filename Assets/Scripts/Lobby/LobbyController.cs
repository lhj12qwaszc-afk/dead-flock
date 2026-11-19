using System;
using System.Collections;
using System.Collections.Generic;
using DeadFlock.Net;
using DeadFlock.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadFlock.Lobby
{
    /// <summary>
    /// 대기실.
    /// - 온라인 방에 들어와 있으면: 참가자를 의자에 앉혀 보여 주고(번호표에 수감 번호), 준비 / 나가기.
    ///   방장은 게임 시작(모두 준비 시), 인원 바꾸기, 내보내기, 비밀번호를 쓸 수 있다.
    ///   방장이 시작하면 모두에게 붉은 경고등 점멸 후 게임 방으로 이동한다.
    /// - 방 없이 이 씬을 바로 켜면(시험용): '나' 한 명만 있는 예전 방식으로 동작한다.
    /// </summary>
    public class LobbyController : MonoBehaviour
    {
        [SerializeField] Button readyButton;
        [SerializeField] Text readyLabel;
        [SerializeField] Button leaveButton;
        [SerializeField] Text statusText;
        [SerializeField] Text noticeText;
        [SerializeField] WarningLight warningLight;
        [SerializeField] MainMenuAudio uiAudio;

        [Header("Online room")]
        [Tooltip("의자 순서대로 놓인 임시 캐릭터들 (Players 아래)")]
        [SerializeField] Transform seatsRoot;
        [SerializeField] Text roomInfoText;
        [SerializeField] RectTransform playerList;
        [SerializeField] GameObject playerRowTemplate;
        [SerializeField] GameObject hostPanel;
        [SerializeField] Button startButton;
        [SerializeField] Button[] capacityButtons; // 2, 3, 4
        [SerializeField] InputField passwordInput;
        [SerializeField] Button passwordApply;
        [SerializeField] Button lockButton;

        [Header("Scenes")]
        [SerializeField] string mainMenuScene = "MainMenu";
        [SerializeField] string gameRoomScene = "GameRoom";

        [Header("Offline test")]
        [SerializeField, Range(1, 4)] int playerCount = 1;
        [Tooltip("에디터에서 혼자 시험할 때 방장 혼자서도 시작할 수 있게")]
        [SerializeField] bool allowSoloStartInEditor = true;

        RoomService room;
        bool Online => room != null && room.InRoom;
        int readyCount;
        bool localReady;
        bool leaving, starting, busy;
        readonly List<GameObject> rows = new List<GameObject>();
        static readonly Color Cream = new Color(0.94f, 0.86f, 0.78f), Faded = new Color(0.94f, 0.86f, 0.78f, 0.35f);

        void Awake()
        {
            readyButton.onClick.AddListener(ToggleReady);
            leaveButton.onClick.AddListener(Leave);
            if (startButton) startButton.onClick.AddListener(HostStart);
            if (capacityButtons != null)
                for (int i = 0; i < capacityButtons.Length; i++) { int n = i + 2; capacityButtons[i].onClick.AddListener(() => SetCapacity(n)); }
            if (passwordApply) passwordApply.onClick.AddListener(ApplyPassword);
            if (lockButton) lockButton.onClick.AddListener(ToggleLock);
            if (playerRowTemplate) playerRowTemplate.SetActive(false);
        }

        void OnEnable()
        {
            if (RoomServiceExists())
            {
                room = RoomService.Instance;
                room.RoomChanged += Refresh;
                room.GameStarting += OnGameStarting;
                room.Kicked += OnKicked;
            }
        }

        void OnDisable()
        {
            if (room == null) return;
            room.RoomChanged -= Refresh;
            room.GameStarting -= OnGameStarting;
            room.Kicked -= OnKicked;
        }

        static bool RoomServiceExists() => FindAnyObjectByType<RoomService>() != null;

        void Start()
        {
            MenuButtonFocus.MuteNextSelect = true;
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(readyButton.gameObject);
            MenuButtonFocus.MuteNextSelect = false;
            noticeText.text = "";
            if (passwordInput) { passwordInput.characterLimit = RoomService.PinLength; passwordInput.contentType = InputField.ContentType.Pin; }
            Refresh();
        }

        // ---------- 준비 ----------

        async void ToggleReady()
        {
            if (leaving || starting || busy) return;
            Click();
            if (!Online)
            {
                localReady = !localReady;
                readyCount = Mathf.Clamp(readyCount + (localReady ? 1 : -1), 0, playerCount);
                Refresh();
                if (readyCount == playerCount) BeginCountdown();
                else if (warningLight.IsRunning) { warningLight.Stop(); noticeText.text = ""; }
                return;
            }
            busy = true;
            try { await room.SetReady(!RoomService.IsReady(room.Current.CurrentPlayer)); }
            catch (Exception e) { noticeText.text = RoomService.Explain(e); }
            busy = false;
            Refresh();
        }

        // ---------- 방장 ----------

        async void HostStart()
        {
            if (!Online || !room.IsHost || starting || busy) return;
            if (!CanHostStart()) { noticeText.text = "모두 준비해야 시작할 수 있습니다"; return; }
            Click();
            busy = true;
            try { await room.StartGame(); }
            catch (Exception e) { noticeText.text = RoomService.Explain(e); }
            busy = false;
        }

        bool CanHostStart()
        {
            if (!Online) return false;
            int n = room.Current.PlayerCount;
            bool enough = n >= RoomService.MinPlayers;
#if UNITY_EDITOR
            if (allowSoloStartInEditor) enough = true;
#endif
            if (!enough) return false;
            foreach (var p in room.Players)
                if (!room.IsHostPlayer(p) && !RoomService.IsReady(p)) return false;
            return true;
        }

        async void SetCapacity(int n)
        {
            if (!Online || !room.IsHost || busy) return;
            if (n < room.Current.PlayerCount) { noticeText.text = "지금 인원보다 적게 줄일 수 없습니다"; return; }
            Click();
            busy = true;
            try { await room.SetMaxPlayers(n); noticeText.text = ""; }
            catch (Exception e) { noticeText.text = RoomService.Explain(e); }
            busy = false;
            Refresh();
        }

        async void ToggleLock()
        {
            if (!Online || !room.IsHost || busy || starting) return;
            Click();
            busy = true;
            bool lockNow = !room.ManualLocked;
            try { await room.SetManualLock(lockNow); noticeText.text = lockNow ? "방을 잠갔습니다. 아무도 들어올 수 없습니다" : "잠금을 풀었습니다"; }
            catch (Exception e) { noticeText.text = RoomService.Explain(e); }
            busy = false;
            Refresh();
        }

        async void ApplyPassword()
        {
            if (!Online || !room.IsHost || busy) return;
            var pw = passwordInput.text;
            if (pw.Length > 0 && !RoomService.IsValidPin(pw)) { noticeText.text = "비밀번호는 숫자 4자리"; return; }
            Click();
            busy = true;
            try { await room.SetPassword(pw); noticeText.text = pw.Length > 0 ? "비밀번호를 걸었습니다" : "비밀번호를 풀었습니다"; }
            catch (Exception e) { noticeText.text = RoomService.Explain(e); }
            busy = false;
        }

        async void Kick(string playerId)
        {
            if (!Online || !room.IsHost || busy || starting) return;
            Click();
            busy = true;
            try { await room.Kick(playerId); }
            catch (Exception e) { noticeText.text = RoomService.Explain(e); }
            busy = false;
        }

        // ---------- 시작 / 나가기 ----------

        void OnGameStarting() => BeginCountdown();

        void BeginCountdown()
        {
            if (starting) return;
            starting = true;
            noticeText.text = "곧 게임이 시작됩니다";
            readyButton.interactable = false;
            if (hostPanel) hostPanel.SetActive(false);
            warningLight.Play(OnCountdownFinished);
        }

        void OnCountdownFinished()
        {
            if (Application.CanStreamedLevelBeLoaded(gameRoomScene))
            {
                leaving = true;
                SceneManager.LoadScene(gameRoomScene);
                return;
            }
            Debug.LogWarning($"[Lobby] '{gameRoomScene}' 씬이 아직 없습니다.");
            noticeText.text = "게임 방은 아직 준비 중입니다";
            warningLight.Stop();
            starting = false;
            readyButton.interactable = true;
            localReady = false; readyCount = 0;
            Refresh();
        }

        async void Leave()
        {
            if (leaving) return;
            leaving = true;
            Click();
            warningLight.Stop();
            readyButton.interactable = leaveButton.interactable = false;
            if (Online) { try { await room.LeaveRoom(); } catch { } }
            StartCoroutine(LoadAfter(0.35f, mainMenuScene));
        }

        void OnKicked(string reason)
        {
            if (leaving) return;
            leaving = true;
            warningLight.Stop();
            noticeText.text = reason;
            readyButton.interactable = leaveButton.interactable = false;
            StartCoroutine(LoadAfter(2.5f, mainMenuScene));
        }

        static IEnumerator LoadAfter(float seconds, string scene)
        {
            yield return new WaitForSecondsRealtime(seconds);
            SceneManager.LoadScene(scene);
        }

        // ---------- 화면 ----------

        void Refresh()
        {
            if (this == null) return;
            if (!Online)
            {
                readyLabel.text = localReady ? "준비 취소" : "준비";
                statusText.text = $"준비 완료  {readyCount} / {playerCount}";
                if (roomInfoText) roomInfoText.text = "";
                if (hostPanel) hostPanel.SetActive(false);
                ShowSeats(null);
                ClearRows();
                return;
            }

            var s = room.Current;
            var players = room.Players;
            bool host = room.IsHost;
            int ready = 0, others = 0;
            foreach (var p in players) { if (room.IsHostPlayer(p)) continue; others++; if (RoomService.IsReady(p)) ready++; }

            readyButton.gameObject.SetActive(!host);
            readyLabel.text = RoomService.IsReady(s.CurrentPlayer) ? "준비 취소" : "준비";
            statusText.text = $"인원 {players.Count} / {room.Capacity}   ·   준비 {ready} / {others}";
            if (roomInfoText)
            {
                string pw = room.HostPin != null ? $"   ·   비밀번호  {room.HostPin}" : (s.HasPassword ? "   ·   비밀번호 있음" : "");
                roomInfoText.text = $"{s.Name}\n참가 코드  {s.Code}" + pw;
            }

            SetWallNumber(room.RoomNumber);
            if (hostPanel) hostPanel.SetActive(host && !starting);
            if (startButton) startButton.interactable = CanHostStart();
            if (lockButton) lockButton.GetComponentInChildren<Text>().text = room.ManualLocked ? "잠금 해제" : "방 잠그기";
            if (capacityButtons != null)
                for (int i = 0; i < capacityButtons.Length; i++)
                    capacityButtons[i].GetComponentInChildren<Text>().color = (i + 2 == room.Capacity) ? Cream : Faded;

            ShowSeats(players);
            BuildRows(players, host);
        }

        void ShowSeats(IReadOnlyList<Unity.Services.Multiplayer.IReadOnlyPlayer> players)
        {
            if (!seatsRoot) return;
            for (int i = 0; i < seatsRoot.childCount; i++)
            {
                var seat = seatsRoot.GetChild(i).gameObject;
                bool used = players == null ? true : i < players.Count;
                seat.SetActive(used);
                if (used && players != null)
                {
                    var num = seat.GetComponentInChildren<TextMesh>(true);
                    if (num) num.text = RoomService.NumberOf(players[i]);
                }
            }
        }

        void ClearRows() { foreach (var r in rows) Destroy(r); rows.Clear(); }

        void BuildRows(IReadOnlyList<Unity.Services.Multiplayer.IReadOnlyPlayer> players, bool host)
        {
            ClearRows();
            if (!playerList || !playerRowTemplate) return;
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                var row = Instantiate(playerRowTemplate, playerList);
                row.SetActive(true);
                bool isHost = room.IsHostPlayer(p), isMe = p.Id == room.MyId;
                string state = isHost ? "방장" : (RoomService.IsReady(p) ? "준비 완료" : "대기 중");
                row.transform.Find("Seat").GetComponent<Text>().text = $"{i + 1}번 자리" + (isMe ? "  (나)" : "");
                var st = row.transform.Find("State").GetComponent<Text>();
                st.text = state;
                st.color = isHost ? new Color(0.95f, 0.75f, 0.35f) : (RoomService.IsReady(p) ? new Color(0.55f, 0.9f, 0.55f) : Faded);
                var kick = row.transform.Find("Kick").GetComponent<Button>();
                kick.gameObject.SetActive(host && !isMe && !starting);
                string id = p.Id;
                kick.onClick.AddListener(() => Kick(id));
                rows.Add(row);
            }
        }

        // 안내 문구는 3초 뒤 저절로 사라진다 (게임 시작 안내·내보내짐 안내는 그대로 둔다).
        string shownNotice = "";
        float noticeTime;
        void Update()
        {
            if (noticeText == null) return;
            if (noticeText.text != shownNotice) { shownNotice = noticeText.text; noticeTime = Time.unscaledTime; }
            if (shownNotice.Length > 0 && !starting && !leaving && Time.unscaledTime - noticeTime > 3f)
                noticeText.text = shownNotice = "";
        }

        // 문 옆 벽의 큰 번호("03")를 이 방 번호로 바꾼다.
        TextMesh wallNumber;
        void SetWallNumber(string number)
        {
            if (string.IsNullOrEmpty(number)) return;
            if (wallNumber == null) { var go = GameObject.Find("Stencil_03"); if (go) wallNumber = go.GetComponent<TextMesh>(); }
            if (wallNumber && wallNumber.text != number) wallNumber.text = number;
        }

        void Click()
        {
            if (uiAudio) uiAudio.Play(uiAudio.click);
        }
    }
}
