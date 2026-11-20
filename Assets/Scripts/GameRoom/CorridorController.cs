using System.Collections;
using System.Linq;
using DeadFlock.Net;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadFlock.GameRoom
{
    /// <summary>
    /// 대기실 → 게임 방 사이의 복도 이동 장면 (기획 70·71번).
    /// 플레이어들이 줄지어 복도를 걸어가는 모습을 감시카메라(CCTV) 화면으로 보여 주고, 끝나면 게임 방으로 넘어간다.
    /// 인원은 온라인 방의 참가자 수 (없으면 4명).
    /// </summary>
    public class CorridorController : MonoBehaviour
    {
        [SerializeField] GameObject[] walkerPrefabs;
        [SerializeField] Transform spawn;
        [SerializeField] string nextScene = "GameRoom";
        [SerializeField] float duration = 8f;
        [SerializeField] ScreenFade fade;

        [Header("CCTV 화면")]
        [SerializeField] Text timeText;
        [SerializeField] Graphic recDot;
        [SerializeField] RawImage noise;

        Texture2D noiseTex;
        float clockStart;

        void Start()
        {
            var room = FindAnyObjectByType<RoomService>();
            int n = 4;
            if (room != null && room.InRoom) n = Mathf.Clamp(room.SeatOrder.Count > 0 ? room.SeatOrder.Count : room.Current.PlayerCount, 1, 4);

            for (int i = 0; i < n; i++)
            {
                var w = Instantiate(walkerPrefabs[i % walkerPrefabs.Length], spawn.position + new Vector3((i % 2 == 0 ? -0.25f : 0.25f), 0, -i * 1.1f), spawn.rotation);
                var cw = w.GetComponent<CorridorWalker>();
                if (cw) cw.startDelay = 0.3f + i * 0.35f;
            }

            noiseTex = new Texture2D(320, 180, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            if (noise) noise.texture = noiseTex;
            clockStart = Random.Range(2f * 3600f, 4f * 3600f); // 새벽 시간대
            if (fade) fade.FadeIn(0.6f);
            StartCoroutine(Run());
        }

        IEnumerator Run()
        {
            yield return new WaitForSeconds(duration);
            if (fade) fade.FadeOut(0.8f);
            yield return new WaitForSeconds(0.9f);
            SceneManager.LoadScene(nextScene);
        }

        void Update()
        {
            if (timeText)
            {
                var s = clockStart + Time.timeSinceLevelLoad;
                timeText.text = System.DateTime.Now.ToString("yyyy-MM-dd") + "  " + System.TimeSpan.FromSeconds(s).ToString(@"hh\:mm\:ss");
            }
            if (recDot) recDot.enabled = Mathf.Repeat(Time.time, 1f) < 0.6f;
            if (noise && Time.frameCount % 2 == 0)
            {
                var px = noiseTex.GetPixels32();
                int w = noiseTex.width, band = Random.Range(0, noiseTex.height);
                for (int i = 0; i < px.Length; i++)
                {
                    int y = i / w; byte v = (byte)Random.Range(0, 255);
                    byte a = (byte)(Mathf.Abs(y - band) < 2 ? 32 : (y % 2 == 0 ? 7 : 3));
                    px[i] = new Color32(v, v, v, a);
                }
                noiseTex.SetPixels32(px); noiseTex.Apply(false);
            }
        }
    }
}
