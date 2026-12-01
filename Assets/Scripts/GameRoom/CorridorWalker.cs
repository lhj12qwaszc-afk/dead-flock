using UnityEngine;

namespace DeadFlock.GameRoom
{
    /// <summary>
    /// 복도를 걸어가는 캐릭터. 정해진 시간에 출발해 앞(+Z)으로 걷고, 다리를 번갈아 흔들며 몸이 살짝 오르내린다.
    /// 진짜 캐릭터(사람형 뼈대)는 허벅지·정강이·팔 뼈를 캐릭터 기준 옆축으로 돌린다.
    /// 11/29 테스트 피드백(무릎이 반대로 굽음, 보폭이 너무 큼, 꼿꼿하게 미끄러지듯 감, 고개가 안 움직임)으로 다듬음:
    /// - 무릎은 다리가 뒤에서 앞으로 넘어오는 동안에만 굽고, 앞으로 뻗을 때는 펴짐
    /// - 다리 흔드는 각도를 줄이고, 걸음 주기를 실제 보폭에 맞춰 발이 미끄러지지 않게
    /// - 상체를 살짝 숙이고, 걸음마다 허리가 좌우로 비틀리고 몸이 옆으로 흔들림, 고개도 끄덕임
    /// </summary>
    public class CorridorWalker : MonoBehaviour
    {
        [SerializeField] Transform legL, legR, body;
        [Header("사람형 뼈대 (진짜 캐릭터)")]
        [SerializeField] bool boneMode;
        [SerializeField] Transform kneeL, kneeR, armL, armR;
        public float startDelay;
        public float speed = 1.0f;
        public float endZ = 12f;

        const float HipSwing = 17f;      // 다리 앞뒤 흔들림 (도)
        const float LegInward = 6f;      // 12/1: 서 있는 자세가 다리를 ㅅ자로 벌리고 있어서(발 사이 35cm) 허벅지를 안쪽으로 모아 발이 몸 아래로 오게 (약 20cm)
        const float KneeBend = 38f;      // 다리를 앞으로 옮길 때 무릎 굽힘 (도)
        const float StepPerMeter = 5.6f; // 걸음 주기 (라디안/미터) — 보폭 약 0.56m

        float t, bodyY, bodyX, dist;
        Quaternion bL, bR, bKL, bKR, bAL, bAR, bSpine, bChest, bHead;
        Transform spine, chest, head;

        void Start()
        {
            if (body) { bodyY = body.localPosition.y; bodyX = body.localPosition.x; }
            if (boneMode)
            {
                if (legL) bL = legL.localRotation; if (legR) bR = legR.localRotation;
                if (kneeL) bKL = kneeL.localRotation; if (kneeR) bKR = kneeR.localRotation;
                if (armL) bAL = armL.localRotation; if (armR) bAR = armR.localRotation;
                var an = GetComponentInChildren<Animator>();
                if (an && an.isHuman)
                {
                    spine = an.GetBoneTransform(HumanBodyBones.Spine);
                    chest = an.GetBoneTransform(HumanBodyBones.Chest);
                    head = an.GetBoneTransform(HumanBodyBones.Head);
                    if (spine) bSpine = spine.localRotation;
                    if (chest) bChest = chest.localRotation;
                    if (head) bHead = head.localRotation;
                }
            }
        }

        void Update()
        {
            t += Time.deltaTime;
            if (t < startDelay || transform.position.z >= endZ) { Pose(0f, 0f); return; }
            float step = speed * Time.deltaTime;
            transform.position += transform.forward * step;
            dist += step;
            Pose(dist, Mathf.Clamp01((t - startDelay) / 0.5f));   // 출발할 때 0.5초 동안 자세가 서서히 들어감
        }

        Quaternion Rot(Quaternion baseRot, Transform b, Vector3 axis, float deg)
        {
            b.localRotation = baseRot;
            return Quaternion.AngleAxis(deg, axis) * b.rotation;
        }

        void Turn(Transform b, Quaternion baseRot, float deg)
        {
            if (!b) return;
            b.rotation = Rot(baseRot, b, transform.right, deg);
        }

        void Pose(float d, float w)
        {
            float ph = d * StepPerMeter;
            float s = Mathf.Sin(ph), c = Mathf.Cos(ph);
            float swing = s * HipSwing * w;
            if (boneMode)
            {
                // 왼다리 각도 = -swing (음수 = 앞). 앞으로 넘어오는 동안(c > 0) 왼무릎이 굽고, 오른쪽은 반대.
                Turn(legL, bL, -swing); Turn(legR, bR, swing);
                // 다리 모으기: 왼다리는 오른쪽으로, 오른다리는 왼쪽으로 (몸 앞뒤 축 기준)
                if (legL) legL.rotation = Quaternion.AngleAxis(LegInward, transform.forward) * legL.rotation;
                if (legR) legR.rotation = Quaternion.AngleAxis(-LegInward, transform.forward) * legR.rotation;
                Turn(kneeL, bKL, Mathf.Max(0f, c) * KneeBend * w);
                Turn(kneeR, bKR, Mathf.Max(0f, -c) * KneeBend * w);
                Turn(armL, bAL, swing * 0.7f); Turn(armR, bAR, -swing * 0.7f);

                // 상체: 앞으로 5° 숙이고, 걸음마다 좌우로 비틀림·기울어짐
                if (spine)
                {
                    spine.localRotation = bSpine;
                    spine.rotation = Quaternion.AngleAxis(5f * w, transform.right)
                                   * Quaternion.AngleAxis(-s * 4f * w, transform.up)
                                   * Quaternion.AngleAxis(s * 2f * w, transform.forward) * spine.rotation;
                }
                if (chest) { chest.localRotation = bChest; chest.rotation = Quaternion.AngleAxis(s * 3f * w, transform.up) * chest.rotation; }
                // 고개: 걸음마다 살짝 끄덕이고(한 걸음에 한 번), 몸 비틀림과 반대로 조금 돌아 정면 유지
                if (head)
                {
                    head.localRotation = bHead;
                    head.rotation = Quaternion.AngleAxis((2f + Mathf.Abs(c) * 3f) * w, transform.right)
                                  * Quaternion.AngleAxis(s * 2f * w, transform.up) * head.rotation;
                }
            }
            else
            {
                if (legL) legL.localRotation = Quaternion.Euler(swing, 0, 0);
                if (legR) legR.localRotation = Quaternion.Euler(-swing, 0, 0);
            }
            // 몸: 발이 땅을 디딜 때 낮고 다리가 지나갈 때 높게 (한 걸음에 한 번), 디딘 발 쪽으로 살짝 옆 이동
            if (body)
            {
                var p = body.localPosition;
                p.y = bodyY + (Mathf.Abs(c) - 0.5f) * -0.03f * w;
                p.x = bodyX + s * 0.018f * w;
                body.localPosition = p;
            }
        }
    }
}
