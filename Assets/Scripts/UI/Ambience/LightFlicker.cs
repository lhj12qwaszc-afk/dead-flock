using UnityEngine;
using UnityEngine.UI;

namespace DeadFlock.UI.Ambience
{
    /// <summary>
    /// 낡은 전등처럼 빛이 미세하게 떨리다가, 가끔 툭 꺼졌다 켜진다.
    /// 같은 전등에서 나온 빛(전등 주변, 바닥 빛 웅덩이)은 targets에 함께 넣어 같이 깜빡이게 한다.
    /// </summary>
    public class LightFlicker : MonoBehaviour
    {
        [SerializeField] Graphic[] targets;
        [SerializeField] float[] baseAlpha;
        [Tooltip("평소 미세하게 떨리는 정도 (0~1)")]
        [SerializeField] float jitter = 0.12f;
        [SerializeField] float jitterSpeed = 9f;
        [Tooltip("1초에 꺼짐이 일어날 확률")]
        [SerializeField] float dropoutChance = 0.12f;
        [SerializeField] Vector2 dropoutLength = new Vector2(0.04f, 0.22f);
        [Tooltip("꺼질 때 남는 밝기 (0이면 완전히 꺼짐)")]
        [SerializeField] float dropoutLevel = 0.15f;

        float seed;
        float dropoutUntil;
        int pendingBlinks;
        float nextBlinkAt;

        void Awake() => seed = Random.value * 100f;

        void Update()
        {
            float t = Time.unscaledTime;
            float level = 1f - jitter * Mathf.PerlinNoise(seed, t * jitterSpeed);

            if (t >= dropoutUntil)
            {
                if (pendingBlinks > 0 && t >= nextBlinkAt)
                {
                    pendingBlinks--;
                    dropoutUntil = t + Random.Range(dropoutLength.x, dropoutLength.y) * 0.6f;
                }
                else if (pendingBlinks == 0 && Random.value < dropoutChance * Time.unscaledDeltaTime)
                {
                    dropoutUntil = t + Random.Range(dropoutLength.x, dropoutLength.y);
                    // 가끔은 두세 번 연달아 깜빡인다.
                    pendingBlinks = Random.value < 0.4f ? Random.Range(1, 3) : 0;
                    nextBlinkAt = dropoutUntil + Random.Range(0.06f, 0.18f);
                }
            }
            if (t < dropoutUntil) level = dropoutLevel;

            for (int i = 0; i < targets.Length; i++)
            {
                if (targets[i] == null) continue;
                var c = targets[i].color;
                c.a = (baseAlpha != null && i < baseAlpha.Length ? baseAlpha[i] : 1f) * level;
                targets[i].color = c;
            }
        }
    }
}
