using UnityEngine;

namespace DeadFlock.Characters
{
    /// <summary>
    /// 진짜 새 캐릭터(사람형 뼈대)의 대기 동작: 숨 쉬듯 가슴이 아주 조금 들썩이고,
    /// 가끔 새처럼 고개를 15° 기울여 2초 동안 유지한 뒤 돌아온다 (기획 32~33번 수치).
    /// 뼈 방향과 상관없이 캐릭터 기준 축(앞·옆)으로 돌린다.
    /// </summary>
    public class BirdIdle : MonoBehaviour
    {
        [SerializeField] Transform chest;
        [SerializeField] Transform head;
        [SerializeField] float breathAngle = 1.2f;
        [SerializeField] float breathSpeed = 1.1f;
        [SerializeField] float tiltAngle = 15f;
        [SerializeField] float tiltHold = 2f;
        [SerializeField] float tiltTurn = 0.35f;
        [SerializeField] Vector2 tiltEvery = new Vector2(5f, 12f);

        Quaternion chestBase, headBase;
        float phase, nextTilt, tiltStart = -99f, tiltSign = 1f;

        public void Setup(Transform chestBone, Transform headBone) { chest = chestBone; head = headBone; }

        void Start()
        {
            if (chest) chestBase = chest.localRotation;
            if (head) headBase = head.localRotation;
            phase = Random.value * 10f;
            nextTilt = Time.time + Random.Range(1f, tiltEvery.y);
        }

        void OnDisable()
        {
            // 처형 연출 등이 뼈를 직접 움직일 수 있게 원래 자세로 돌려 둔다
            if (chest) chest.localRotation = chestBase;
            if (head) head.localRotation = headBase;
        }

        void LateUpdate()
        {
            if (chest)
            {
                chest.localRotation = chestBase;
                float b = Mathf.Sin((Time.time + phase) * breathSpeed * Mathf.PI * 2f * 0.25f) * breathAngle;
                chest.rotation = Quaternion.AngleAxis(-b, transform.right) * chest.rotation;
            }
            if (!head) return;
            if (Time.time >= nextTilt)
            {
                tiltStart = Time.time;
                tiltSign = Random.value < 0.5f ? -1f : 1f;
                nextTilt = Time.time + tiltTurn * 2f + tiltHold + Random.Range(tiltEvery.x, tiltEvery.y);
            }
            float t = Time.time - tiltStart, k;
            if (t < tiltTurn) k = t / tiltTurn;
            else if (t < tiltTurn + tiltHold) k = 1f;
            else if (t < tiltTurn * 2f + tiltHold) k = 1f - (t - tiltTurn - tiltHold) / tiltTurn;
            else k = 0f;
            k = k * k * (3f - 2f * k);
            head.localRotation = headBase;
            head.rotation = Quaternion.AngleAxis(tiltSign * tiltAngle * k, transform.forward) * head.rotation;
        }
    }
}
