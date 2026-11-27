using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using DeadFlock.Net;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadFlock.UI
{
    /// <summary>
    /// '게임 시작'을 누르면 뜨는 방 찾기 창.
    /// 방 목록(새로고침) / 코드로 참가 / 방 만들기(이름·인원·비밀번호). 들어가면 대기실 씬으로 간다.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class RoomBrowser : MonoBehaviour
    {
        [SerializeField] MainMenuAudio menuAudio;
        [SerializeField] CanvasGroup blockWhileOpen;
        [SerializeField] string lobbyScene = "Lobby";

        [Header("Main page")]
        [SerializeField] RectTransform listContent;
        [SerializeField] Button rowTemplate;
        [SerializeField] Text emptyText;
        [SerializeField] Button refreshButton;
        [SerializeField] Button createButton;
        [SerializeField] InputField codeInput;
        [SerializeField] Button joinCodeButton;
        [SerializeField] Button closeButton;
        [SerializeField] Text statusText;

        [Header("Create page")]
        [SerializeField] GameObject createPage;
        [SerializeField] InputField nameInput;
        [Tooltip("만들어질 방 이름(대기실 번호)을 보여 줄 글자")]
        [SerializeField] Text roomNameText;
        [Tooltip("방 만들기·비밀번호 화면일 때 숨길 방 찾기 화면 요소들")]
        [SerializeField] GameObject[] browseOnly;
        [SerializeField] Text windowTitle;
        [SerializeField] Button[] countButtons; // 2, 3, 4
        [SerializeField] InputField passwordInput;
        [SerializeField] Button createConfirm;
        [SerializeField] Button createCancel;

        [Header("Password page")]
        [SerializeField] GameObject passwordPage;
        [SerializeField] Text passwordTitle;
        [SerializeField] InputField joinPasswordInput;
        [SerializeField] Button passwordConfirm;
        [SerializeField] Button passwordCancel;

        [SerializeField] float fadeTime = 0.15f;

        CanvasGroup group;
        GameObject returnFocus;
        Coroutine fade;
        bool busy;
        int count = 4;
        Action<string> pendingPasswordJoin;
        readonly List<GameObject> rows = new List<GameObject>();
        static readonly Color On = new Color(0.94f, 0.86f, 0.78f), Off = new Color(0.94f, 0.86f, 0.78f, 0.35f);

        public bool IsOpen { get; private set; }

        void Awake()
        {
            group = GetComponent<CanvasGroup>();
            rowTemplate.gameObject.SetActive(false);
            refreshButton.onClick.AddListener(() => { Click(); Refresh(); });
            createButton.onClick.AddListener(() => { Click(); ShowCreate(true); });
            joinCodeButton.onClick.AddListener(JoinByCode);
            closeButton.onClick.AddListener(Close);
            for (int i = 0; i < countButtons.Length; i++) { int n = i + 2; countButtons[i].onClick.AddListener(() => { Click(); SetCount(n); }); }
            createConfirm.onClick.AddListener(CreateRoom);
            createCancel.onClick.AddListener(() => { Click(); ShowCreate(false); });
            passwordConfirm.onClick.AddListener(() => { var p = joinPasswordInput.text; var join = pendingPasswordJoin; ShowPassword(false, null, null); join?.Invoke(p); });   // 창을 닫으면 pendingPasswordJoin 이 지워지므로 먼저 받아 둠
            passwordCancel.onClick.AddListener(() => { Click(); ShowPassword(false, null, null); });
            passwordInput.characterLimit = joinPasswordInput.characterLimit = RoomService.PinLength;
            passwordInput.contentType = joinPasswordInput.contentType = InputField.ContentType.Pin;
            if (nameInput) nameInput.characterLimit = 20;
            codeInput.characterLimit = 10;
        }

        public void Open(GameObject from)
        {
            if (IsOpen) return;
            returnFocus = from;
            IsOpen = true;
            gameObject.SetActive(true);
            if (blockWhileOpen) blockWhileOpen.interactable = false;
            ShowCreate(false); ShowPassword(false, null, null);
            SetCount(4);
            Status("");
            FadeTo(1f);
            Select(createButton.gameObject);
            Refresh();
        }

        public void Close()
        {
            if (!IsOpen || busy) return;
            IsOpen = false;
            Click();
            if (blockWhileOpen) blockWhileOpen.interactable = true;
            FadeTo(0f);
            if (returnFocus) Select(returnFocus);
        }

        void Update()
        {
            if (!IsOpen || busy) return;
            bool back = (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) ||
                        (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame);
            if (!back) return;
            if (passwordPage.activeSelf) ShowPassword(false, null, null);
            else if (createPage.activeSelf) ShowCreate(false);
            else Close();
        }

        // ---------- 목록 ----------

        async void Refresh()
        {
            if (busy) return;
            Status("방 목록을 불러오는 중…");
            emptyText.gameObject.SetActive(false);
            try
            {
                var rooms = await RoomService.Instance.ListRooms();
                if (!IsOpen) return;
                foreach (var r in rows) Destroy(r);
                rows.Clear();
                foreach (var info in rooms) AddRow(info);
                emptyText.gameObject.SetActive(rooms.Count == 0);
                Status("");
            }
            catch (Exception e) { Status(RoomService.Explain(e)); emptyText.gameObject.SetActive(rows.Count == 0); }
        }

        void AddRow(ISessionInfo info)
        {
            var b = Instantiate(rowTemplate, listContent);
            b.gameObject.SetActive(true);
            int players = info.MaxPlayers - info.AvailableSlots;
            int cap = info.Properties != null && info.Properties.TryGetValue("cap", out var c) && int.TryParse(c.Value, out var n) ? n : info.MaxPlayers;
            b.transform.Find("Name").GetComponent<Text>().text = info.Name;
            b.transform.Find("Count").GetComponent<Text>().text = $"{players} / {cap}";
            b.transform.Find("Lock").GetComponent<Text>().text = info.HasPassword ? "비밀번호" : "";
            string id = info.Id, name = info.Name; bool pw = info.HasPassword;
            b.onClick.AddListener(() =>
            {
                Click();
                if (pw) ShowPassword(true, $"'{name}' 비밀번호", p => Join(() => RoomService.Instance.JoinById(id, p)));
                else Join(() => RoomService.Instance.JoinById(id));
            });
            rows.Add(b.gameObject);
        }

        // ---------- 참가 / 만들기 ----------

        void JoinByCode()
        {
            Click();
            var code = codeInput.text.Trim();
            if (code.Length < 4) { Status("참가 코드를 입력하세요"); return; }
            Join(() => RoomService.Instance.JoinByCode(code), askPasswordOnFail: code);
        }

        async void Join(Func<Task> action, string askPasswordOnFail = null)
        {
            if (busy) return;
            busy = true; group.interactable = false;
            Status("방에 들어가는 중…");
            try
            {
                await action();
                GoToLobby();
            }
            catch (Exception e)
            {
                busy = false; group.interactable = true;
                // 코드로 들어갈 때 비밀번호가 걸려 있으면 비밀번호를 물어본다.
                // (서버가 "session requires a password" 처럼 일반 오류로 알려 줄 때도 있어 글자로도 확인)
                bool needPw = (e is SessionException se && (se.Error == SessionError.Forbidden || se.Error == SessionError.InvalidParameter))
                              || (e.Message != null && e.Message.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0);
                if (askPasswordOnFail != null && needPw)
                {
                    string code = askPasswordOnFail;
                    ShowPassword(true, "비밀번호가 걸린 방입니다", p => Join(() => RoomService.Instance.JoinByCode(code, p)));
                    Status("");
                }
                else Status(RoomService.Explain(e));
            }
        }

        void CreateRoom()
        {
            Click();
            var pw = passwordInput.text;
            if (pw.Length > 0 && !RoomService.IsValidPin(pw)) { Status("비밀번호는 숫자 4자리로 정하세요"); return; }
            string name = nextName;
            int max = count;
            Join(() => RoomService.Instance.CreateRoom(name, max, pw));
        }

        void GoToLobby()
        {
            if (menuAudio) menuAudio.FadeBgm(0f, 1f);
            StartCoroutine(LoadSoon());
        }

        IEnumerator LoadSoon()
        {
            Status("입장합니다");
            yield return new WaitForSecondsRealtime(0.6f);
            SceneManager.LoadScene(lobbyScene);
        }

        // ---------- 화면 ----------

        void SetCount(int n)
        {
            count = n;
            for (int i = 0; i < countButtons.Length; i++)
                countButtons[i].GetComponentInChildren<Text>().color = (i + 2 == n) ? On : Off;
        }

        string nextName = "";
        async void ShowNextName()
        {
            nextName = "";
            if (roomNameText) roomNameText.text = "";
            try
            {
                var n = await RoomService.Instance.NextRoomName();
                if (!createPage.activeSelf) return;
                nextName = n;
                if (roomNameText) roomNameText.text = n;
            }
            catch (System.Exception e) { Status(RoomService.Explain(e)); }
        }

        void SetBrowseVisible(bool visible, string title)
        {
            if (browseOnly != null) foreach (var g in browseOnly) if (g) g.SetActive(visible);
            if (windowTitle) windowTitle.text = title;
        }

        void ShowCreate(bool show)
        {
            createPage.SetActive(show);
            SetBrowseVisible(!show, show ? "방 만들기" : "방 찾기");
            if (show) { passwordInput.text = ""; Status(""); Select(passwordInput.gameObject); ShowNextName(); }
        }

        void ShowPassword(bool show, string title, Action<string> onConfirm)
        {
            passwordPage.SetActive(show);
            SetBrowseVisible(!show, show ? "비밀번호" : "방 찾기");
            pendingPasswordJoin = onConfirm;
            if (show) { passwordTitle.text = title; joinPasswordInput.text = ""; Status(""); Select(joinPasswordInput.gameObject); }
        }

        void Status(string s) => statusText.text = s;
        void Click() { if (menuAudio) menuAudio.Play(menuAudio.click); }

        static void Select(GameObject go)
        {
            if (EventSystem.current == null) return;
            MenuButtonFocus.MuteNextSelect = true;
            EventSystem.current.SetSelectedGameObject(go);
            MenuButtonFocus.MuteNextSelect = false;
        }

        void FadeTo(float target)
        {
            if (fade != null) StopCoroutine(fade);
            fade = StartCoroutine(FadeRoutine(target));
        }

        IEnumerator FadeRoutine(float target)
        {
            group.blocksRaycasts = target > 0f;
            group.interactable = target > 0f;
            float from = group.alpha;
            for (float t = 0f; t < fadeTime; t += Time.unscaledDeltaTime)
            {
                group.alpha = Mathf.Lerp(from, target, t / fadeTime);
                yield return null;
            }
            group.alpha = target;
            if (target <= 0f) gameObject.SetActive(false);
            fade = null;
        }
    }
}
