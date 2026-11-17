using UnityEngine;

namespace DeadFlock.Lobby
{
    /// <summary>
    /// 고정 카메라가 아주 미세하게 흔들려 감시카메라로 보고 있는 느낌을 준다.
    /// 위치는 그대로, 각도만 0.3도 안팎으로 천천히 움직인다.
    /// </summary>
    public class CameraDrift : MonoBehaviour
    {
        [SerializeField] float angle = 0.3f;
        [SerializeField] float speed = 0.12f;

        Quaternion baseRot;
        float seed;

        void Awake()
        {
            baseRot = transform.localRotation;
            seed = Random.value * 100f;
        }

        void Update()
        {
            float t = Time.unscaledTime * speed;
            float x = (Mathf.PerlinNoise(seed, t) - 0.5f) * 2f * angle;
            float y = (Mathf.PerlinNoise(seed + 13f, t) - 0.5f) * 2f * angle;
            transform.localRotation = baseRot * Quaternion.Euler(x, y, 0f);
        }
    }
}
