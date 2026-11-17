using System.Collections;
using DeadFlock.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadFlock.Lobby
{
    /// <summary>
    /// 대기실: 준비 / 준비 취소 / 나가기.
    /// 참가자 전원이 준비하면 붉은 경고등 점멸이 시작되고, 끝나면 게임 방으로 이동한다.
    /// 온라인 접속은 아직 없으므로 지금은 '나' 한 명만 참가한 상태로 동작한다.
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

        [Header("Scenes")]
        [SerializeField] string mainMenuScene = "MainMenu";
        [SerializeField] string gameRoomScene = "GameRoom";

        [Header("Players (온라인 연결 전 임시)")]
        [SerializeField, Range(1, 4)] int playerCount = 1;

        int readyCount;
        bool localReady;
        bool leaving;

        void Awake()
        {
            readyButton.onClick.AddListener(ToggleReady);
            leaveButton.onClick.AddListener(Leave);
        }

        void Start()
        {
            MenuButtonFocus.MuteNextSelect = true;
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(readyButton.gameObject);
            MenuButtonFocus.MuteNextSelect = false;
            Refresh();
            noticeText.text = "";
        }

        void ToggleReady()
        {
            if (leaving) return;
            localReady = !localReady;
            readyCount = Mathf.Clamp(readyCount + (localReady ? 1 : -1), 0, playerCount);
            Click();
            Refresh();

            if (readyCount == playerCount)
            {
                noticeText.text = "곧 게임이 시작됩니다";
                warningLight.Play(OnCountdownFinished);
            }
            else if (warningLight.IsRunning)
            {
                warningLight.Stop();
                noticeText.text = "";
            }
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
            localReady = false;
            readyCount = 0;
            Refresh();
        }

        void Leave()
        {
            if (leaving) return;
            leaving = true;
            Click();
            warningLight.Stop();
            readyButton.interactable = leaveButton.interactable = false;
            StartCoroutine(LoadAfter(0.35f, mainMenuScene));
        }

        static IEnumerator LoadAfter(float seconds, string scene)
        {
            yield return new WaitForSecondsRealtime(seconds);
            SceneManager.LoadScene(scene);
        }

        void Refresh()
        {
            readyLabel.text = localReady ? "준비 취소" : "준비";
            statusText.text = $"준비 완료  {readyCount} / {playerCount}";
        }

        void Click()
        {
            if (uiAudio) uiAudio.Play(uiAudio.click);
        }
    }
}
