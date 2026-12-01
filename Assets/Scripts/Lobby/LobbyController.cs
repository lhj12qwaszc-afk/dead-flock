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
        [Tooltip("신원 확인실 바닥의 자리별 이름표 (1~4번)")]
        [SerializeField] TextMesh[] footLabels;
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
            BuildBirdPicker();
            BuildNickField();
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
                if (playerList && playerList.parent) playerList.parent.gameObject.SetActive(false);
                RefreshBirdButtons();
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

            // 참가자 정보는 발밑 이름표로 보여 주고, 목록 창은 방장의 내보내기용으로만 남긴다
            if (playerList && playerList.parent) playerList.parent.gameObject.SetActive(host && !starting);
            ShowSeats(players);
            BuildRows(players, host);
            RefreshBirdButtons();
        }

        // 의자 자리(처음 놓인 위치)를 기억해 두고, 각 자리에 그 사람이 고른 새를 옮겨 앉힌다.
        [NonSerialized] Vector3[] slotPos; [NonSerialized] Quaternion[] slotRot;
        void ShowSeats(IReadOnlyList<Unity.Services.Multiplayer.IReadOnlyPlayer> players)
        {
            if (!seatsRoot) return;
            int n = seatsRoot.childCount;
            if (slotPos == null || slotPos.Length != n)   // 플레이 시작 때 코드 다시 불러오기로 빈 배열이 될 수 있음
            {
                slotPos = new Vector3[n]; slotRot = new Quaternion[n];
                for (int i = 0; i < n; i++) { slotPos[i] = seatsRoot.GetChild(i).localPosition; slotRot[i] = seatsRoot.GetChild(i).localRotation; }
            }
            // 자리 i → 보여 줄 새. 새를 고른 사람 자리에만 캐릭터가 서고, 안 고른 자리는 비워 둔다
            int count = players == null ? n : Mathf.Min(players.Count, n);
            var show = new int[count];
            var used = new HashSet<int>();
            for (int i = 0; i < count; i++)
            {
                show[i] = -1;
                if (players != null) { int b = RoomService.BirdOf(players[i]); if (b >= 0 && b < n && room.BirdOwner(b) == players[i].Id && used.Add(b)) show[i] = b; }
                else if (i == 0 && RoomService.OfflineBird >= 0) { show[i] = RoomService.OfflineBird; used.Add(show[i]); }
            }
            focusX = null;
            for (int b = 0; b < n; b++) seatsRoot.GetChild(b).gameObject.SetActive(false);
            ShowFootLabels(players, count);
            for (int i = 0; i < count; i++)
            {
                if (show[i] < 0) continue;
                bool meHere = players == null ? i == 0 : players[i].Id == room.MyId;
                if (meHere) focusX = seatsRoot.TransformPoint(slotPos[i]).x;
                var seat = seatsRoot.GetChild(show[i]);
                seat.localPosition = slotPos[i]; seat.localRotation = slotRot[i];
                seat.gameObject.SetActive(true);
                if (players != null)
                {
                    var num = seat.GetComponentInChildren<TextMesh>(true);
                    if (num) DeadFlock.Characters.WorldText.SetFitted(num, RoomService.NameOf(players[i]));
                }
            }
        }

        // 머리 위 벽 이름표 (한 줄): '1번 · A-237' + 상태(방장 / 준비 완료 / 대기 중), 빈 자리는 아무것도 안 씀
        // 벽 이름표: 밝은 벽 위에서도 잘 읽히게 모두 같은 진한 먹색 + 굵게 + 조금 크게 (12/1, 예전엔 상태마다 연한 색이라 안 보였음)
        static readonly Color FootInk = new Color(0.07f, 0.06f, 0.05f);
        static void StyleFoot(TextMesh t)
        {
            t.color = FootInk; t.fontStyle = FontStyle.Bold; t.characterSize = 0.0135f;
        }

        void ShowFootLabels(IReadOnlyList<Unity.Services.Multiplayer.IReadOnlyPlayer> players, int count)
        {
            if (footLabels == null) return;
            for (int i = 0; i < footLabels.Length; i++)
            {
                var t = footLabels[i]; if (!t) continue;
                if (players == null)
                {
                    t.text = i == 0 ? $"{i + 1}번 · 나\n{(localReady ? "준비 완료" : "대기 중")}" : "";
                    StyleFoot(t);
                    continue;
                }
                if (i >= players.Count) { t.text = ""; continue; }
                var p = players[i];
                bool isHost = room.IsHostPlayer(p), ready = RoomService.IsReady(p), me = p.Id == room.MyId;
                string state = isHost ? "방장" : ready ? "준비 완료" : "대기 중";
                t.text = $"{i + 1}번 · {RoomService.NameOf(p)}{(me ? " (나)" : "")}\n{state}";
                StyleFoot(t);
            }
        }

        // 내 새가 서 있으면 카메라가 옆으로 천천히 미끄러져 내 자리를 가운데에 둔다. 고르기를 취소하면 원래 자리로.
        float? focusX;
        Transform camT; Vector3 camHome; bool camReady;
        void MoveCamera()
        {
            if (!camReady)
            {
                var cam = Camera.main; if (!cam) return;
                camT = cam.transform; camHome = camT.position; camReady = true;
            }
            // 내 새가 서 있으면 옆으로 옮기면서 앞으로 0.7m 다가가 가슴 번호까지 읽히게
            var target = camHome; if (focusX.HasValue) { target.x = focusX.Value; target.z += 0.7f; target.y += 0.35f; }   // 얼굴이 보이게 35cm 위로
            camT.position = Vector3.Lerp(camT.position, target, 1f - Mathf.Exp(-2.5f * Time.unscaledDeltaTime));
        }

        // ---------- 새 고르기 ----------
        // 준비 버튼 위에 초상화 카드 4장 (Resources/CharacterCards/card_0~3).
        // 먼저 고른 사람이 임자. 내가 고른 카드는 밝은 테두리 + '선택됨' 도장, 남이 고른 카드는 어둡게 + 그 사람 번호 도장.
        // 고른 카드를 다시 누르면 고르기 취소.

        class BirdCard { public Button button; public Image frame, dim; public Text name, stamp; }
        readonly List<BirdCard> birdCards = new List<BirdCard>();
        static readonly Color FrameIdle = new Color(0.25f, 0.22f, 0.2f), FrameMine = new Color(0.95f, 0.8f, 0.45f), StampRed = new Color(0.85f, 0.12f, 0.1f, 0.9f);

        void BuildBirdPicker()
        {
            var font = readyLabel.font;
            var parent = readyButton.transform.parent;
            const float W = 160f, H = 213f;
            for (int b = 0; b < RoomService.BirdNames.Length; b++)
            {
                var c = new BirdCard();
                var go = new GameObject("BirdCard_" + b, typeof(RectTransform), typeof(Image), typeof(Button));
                var r = (RectTransform)go.transform; r.SetParent(parent, false);
                r.anchorMin = r.anchorMax = new Vector2(0.5f, 0f);
                r.sizeDelta = new Vector2(W, H);
                r.anchoredPosition = new Vector2(-270f + 180f * b, 290f);
                c.frame = go.GetComponent<Image>(); c.frame.color = FrameIdle;
                c.button = go.GetComponent<Button>(); c.button.targetGraphic = c.frame;
                var cb = c.button.colors; cb.highlightedColor = new Color(1.25f, 1.25f, 1.25f); cb.disabledColor = Color.white; c.button.colors = cb;

                // 초상화
                var tex = Resources.Load<Texture2D>("CharacterCards/card_" + b);
                var pic = Child(r, "Portrait", new Vector2(6, 6), new Vector2(-6, -6)).gameObject.AddComponent<Image>();
                if (tex) pic.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
                pic.preserveAspect = false; pic.raycastTarget = false;

                // 아래 이름 띠
                var strip = Child(r, "NameStrip", new Vector2(6, 6), new Vector2(-6, 0)); strip.anchorMax = new Vector2(1, 0); strip.sizeDelta = new Vector2(-12, 36); strip.anchoredPosition = new Vector2(0, 24);
                var sImg = strip.gameObject.AddComponent<Image>(); sImg.color = new Color(0, 0, 0, 0.65f); sImg.raycastTarget = false;
                c.name = MakeText(strip, font, 24, RoomService.BirdNames[b]);

                // 남이 고른 카드 어둡게
                c.dim = Child(r, "Dim", Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
                c.dim.color = new Color(0, 0, 0, 0.62f); c.dim.raycastTarget = false;

                // 도장 (비스듬한 붉은 글자)
                var st = Child(r, "Stamp", new Vector2(0, 44), new Vector2(0, -116));   // 얼굴을 가리지 않게 가슴 높이 st.localRotation = Quaternion.Euler(0, 0, 14f);
                c.stamp = MakeText(st, font, 30, ""); c.stamp.color = StampRed;
                var ol = c.stamp.gameObject.AddComponent<Outline>(); ol.effectColor = new Color(0, 0, 0, 0.6f);

                int bb = b;
                c.button.onClick.AddListener(() => PickBird(bb));
                birdCards.Add(c);
            }
        }

        // ───────────── 닉네임 칸 (11/30 지인 피드백) ─────────────
        // 새 고르기 카드 위에 '닉네임' 입력칸. 입력을 마치면(Enter 또는 다른 곳 클릭) 저장하고 방 사람들에게 알림.
        // 정한 닉네임은 벽 이름표·가슴 이름표·참가자 목록·결과 화면에 수감 번호 대신 나옴. 비우면 수감 번호.
        InputField nickField;
        void BuildNickField()
        {
            var font = readyLabel.font;
            var parent = readyButton.transform.parent;
            var go = new GameObject("NickField", typeof(RectTransform), typeof(Image), typeof(InputField));
            var r = (RectTransform)go.transform; r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0f);
            r.sizeDelta = new Vector2(330f, 54f); r.anchoredPosition = new Vector2(60f, 440f);
            var bg = go.GetComponent<Image>(); bg.color = new Color(0.08f, 0.07f, 0.06f, 0.88f);
            var ol = go.AddComponent<Outline>(); ol.effectColor = FrameIdle; ol.effectDistance = new Vector2(2, -2);

            var text = MakeText(Child(r, "TextArea", new Vector2(14, 4), new Vector2(-14, -4)), font, 28, "");
            text.alignment = TextAnchor.MiddleLeft; text.supportRichText = false; text.horizontalOverflow = HorizontalWrapMode.Wrap;
            var ph = MakeText(Child(r, "Placeholder", new Vector2(14, 4), new Vector2(-14, -4)), font, 24, $"닉네임 입력 (최대 {RoomService.NickMax}자)");
            ph.alignment = TextAnchor.MiddleLeft; ph.color = new Color(0.85f, 0.8f, 0.72f, 0.4f);

            var label = MakeText(Child(r, "Label", new Vector2(-150, 0), new Vector2(-340, 0)), font, 28, "닉네임");
            label.alignment = TextAnchor.MiddleRight;

            nickField = go.GetComponent<InputField>();
            nickField.textComponent = text; nickField.placeholder = ph; nickField.targetGraphic = bg;
            nickField.characterLimit = RoomService.NickMax; nickField.lineType = InputField.LineType.SingleLine;
            nickField.text = RoomService.SavedNick;
            nickField.onEndEdit.AddListener(async s =>
            {
                var clean = RoomService.CleanNick(s);
                nickField.text = clean;
                try { if (room != null) await room.SetNick(clean); else PlayerPrefs.SetString("df_nick", clean); } catch (System.Exception e) { Debug.LogWarning("[Lobby] 닉네임 저장 실패: " + e.Message); }
                Click();
            });
        }

        static RectTransform Child(RectTransform parent, string name, Vector2 offMin, Vector2 offMax)
        {
            var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(parent, false);
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = offMin; r.offsetMax = offMax;
            return r;
        }

        static Text MakeText(RectTransform parent, Font font, int size, string s)
        {
            var t = Child(parent, "Text", Vector2.zero, Vector2.zero).gameObject.AddComponent<Text>();
            t.font = font; t.fontSize = size; t.text = s; t.alignment = TextAnchor.MiddleCenter; t.color = Cream; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        async void PickBird(int b)
        {
            Click();
            if (!Online)
            {
                RoomService.OfflineBird = RoomService.OfflineBird == b ? -1 : b;
                Refresh();
                return;
            }
            if (starting) return;
            int mine = RoomService.BirdOf(room.Current.CurrentPlayer);
            bool ok;
            try { ok = await room.SetBird(mine == b ? -1 : b); }
            catch (Exception e) { noticeText.text = RoomService.Explain(e); return; }
            if (!ok) noticeText.text = "이미 다른 사람이 고른 새예요.";
        }

        void RefreshBirdButtons()
        {
            for (int b = 0; b < birdCards.Count; b++)
            {
                string owner = null, ownerNum = "";
                bool mine;
                if (Online)
                {
                    owner = room.BirdOwner(b);
                    mine = owner != null && owner == room.MyId;
                    if (owner != null) foreach (var p in room.Players) if (p.Id == owner) ownerNum = RoomService.NameOf(p);
                }
                else mine = RoomService.OfflineBird == b;
                bool taken = owner != null && !mine;
                var c = birdCards[b];
                c.frame.color = mine ? FrameMine : FrameIdle;
                c.dim.enabled = taken;
                c.stamp.text = mine ? "선택됨" : taken ? ownerNum : "";
                c.stamp.color = mine ? new Color(0.95f, 0.8f, 0.45f, 0.95f) : StampRed;
                c.name.color = taken ? Faded : Cream;
                c.button.interactable = !starting && !taken;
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
            MoveCamera();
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
