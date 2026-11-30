using DeadFlock.Characters;
using UnityEngine;

namespace DeadFlock.GameRoom
{
    /// <summary>
    /// 다른 플레이어가 둘러보는 방향대로 이 새의 고개를 돌린다 (11/30).
    /// - 숨쉬기·고개 갸웃(BirdIdle)이 매 프레임 머리를 원래 자세로 돌려놓은 뒤에 덧붙여 돌리므로, 이 스크립트는 그보다 늦게 돈다.
    /// - 받은 각도로 부드럽게 따라가고, 처형 등으로 BirdIdle이 꺼지면 더 이상 건드리지 않는다.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class HeadLook : MonoBehaviour
    {
        Transform head, neck;
        BirdIdle idle;
        float yaw, pitch, targetYaw, targetPitch;

        public void Setup()
        {
            var an = GetComponentInChildren<Animator>();
            if (an && an.isHuman) { head = an.GetBoneTransform(HumanBodyBones.Head); neck = an.GetBoneTransform(HumanBodyBones.Neck); }
            idle = GetComponent<BirdIdle>();
        }

        /// <summary>yaw: 좌우(+ 오른쪽), pitch: 위아래(+ 아래). 플레이어 둘러보기 범위와 같게 제한.</summary>
        public void SetTarget(float y, float p) { targetYaw = Mathf.Clamp(y, -55f, 55f); targetPitch = Mathf.Clamp(p, -20f, 40f); }

        void LateUpdate()
        {
            if (!head || (idle && !idle.enabled)) return;
            float k = 1f - Mathf.Exp(-Time.deltaTime * 8f);
            yaw = Mathf.Lerp(yaw, targetYaw, k); pitch = Mathf.Lerp(pitch, targetPitch, k);
            if (Mathf.Abs(yaw) < 0.05f && Mathf.Abs(pitch) < 0.05f) return;
            // 목이 30%, 머리가 70% 나눠서 돌아 자연스럽게
            var root = transform;
            if (neck)
                neck.rotation = Quaternion.AngleAxis(yaw * 0.3f, root.up) * Quaternion.AngleAxis(pitch * 0.3f, root.right) * neck.rotation;
            float hk = neck ? 0.7f : 1f;
            head.rotation = Quaternion.AngleAxis(yaw * hk, root.up) * Quaternion.AngleAxis(pitch * hk, root.right) * head.rotation;
        }
    }
}
