using UnityEngine;

namespace DeadFlock.GameRoom
{
    /// <summary>
    /// 복도를 걸어가는 캐릭터. 정해진 시간에 출발해 앞(+Z)으로 걷고, 다리를 번갈아 흔들며 몸이 살짝 오르내린다.
    /// 진짜 캐릭터(사람형 뼈대)는 허벅지·정강이·팔 뼈를 캐릭터 기준 옆축으로 돌린다.
    /// </summary>
    public class CorridorWalker : MonoBehaviour
    {
        [SerializeField] Transform legL, legR, body;
        [Header("사람형 뼈대 (진짜 캐릭터)")]
        [SerializeField] bool boneMode;
        [SerializeField] Transform kneeL, kneeR, armL, armR;
        public float startDelay;
        public float speed = 1.15f;
        public float endZ = 12f;

        float t, bodyY, dist;
        Quaternion bL, bR, bKL, bKR, bAL, bAR;

        void Start()
        {
            if (body) bodyY = body.localPosition.y;
            if (boneMode)
            {
                if (legL) bL = legL.localRotation; if (legR) bR = legR.localRotation;
                if (kneeL) bKL = kneeL.localRotation; if (kneeR) bKR = kneeR.localRotation;
                if (armL) bAL = armL.localRotation; if (armR) bAR = armR.localRotation;
            }
        }

        void Update()
        {
            t += Time.deltaTime;
            if (t < startDelay || transform.position.z >= endZ) { Pose(0f); return; }
            float step = speed * Time.deltaTime;
            transform.position += transform.forward * step;
            dist += step;
            Pose(dist);
        }

        void Turn(Transform b, Quaternion baseRot, float deg)
        {
            if (!b) return;
            b.localRotation = baseRot;
            b.rotation = Quaternion.AngleAxis(deg, transform.right) * b.rotation;
        }

        void Pose(float d)
        {
            float ph = d * 4.2f;                       // 걸음 주기
            float swing = Mathf.Sin(ph) * 24f;
            if (boneMode)
            {
                Turn(legL, bL, -swing); Turn(legR, bR, swing);
                Turn(kneeL, bKL, Mathf.Max(0f, Mathf.Sin(ph)) * 28f);
                Turn(kneeR, bKR, Mathf.Max(0f, -Mathf.Sin(ph)) * 28f);
                Turn(armL, bAL, swing * 0.6f); Turn(armR, bAR, -swing * 0.6f);
            }
            else
            {
                if (legL) legL.localRotation = Quaternion.Euler(swing, 0, 0);
                if (legR) legR.localRotation = Quaternion.Euler(-swing, 0, 0);
            }
            if (body) { var p = body.localPosition; p.y = bodyY + Mathf.Abs(Mathf.Sin(ph)) * 0.025f; body.localPosition = p; }
        }
    }
}
