using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadFlock.UI
{
    /// <summary>
    /// 메인 메뉴: 게임 시작 / 설정 / 크레딧 / 게임 종료.
    /// 크레딧 화면과 대기실 씬은 아직 없으므로 연결 지점만 둔다.
    /// </summary>
    public class MainMenuController : MonoBehaviour
    {
        [Header("Buttons")]
        [SerializeField] Button startButton;
        [SerializeField] Button settingsButton;
        [SerializeField] Button creditsButton;
        [SerializeField] Button quitButton;

        [Header("Audio")]
        [SerializeField] MainMenuAudio menuAudio;

        [Header("Screens")]
        [SerializeField] SettingsMenu settingsMenu;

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
            creditsButton.onClick.AddListener(OnCredits);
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

        void OnCredits()
        {
            if (leaving) return;
            Play(menuAudio ? menuAudio.credits : default);
            Debug.Log("[MainMenu] 크레딧 화면 — 아직 미구현");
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
            startButton.interactable = settingsButton.interactable =
                creditsButton.interactable = quitButton.interactable = on;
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
