using UnityEngine;

namespace DeadFlock.GameRoom
{
    /// <summary>
    /// 복도를 걸어가는 임시 캐릭터. 정해진 시간에 출발해 앞(+Z)으로 걷고, 다리를 번갈아 흔들며 몸이 살짝 오르내린다.
    /// </summary>
    public class CorridorWalker : MonoBehaviour
    {
        [SerializeField] Transform legL, legR, body;
        public float startDelay;
        public float speed = 1.15f;
        public float endZ = 12f;

        float t, bodyY, dist;

        void Start() { if (body) bodyY = body.localPosition.y; }

        void Update()
        {
            t += Time.deltaTime;
            if (t < startDelay || transform.position.z >= endZ) { Pose(0f); return; }
            float step = speed * Time.deltaTime;
            transform.position += transform.forward * step;
            dist += step;
            Pose(dist);
        }

        void Pose(float d)
        {
            float ph = d * 4.2f;                       // 걸음 주기
            float swing = Mathf.Sin(ph) * 24f;
            if (legL) legL.localRotation = Quaternion.Euler(swing, 0, 0);
            if (legR) legR.localRotation = Quaternion.Euler(-swing, 0, 0);
            if (body) { var p = body.localPosition; p.y = bodyY + Mathf.Abs(Mathf.Sin(ph)) * 0.025f; body.localPosition = p; }
        }
    }
}
