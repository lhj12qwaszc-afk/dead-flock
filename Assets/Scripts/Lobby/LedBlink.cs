using UnityEngine;

namespace DeadFlock.Lobby
{
    /// <summary>감시카메라 녹화 표시등 (3D). 일정 간격으로 깜빡인다.</summary>
    public class LedBlink : MonoBehaviour
    {
        [SerializeField] Renderer led;
        [SerializeField] Color color = new Color(1f, 0.1f, 0.05f);
        [SerializeField] float intensity = 6f;
        [SerializeField] float period = 1.4f;
        [Range(0f, 1f)] [SerializeField] float onRatio = 0.55f;

        Material mat;

        void Awake() { if (led) mat = led.material; }

        void Update()
        {
            if (!mat) return;
            bool on = Mathf.Repeat(Time.unscaledTime, period) < period * onRatio;
            mat.SetColor("_EmissionColor", color * (on ? intensity : 0.05f));
        }
    }
}
