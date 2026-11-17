using UnityEngine;

namespace DeadFlock.Lobby
{
    /// <summary>천장등이 미세하게 떨리다가 가끔 짧게 꺼졌다 켜진다 (3D 조명용).</summary>
    public class CeilingLampFlicker : MonoBehaviour
    {
        [SerializeField] Light lamp;
        [SerializeField] Renderer bulb;
        [SerializeField] Color emission = new Color(0.85f, 0.9f, 1f);
        [SerializeField] float emissionStrength = 4f;
        [SerializeField] float jitter = 0.08f;
        [SerializeField] float dropoutChance = 0.08f;
        [SerializeField] Vector2 dropoutLength = new Vector2(0.05f, 0.2f);

        float baseIntensity;
        float until;
        float seed;
        Material mat;

        void Awake()
        {
            baseIntensity = lamp ? lamp.intensity : 1f;
            seed = Random.value * 50f;
            if (bulb) mat = bulb.material;
        }

        void Update()
        {
            float t = Time.unscaledTime;
            float k = 1f - jitter * Mathf.PerlinNoise(seed, t * 8f);
            if (t >= until && Random.value < dropoutChance * Time.unscaledDeltaTime)
                until = t + Random.Range(dropoutLength.x, dropoutLength.y);
            if (t < until) k = 0.12f;
            if (lamp) lamp.intensity = baseIntensity * k;
            if (mat) mat.SetColor("_EmissionColor", emission * emissionStrength * k);
        }
    }
}
