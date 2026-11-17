using UnityEngine;
using UnityEngine.UI;

namespace DeadFlock.UI.Ambience
{
    /// <summary>CCTV 녹화 표시등처럼 일정한 간격으로 깜빡인다.</summary>
    public class BlinkLight : MonoBehaviour
    {
        [SerializeField] Graphic target;
        [SerializeField] float period = 1.4f;
        [Range(0f, 1f)] [SerializeField] float onRatio = 0.55f;
        [SerializeField] float onAlpha = 1f;
        [SerializeField] float offAlpha = 0.1f;

        void Update()
        {
            if (target == null) return;
            bool on = Mathf.Repeat(Time.unscaledTime, period) < period * onRatio;
            var c = target.color;
            c.a = Mathf.MoveTowards(c.a, on ? onAlpha : offAlpha, Time.unscaledDeltaTime * 12f);
            target.color = c;
        }
    }
}
