using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadFlock.UI
{
    /// <summary>
    /// 메인 메뉴: 게임 시작 / 설정 / 게임 방법 / 게임 종료.
    /// 설정·게임 방법은 같은 씬 안의 창으로 열고, 게임 시작은 대기실 씬으로 넘어간다.
    /// </summary>
    public class MainMenuController : MonoBehaviour
    {
        [Header("Buttons")]
        [SerializeField] Button startButton;
        [SerializeField] Button settingsButton;
        [SerializeField] Button guideButton;
        [SerializeField] Button quitButton;

        [Header("Audio")]
        [SerializeField] MainMenuAudio menuAudio;

        [Header("Screens")]
        [SerializeField] SettingsMenu settingsMenu;
        [SerializeField] GuideMenu guideMenu;
        [Tooltip("있으면 '게임 시작'이 방 찾기 창을 연다. 없으면 바로 대기실로 간다.")]
        [SerializeField] RoomBrowser roomBrowser;

        [Header("Scene")]
        [Tooltip("게임 시작 시 불러올 씬 이름 (대기실). Build Profiles에 등록돼 있어야 한다.")]
        [SerializeField] string lobbySceneName = "Lobby";
        [Tooltip("게임 시작 효과음이 울리는 동안 기다릴 시간")]
        [SerializeField] float startDelay = 2f;
        [Tooltip("게임 종료 효과음이 울리는 동안 기다릴 시간")]
        [SerializeField] float quitDelay = 1.6f;

        bool leaving;

        void Awake()
        {
            startButton.onClick.AddListener(OnStart);
            settingsButton.onClick.AddListener(OnSettings);
            if (guideButton) guideButton.onClick.AddListener(OnGuide);
            quitButton.onClick.AddListener(OnQuit);
        }

        void Start()
        {
            // 키보드/게임패드로 바로 조작할 수 있게 첫 버튼을 선택해 둔다 (이때는 호버음 없음).
            MenuButtonFocus.MuteNextSelect = true;
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(startButton.gameObject);
            MenuButtonFocus.MuteNextSelect = false;
        }

        void OnStart()
        {
            if (leaving) return;
            Play(menuAudio ? menuAudio.start : default);
            if (roomBrowser) { roomBrowser.Open(startButton.gameObject); return; }
            if (Application.CanStreamedLevelBeLoaded(lobbySceneName))
            {
                leaving = true;
                SetButtonsInteractable(false);
                if (menuAudio) menuAudio.FadeBgm(0f, startDelay);
                StartCoroutine(After(startDelay, () => SceneManager.LoadScene(lobbySceneName)));
            }
            else
            {
                Debug.LogWarning($"[MainMenu] '{lobbySceneName}' 씬이 아직 없거나 빌드 목록에 없습니다.");
            }
        }

        void OnSettings()
        {
            if (leaving) return;
            Play(menuAudio ? menuAudio.settings : default);
            if (settingsMenu) settingsMenu.Open(settingsButton.gameObject);
            else Debug.LogWarning("[MainMenu] 설정 화면이 연결되지 않았습니다.");
        }

        void OnGuide()
        {
            if (leaving) return;
            Play(menuAudio ? menuAudio.credits : default);
            if (guideMenu) guideMenu.Open(guideButton.gameObject);
            else Debug.LogWarning("[MainMenu] 게임 방법 화면이 연결되지 않았습니다.");
        }

        void OnQuit()
        {
            if (leaving) return;
            leaving = true;
            SetButtonsInteractable(false);
            Play(menuAudio ? menuAudio.quit : default);
            if (menuAudio) menuAudio.FadeBgm(0f, quitDelay);
            StartCoroutine(After(quitDelay, Quit));
        }

        void Play(MainMenuAudio.Sfx s)
        {
            if (menuAudio) menuAudio.Play(s);
        }

        void SetButtonsInteractable(bool on)
        {
            startButton.interactable = settingsButton.interactable = quitButton.interactable = on;
            if (guideButton) guideButton.interactable = on;
        }

        static IEnumerator After(float seconds, System.Action action)
        {
            yield return new WaitForSecondsRealtime(seconds);
            action();
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
