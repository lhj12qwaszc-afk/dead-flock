using UnityEngine;
using UnityEngine.InputSystem;

namespace DeadFlock.UI.Ambience
{
    /// <summary>
    /// 배경이 아주 천천히 숨 쉬듯 커졌다 작아지고, 마우스 반대쪽으로 살짝 밀려 깊이감을 준다.
    /// 화면 가장자리가 비지 않도록 기본 배율을 조금 키워 둔다.
    /// </summary>
    public class BackgroundMotion : MonoBehaviour
    {
        [SerializeField] float baseScale = 1.06f;
        [SerializeField] float breatheAmount = 0.015f;
        [SerializeField] float breathePeriod = 18f;
        [Tooltip("마우스를 화면 끝까지 옮겼을 때 움직이는 거리(px)")]
        [SerializeField] Vector2 parallax = new Vector2(22f, 12f);
        [SerializeField] float follow = 2.5f;

        RectTransform rt;
        Vector2 basePos;
        Vector2 offset;

        void Awake()
        {
            rt = (RectTransform)transform;
            basePos = rt.anchoredPosition;
        }

        void Update()
        {
            float t = Time.unscaledTime;
            float s = baseScale + Mathf.Sin(t * Mathf.PI * 2f / breathePeriod) * breatheAmount;
            rt.localScale = new Vector3(s, s, 1f);

            Vector2 target = Vector2.zero;
            if (Mouse.current != null && Screen.width > 0 && Screen.height > 0)
            {
                Vector2 m = Mouse.current.position.ReadValue();
                Vector2 n = new Vector2(m.x / Screen.width - 0.5f, m.y / Screen.height - 0.5f) * 2f;
                n = Vector2.ClampMagnitude(n, 1.5f);
                target = new Vector2(-n.x * parallax.x, -n.y * parallax.y);
            }
            offset = Vector2.Lerp(offset, target, 1f - Mathf.Exp(-follow * Time.unscaledDeltaTime));
            rt.anchoredPosition = basePos + offset;
        }
    }
}
