using UnityEngine;
using UnityEngine.EventSystems;

namespace DeadFlock.UI
{
    /// <summary>
    /// 마우스를 올리면 그 버튼을 '선택' 상태로 만들어 마우스와 키보드 선택이
    /// 항상 한 버튼에만 붉은 테두리가 켜지도록 한다. 선택 시 살짝 커지고 호버음이 난다.
    /// </summary>
    public class MenuButtonFocus : MonoBehaviour, IPointerEnterHandler, ISelectHandler, IDeselectHandler
    {
        /// <summary>true인 동안 선택돼도 호버음을 내지 않는다 (메뉴 첫 자동 선택용).</summary>
        public static bool MuteNextSelect;

        [SerializeField] float selectedScale = 1.04f;
        [SerializeField] float speed = 14f;

        float target = 1f;
        MainMenuAudio menuAudio;

        void Awake()
        {
            menuAudio = GetComponentInParent<MainMenuAudio>();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(gameObject);
        }

        public void OnSelect(BaseEventData eventData)
        {
            target = selectedScale;
            if (!MuteNextSelect && menuAudio != null)
                menuAudio.PlayHover();
        }

        public void OnDeselect(BaseEventData eventData) => target = 1f;

        void OnDisable()
        {
            target = 1f;
            transform.localScale = Vector3.one;
        }

        void Update()
        {
            float s = Mathf.Lerp(transform.localScale.x, target, 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime));
            transform.localScale = new Vector3(s, s, 1f);
        }
    }
}
