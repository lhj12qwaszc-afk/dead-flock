using System;
using System.Linq;
using System.Threading.Tasks;
using DeadFlock.GameRoom;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeadFlock.Net
{
    /// <summary>
    /// 온라인 시험용 자동 플레이어. 실행할 때 "-dfauto"를 붙였을 때만 켜진다 (평소 게임에는 영향 없음).
    /// 열린 방에 자동으로 들어가 준비하고, 게임 방에서는 컴퓨터처럼 알아서 둔다. 진행 상황은 로그에 남긴다.
    /// </summary>
    public class AutoTester : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Environment.GetCommandLineArgs().Contains("-dfauto")) return;
            var go = new GameObject("AutoTester");
            DontDestroyOnLoad(go);
            go.AddComponent<AutoTester>();
        }

        string lastStatus;

        async void Start()
        {
            Debug.Log("[AUTO] 시작");
            var rs = RoomService.Instance;
            try
            {
                await rs.EnsureSignedIn();
                Debug.Log("[AUTO] 내 ID: " + Unity.Services.Authentication.AuthenticationService.Instance.PlayerId);
                for (int i = 0; i < 60 && !rs.InRoom; i++)
                {
                    var rooms = await rs.ListRooms();
                    var r = rooms.FirstOrDefault(x => x.AvailableSlots > 0 && !x.HasPassword);
                    if (r != null) { Debug.Log($"[AUTO] 방 참가: {r.Name}"); await rs.JoinById(r.Id); break; }
                    await Task.Delay(3000);
                }
                if (!rs.InRoom) { Debug.Log("[AUTO] 방을 못 찾음"); return; }
                SceneManager.LoadScene("Lobby");
                await Task.Delay(3000);
                await rs.SetReady(true);
                Debug.Log("[AUTO] 준비 완료");
            }
            catch (Exception e) { Debug.Log("[AUTO] 오류: " + e); }
        }

        void Update()
        {
            var ct = FindAnyObjectByType<CardTable>();
            if (!ct) return;
            ct.autoPlay = true;
            if (ct.Status != lastStatus) { lastStatus = ct.Status; Debug.Log("[AUTO] " + lastStatus); }
        }
    }
}
