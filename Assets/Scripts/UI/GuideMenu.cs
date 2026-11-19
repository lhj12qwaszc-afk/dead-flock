using System.Collections;
using DeadFlock.Settings;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeadFlock.UI
{
    /// <summary>
    /// 게임 방법(조작 설명서) 창: 규칙과 조작법을 보여 준다.
    /// 위/아래 방향키·마우스 휠로 넘기고, Esc(게임패드 B)나 닫기 버튼으로 닫는다.
    /// 고개 기울이기 키는 설정에서 바꾼 키로 매번 다시 표시한다.
    /// </summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class GuideMenu : MonoBehaviour
    {
        [SerializeField] MainMenuAudio menuAudio;
        [Tooltip("넘어가는 글 묶음 (뷰포트 안, 위쪽 기준)")]
        [SerializeField] RectTransform content;
        [SerializeField] RectTransform viewport;
        [SerializeField] Button closeButton;
        [Tooltip("메뉴 버튼 묶음: 창이 열려 있는 동안 막는다")]
        [SerializeField] CanvasGroup blockWhileOpen;
        [Tooltip("{KEY} 자리에 고개 기울이기 키 이름이 들어가는 줄")]
        [SerializeField] Text headTiltLine;
        [SerializeField] string headTiltTemplate = "고개 기울이기 — {KEY} 키 (설정에서 변경)";

        [SerializeField] float keySpeed = 600f;
        [SerializeField] float wheelStep = 70f;
        [SerializeField] float fadeTime = 0.2f;

        CanvasGroup group;
        GameObject returnFocus;
        Coroutine fade;
        float y;

        public bool IsOpen { get; private set; }

        void Awake()
        {
            group = GetComponent<CanvasGroup>();
            closeButton.onClick.AddListener(Close);
        }

        public void Open(GameObject from)
        {
            if (IsOpen) return;
            returnFocus = from;
            IsOpen = true;
            gameObject.SetActive(true);
            if (blockWhileOpen) blockWhileOpen.interactable = false;
            if (headTiltLine)
                headTiltLine.text = headTiltTemplate.Replace("{KEY}", GameInput.DisplayName(GameInput.HeadTiltPath));
            Canvas.ForceUpdateCanvases();
            y = 0f;
            Apply();
            FadeTo(1f);
            Select(closeButton.gameObject);
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            if (menuAudio) menuAudio.Play(menuAudio.click);
            if (blockWhileOpen) blockWhileOpen.interactable = true;
            FadeTo(0f);
            if (returnFocus) Select(returnFocus);
        }

        float MaxY => Mathf.Max(0f, content.rect.height - viewport.rect.height);

        void Update()
        {
            if (!IsOpen) return;

            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool back = (kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
            if (back) { Close(); return; }

            float dir = 0f;
            if ((kb != null && kb.downArrowKey.isPressed) || (pad != null && pad.dpad.down.isPressed)) dir += 1f;
            if ((kb != null && kb.upArrowKey.isPressed) || (pad != null && pad.dpad.up.isPressed)) dir -= 1f;
            y += dir * keySpeed * Time.unscaledDeltaTime;

            if (Mouse.current != null)
            {
                float wheel = Mouse.current.scroll.ReadValue().y;
                if (wheel != 0f) y -= Mathf.Sign(wheel) * wheelStep;
            }

            y = Mathf.Clamp(y, 0f, MaxY);
            Apply();
        }

        void Apply()
        {
            var p = content.anchoredPosition;
            p.y = y;
            content.anchoredPosition = p;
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
    }
}
