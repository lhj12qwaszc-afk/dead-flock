using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DeadFlock.Settings;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeadFlock.UI
{
    /// <summary>
    /// 설정 창: 볼륨 4종, 전체 화면, 해상도, 고개 기울이기 키, 기본값/닫기.
    /// 값을 바꾸면 바로 적용·저장되고, Esc(게임패드 B)로 닫는다.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class SettingsMenu : MonoBehaviour
    {
        [Header("Audio")]
        [SerializeField] AudioMixer mixer;
        [SerializeField] MainMenuAudio menuAudio;

        [Header("Volume")]
        [SerializeField] Slider masterSlider;
        [SerializeField] Slider bgmSlider;
        [SerializeField] Slider sfxSlider;
        [SerializeField] Slider voiceSlider;
        [SerializeField] Text masterValue;
        [SerializeField] Text bgmValue;
        [SerializeField] Text sfxValue;
        [SerializeField] Text voiceValue;

        [Header("Display")]
        [SerializeField] Toggle fullscreenToggle;
        [SerializeField] Dropdown resolutionDropdown;

        [Header("Key")]
        [SerializeField] Button headTiltButton;
        [SerializeField] Text headTiltLabel;
        [SerializeField] Sprite keyNormal;
        [SerializeField] Sprite keyWaiting;

        [Header("Buttons")]
        [SerializeField] Button resetButton;
        [SerializeField] Button closeButton;

        [Header("Behaviour")]
        [Tooltip("설정 창이 열려 있는 동안 막아둘 메인 메뉴 버튼 묶음")]
        [SerializeField] CanvasGroup blockWhileOpen;
        [SerializeField] float fadeTime = 0.15f;

        CanvasGroup group;
        GameObject returnFocus;
        readonly List<Vector2Int> resolutions = new List<Vector2Int>();
        InputActionRebindingExtensions.RebindingOperation rebind;
        int rebindEndFrame = -10;
        Coroutine fade;

        public bool IsOpen { get; private set; }

        void Awake()
        {
            group = GetComponent<CanvasGroup>();

            BindVolume(masterSlider, masterValue, VolumeChannel.Master);
            BindVolume(bgmSlider, bgmValue, VolumeChannel.BGM);
            BindVolume(sfxSlider, sfxValue, VolumeChannel.SFX);
            BindVolume(voiceSlider, voiceValue, VolumeChannel.Voice);

            fullscreenToggle.onValueChanged.AddListener(on => { GameSettings.SetFullscreen(on); Click(); });
            resolutionDropdown.onValueChanged.AddListener(i =>
            {
                if (i < 0 || i >= resolutions.Count) return;
                GameSettings.SetResolution(resolutions[i].x, resolutions[i].y);
                Click();
            });
            headTiltButton.onClick.AddListener(() => StartCoroutine(RebindHeadTilt()));
            resetButton.onClick.AddListener(ResetToDefaults);
            closeButton.onClick.AddListener(Close);
        }

        void BindVolume(Slider slider, Text label, VolumeChannel channel)
        {
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.onValueChanged.AddListener(v =>
            {
                GameSettings.SetVolume(mixer, channel, v);
                label.text = Percent(v);
            });
        }

        static string Percent(float v) => Mathf.RoundToInt(v * 100f) + "%";

        // ---------- 열기 / 닫기 ----------

        public void Open(GameObject from)
        {
            if (IsOpen) return;
            returnFocus = from;
            IsOpen = true;
            gameObject.SetActive(true);
            if (blockWhileOpen) blockWhileOpen.interactable = false;
            Refresh();
            FadeTo(1f);
            Select(masterSlider.gameObject);
        }

        public void Close()
        {
            if (!IsOpen) return;
            CancelRebind();
            GameSettings.Save();
            IsOpen = false;
            Click();
            if (blockWhileOpen) blockWhileOpen.interactable = true;
            FadeTo(0f);
            if (returnFocus) Select(returnFocus);
        }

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

        void Update()
        {
            if (!IsOpen || rebind != null || Time.frameCount - rebindEndFrame < 2) return;
            if (resolutionDropdown.transform.Find("Dropdown List") != null) return; // 목록이 열려 있으면 Esc는 목록만 닫는다

            bool back = (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) ||
                        (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame);
            if (back) { Close(); return; }

            // 빈 곳을 클릭해 선택이 풀렸을 때 방향키를 누르면 다시 첫 항목을 선택한다.
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == null)
            {
                bool nav = (Keyboard.current != null && (Keyboard.current.upArrowKey.wasPressedThisFrame || Keyboard.current.downArrowKey.wasPressedThisFrame)) ||
                           (Gamepad.current != null && Gamepad.current.dpad.ReadValue() != Vector2.zero);
                if (nav) Select(masterSlider.gameObject);
            }
        }

        // ---------- 값 표시 ----------

        void Refresh()
        {
            SetSlider(masterSlider, masterValue, GameSettings.GetVolume(VolumeChannel.Master));
            SetSlider(bgmSlider, bgmValue, GameSettings.GetVolume(VolumeChannel.BGM));
            SetSlider(sfxSlider, sfxValue, GameSettings.GetVolume(VolumeChannel.SFX));
            SetSlider(voiceSlider, voiceValue, GameSettings.GetVolume(VolumeChannel.Voice));

            fullscreenToggle.SetIsOnWithoutNotify(GameSettings.GetFullscreen());

            var current = GameSettings.GetResolution();
            resolutions.Clear();
            resolutions.AddRange(Screen.resolutions.Select(r => new Vector2Int(r.width, r.height)));
            if (!resolutions.Contains(current)) resolutions.Add(current);
            var sorted = resolutions.Distinct().OrderByDescending(r => r.x).ThenByDescending(r => r.y).ToList();
            resolutions.Clear();
            resolutions.AddRange(sorted);
            resolutionDropdown.ClearOptions();
            resolutionDropdown.AddOptions(resolutions.Select(r => $"{r.x} x {r.y}").ToList());
            resolutionDropdown.SetValueWithoutNotify(resolutions.IndexOf(current));
            resolutionDropdown.RefreshShownValue();

            ShowHeadTilt();
        }

        static void SetSlider(Slider s, Text label, float v)
        {
            s.SetValueWithoutNotify(v);
            label.text = Percent(v);
        }

        void ShowHeadTilt()
        {
            headTiltLabel.text = GameInput.DisplayName(GameInput.HeadTiltPath);
            ((Image)headTiltButton.targetGraphic).sprite = keyNormal;
        }

        void ResetToDefaults()
        {
            CancelRebind();
            GameSettings.ResetToDefaults(mixer);
            GameInput.ResetHeadTilt();
            Refresh();
            Click();
        }

        void Click()
        {
            if (menuAudio) menuAudio.Play(menuAudio.click);
        }

        // ---------- 키 바꾸기 ----------

        IEnumerator RebindHeadTilt()
        {
            if (rebind != null) yield break;
            Click();
            ((Image)headTiltButton.targetGraphic).sprite = keyWaiting;
            headTiltLabel.text = "...";
            if (EventSystem.current) EventSystem.current.sendNavigationEvents = false;

            // 방금 누른 Enter/클릭이 새 키로 잡히지 않도록 손을 뗄 때까지 기다린다.
            yield return new WaitUntil(() =>
                (Keyboard.current == null || !Keyboard.current.anyKey.isPressed) &&
                (Mouse.current == null || !Mouse.current.leftButton.isPressed) &&
                (Gamepad.current == null || !Gamepad.current.buttonSouth.isPressed));

            var action = GameInput.HeadTilt;
            action.Disable();
            rebind = action.PerformInteractiveRebinding(0)
                .WithControlsExcluding("<Mouse>/position")
                .WithControlsExcluding("<Mouse>/delta")
                .WithControlsExcluding("<Mouse>/scroll")
                .WithControlsExcluding("<Mouse>/leftButton")
                .WithControlsExcluding("<Keyboard>/anyKey")
                .WithControlsExcluding("<Pointer>/position")
                .WithControlsExcluding("<Pointer>/delta")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnMatchWaitForAnother(0.1f)
                .OnComplete(_ => EndRebind(true))
                .OnCancel(_ => EndRebind(false))
                .Start();
        }

        void EndRebind(bool saved)
        {
            if (rebind == null) return;
            rebind.Dispose();
            rebind = null;
            rebindEndFrame = Time.frameCount;
            if (saved) { GameInput.SaveHeadTilt(); GameSettings.Save(); Click(); }
            GameInput.HeadTilt.Enable();
            ShowHeadTilt();
            if (EventSystem.current) EventSystem.current.sendNavigationEvents = true;
        }

        void CancelRebind()
        {
            if (rebind != null) rebind.Cancel();
        }

        void OnDisable() => CancelRebind();
    }
}
