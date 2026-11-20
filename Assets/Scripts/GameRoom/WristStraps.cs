using System.Collections;
using UnityEngine;

namespace DeadFlock.GameRoom
{
    /// <summary>
    /// 구속 의자 팔걸이의 가죽 손목 벨트. 처음엔 풀려서 늘어져 있다가, 잠기면 손목 위로 감겨 닫힌다.
    /// open/closed 두 자세 사이를 짧게 움직인다. 생존자는 나중에 Unlock으로 다시 풀린다 (기획 80번).
    /// </summary>
    public class WristStraps : MonoBehaviour
    {
        [SerializeField] Transform[] straps;      // 벨트 몸통 (팔걸이 바깥쪽 경첩 기준으로 회전)
        [SerializeField] Vector3 openEuler = new Vector3(0, 0, 95f);
        [SerializeField] Vector3 closedEuler = Vector3.zero;
        [SerializeField] float time = 0.18f;

        public bool Locked { get; private set; }

        void Awake() { Set(0f); }

        public void Lock() { if (!Locked) { Locked = true; StartCoroutine(Move(0f, 1f)); } }
        public void Unlock() { if (Locked) { Locked = false; StartCoroutine(Move(1f, 0f)); } }

        IEnumerator Move(float from, float to)
        {
            for (float t = 0; t < time; t += Time.deltaTime) { Set(Mathf.Lerp(from, to, t / time)); yield return null; }
            Set(to);
        }

        void Set(float k)
        {
            if (straps == null) return;
            for (int i = 0; i < straps.Length; i++)
            {
                if (!straps[i]) continue;
                float side = straps[i].localPosition.x < 0 ? -1f : 1f;
                var open = new Vector3(openEuler.x, openEuler.y, openEuler.z * side);
                straps[i].localRotation = Quaternion.Slerp(Quaternion.Euler(open), Quaternion.Euler(closedEuler), k);
            }
        }
    }
}
