using UnityEngine;

namespace DeadFlock.Characters
{
    /// <summary>
    /// 임시 캐릭터용 대기 동작: 숨 쉬듯 몸이 아주 조금 오르내리고,
    /// 가끔 새처럼 고개를 15° 기울여 2초 동안 유지한 뒤 돌아온다 (기획 32~33번 수치).
    /// 진짜 모델이 들어오면 이 스크립트는 빼면 된다.
    /// </summary>
    public class PlaceholderIdle : MonoBehaviour
    {
        [SerializeField] Transform torso;
        [SerializeField] Transform head;
        [SerializeField] float breathAmount = 0.008f;
        [SerializeField] float breathSpeed = 1.1f;
        [SerializeField] float tiltAngle = 15f;
        [SerializeField] float tiltHold = 2f;
        [SerializeField] float tiltTurn = 0.35f;
        [SerializeField] Vector2 tiltEvery = new Vector2(5f, 12f);

        Vector3 torsoBase;
        Quaternion headBase;
        float phase, nextTilt, tiltStart = -99f, tiltSign = 1f;

        void Start()
        {
            if (torso) torsoBase = torso.localPosition;
            if (head) headBase = head.localRotation;
            phase = Random.value * 10f;
            nextTilt = Time.time + Random.Range(1f, tiltEvery.y);
        }

        void Update()
        {
            if (torso)
                torso.localPosition = torsoBase + Vector3.up * Mathf.Sin((Time.time + phase) * breathSpeed * Mathf.PI * 2f * 0.25f) * breathAmount;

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
            head.localRotation = headBase * Quaternion.Euler(0f, 0f, tiltSign * tiltAngle * k);
        }
    }
}
