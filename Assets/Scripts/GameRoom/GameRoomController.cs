using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DeadFlock.Net;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.InputSystem;

namespace DeadFlock.GameRoom
{
    /// <summary>
    /// 실제 카드 게임 방 (심문실).
    /// - 참가 인원만큼만 구속 의자를 원형 테이블 둘레에 균등 배치 (기획 75·76번)
    /// - 좌석은 방장이 시작할 때 섞어 둔 순서대로 (기획 74번). 내 자리가 카메라 쪽(앞)에 오게 돌린다.
    /// - 다른 플레이어는 임시 새 캐릭터로 앉히고 번호표에 수감 번호를 쓴다.
    /// - 들어오면 내 자리 뒤에서 앉는 위치로 카메라가 내려앉고(기획 73번), 손목 가죽 벨트가 자동으로 잠긴다(기획 79번).
    /// - 1인칭 시점, 마우스로 고개를 조금 돌려 둘러볼 수 있다.
    /// 온라인 방 없이 이 씬을 바로 켜면 4명(나 + 임시 3명)으로 보여 준다.
    /// </summary>
    public class GameRoomController : MonoBehaviour
    {
        [SerializeField] Transform seatsRoot;
        [SerializeField] GameObject chairPrefab;
        [SerializeField] GameObject[] birdPrefabs;
        [SerializeField] Camera playerCamera;
        [SerializeField] float seatRadius = 1.05f;
        [SerializeField] float eyeHeight = 1.3f;
        [SerializeField] AudioMixerGroup sfxGroup;

        [Header("1인칭 둘러보기")]
        [SerializeField] float lookYaw = 55f;
        [SerializeField] float lookPitchUp = 20f;
        [SerializeField] float lookPitchDown = 40f;
        [SerializeField] float lookSpeed = 0.08f;

        [Header("오프라인 시험")]
        [SerializeField, Range(2, 4)] int offlinePlayers = 4;

        public int SeatCount { get; private set; }
        public int MySeat { get; private set; }
        public bool Seated { get; private set; }

        /// <summary>좌석 순서대로의 플레이어 ID (온라인이면 실제 ID, 오프라인이면 me/bot1..)</summary>
        public IReadOnlyList<string> Order => order;
        public Transform SeatAt(int i) => seatsRoot.GetChild(i);
        public string LabelOf(int i) => labels[i];
        public GameObject BirdAt(int i) => birds[i];
        public WristStraps StrapsAt(int i) => i < straps.Count ? straps[i] : null;
        public bool IsBot(int i) => order[i].StartsWith("bot");
        public AudioMixerGroup SfxGroup => sfxGroup;
        /// <summary>연출(CCTV 화면 등) 중에는 마우스로 고개를 못 돌리게.</summary>
        public bool LookLocked { get; set; }
        public Camera PlayerCamera => playerCamera;

        /// <summary>게임이 끝나 CCTV로 내 자리를 비출 때, 1인칭이라 없던 내 몸을 앉혀 둔다.</summary>
        public void ShowMyBody()
        {
            if (birds[MySeat]) { birds[MySeat].SetActive(true); return; }
            var b = Instantiate(birdPrefabs[BirdIndex(FindAnyObjectByType<RoomService>(), MySeat) % birdPrefabs.Length], seatsRoot.GetChild(MySeat));
            b.name = "Player_" + (MySeat + 1);
            var num = b.GetComponentInChildren<TextMesh>(true); if (num) num.text = labels[MySeat];
            birds[MySeat] = b;
        }

        /// <summary>CCTV로 다른 사람 처형을 볼 때만 내 몸을 잠깐 보이고, 내 자리 시점으로 돌아오면 다시 숨긴다.</summary>
        public void SetMyBodyVisible(bool on)
        {
            if (on) ShowMyBody();
            else if (birds[MySeat]) birds[MySeat].SetActive(false);
        }

        /// <summary>탈락 후 관전: 카메라를 옮기고 그 자리에서 둘러보기.</summary>
        public void Spectate(Vector3 pos, Quaternion rot)
        {
            playerCamera.transform.SetPositionAndRotation(pos, rot);
            baseRot = rot; yaw = pitch = 0f;
        }

        List<string> order = new List<string>();
        readonly List<string> labels = new List<string>();
        readonly List<GameObject> birds = new List<GameObject>();
        readonly List<WristStraps> straps = new List<WristStraps>();
        Quaternion baseRot;
        float yaw, pitch;
        AudioSource sfx;

        void Start()
        {
            sfx = gameObject.AddComponent<AudioSource>();
            sfx.outputAudioMixerGroup = sfxGroup; sfx.spatialBlend = 0f;

            var room = FindAnyObjectByType<RoomService>();
            order = room != null && room.InRoom ? room.SeatOrder : new List<string>();
            if (order.Count >= 2)
            {
                SeatCount = order.Count;
                MySeat = Mathf.Max(0, order.IndexOf(room.MyId));
            }
            else
            {
                order = Enumerable.Range(0, offlinePlayers).Select(i => i == 0 ? "me" : "bot" + i).ToList();
                SeatCount = order.Count;
                MySeat = 0;
            }

            for (int i = 0; i < SeatCount; i++)
            {
                // 내 자리가 항상 테이블의 앞쪽(-Z)에 오도록 돌려서 배치
                int rel = (i - MySeat + SeatCount) % SeatCount;
                float a = Mathf.PI * 2f * rel / SeatCount;
                var pos = new Vector3(Mathf.Sin(a + Mathf.PI) * seatRadius, 0f, Mathf.Cos(a + Mathf.PI) * seatRadius);
                var seat = new GameObject($"Seat_{i + 1}").transform;
                seat.SetParent(seatsRoot, false);
                seat.localPosition = pos;
                seat.localRotation = Quaternion.LookRotation(-new Vector3(pos.x, 0, pos.z).normalized);

                var chair = Instantiate(chairPrefab, seat);
                chair.name = "InterrogationChair";
                var s = chair.GetComponent<WristStraps>();
                straps.Add(s);
                labels.Add(i == MySeat && !(room != null && room.InRoom) ? "나" : NumberFor(room, order[i], i));

                // 지목할 때 클릭하는 영역
                var hit = seat.gameObject.AddComponent<BoxCollider>();
                hit.center = new Vector3(0, 0.85f, 0.05f); hit.size = new Vector3(0.75f, 1.7f, 0.75f);

                if (i == MySeat) { birds.Add(null); continue; } // 내 몸은 1인칭이라 그리지 않음
                var bird = Instantiate(birdPrefabs[BirdIndex(room, i) % birdPrefabs.Length], seat);
                bird.name = "Player_" + (i + 1);
                var num = bird.GetComponentInChildren<TextMesh>(true);
                if (num) { num.text = labels[i]; num.GetComponent<MeshRenderer>().enabled = false; }   // 앉기 전엔 숨김
                birds.Add(bird);
            }

            var mine = seatsRoot.GetChild(MySeat);
            var eye = mine.position + Vector3.up * eyeHeight - mine.forward * 0.05f;
            var look = Quaternion.LookRotation((new Vector3(0, 0.85f, 0) - eye).normalized);
            baseRot = look;
            StartCoroutine(SitDown(mine, eye, look));
        }

        // 자리 i 의 새: 온라인이면 대기실에서 고른(배정된) 새, 시험용이면 내가 고른 새를 내 자리에 두고 나머지를 차례로
        int BirdIndex(RoomService room, int i)
        {
            if (room != null && room.InRoom)
            {
                var sb = room.SeatBirds;
                if (sb.Count == SeatCount) return sb[i];
                return i;
            }
            int mine = RoomService.OfflineBird;
            if (mine < 0) return i;
            if (i == MySeat) return mine;
            var rest = Enumerable.Range(0, RoomService.BirdNames.Length).Where(b => b != mine).ToList();
            int k = (i - MySeat + SeatCount) % SeatCount - 1;
            return rest[k % rest.Count];
        }

        static string NumberFor(RoomService room, string id, int i)
        {
            if (room != null && room.InRoom)
            {
                var p = room.Players.FirstOrDefault(x => x.Id == id);
                if (p != null) return RoomService.NumberOf(p);
            }
            return "A-" + (100 + i * 137 % 899).ToString("000");
        }

        // 기획 73번: 의자로 다가가 앉는 장면 (1인칭: 자리 뒤에 서 있다가 걸어와 앉는다)
        IEnumerator SitDown(Transform seat, Vector3 eye, Quaternion look)
        {
            var standPos = seat.position - seat.forward * 1.1f + Vector3.up * 1.62f;
            var standRot = Quaternion.LookRotation((eye + seat.forward * 0.5f - standPos).normalized);
            playerCamera.transform.SetPositionAndRotation(standPos, standRot);
            var fade = FindAnyObjectByType<ScreenFade>();
            if (fade) fade.FadeIn(1.2f);
            yield return new WaitForSeconds(0.8f);

            const float walk = 1.6f;
            for (float t = 0; t < walk; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, t / walk);
                var p = Vector3.Lerp(standPos, eye, k);
                p.y += Mathf.Sin(k * Mathf.PI * 3f) * 0.025f * (1 - k);   // 걸음 흔들림
                if (k > 0.65f) p.y -= Mathf.Sin((k - 0.65f) / 0.35f * Mathf.PI) * 0.06f; // 앉을 때 살짝 푹
                playerCamera.transform.SetPositionAndRotation(p, Quaternion.Slerp(standRot, look, k));
                yield return null;
            }
            playerCamera.transform.SetPositionAndRotation(eye, look);
            Seated = true;
            // 자리에 앉은 뒤에야 상대 가슴 번호가 보이게
            foreach (var b in birds) if (b) { var t = b.GetComponentInChildren<TextMesh>(true); if (t) t.GetComponent<MeshRenderer>().enabled = true; }

            yield return new WaitForSeconds(0.5f);
            foreach (var s in straps) s.Lock();
            PlayClank();
        }

        void Update()
        {
            if (!Seated || LookLocked || Mouse.current == null || !Mouse.current.rightButton.isPressed) return;
            var d = Mouse.current.delta.ReadValue() * lookSpeed;
            yaw = Mathf.Clamp(yaw + d.x, -lookYaw, lookYaw);
            pitch = Mathf.Clamp(pitch - d.y, -lookPitchUp, lookPitchDown);
            playerCamera.transform.rotation = Quaternion.AngleAxis(yaw, Vector3.up) * baseRot * Quaternion.AngleAxis(pitch, Vector3.right);
        }

        // 손목 벨트가 잠기는 철컥 소리 (코드로 만듦)
        public void PlayClank()
        {
            const int rate = 44100; int n = rate / 3;
            var d = new float[n];
            var r = new System.Random(5);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float hit = Mathf.Exp(-t * 38f) * ((float)(r.NextDouble() * 2 - 1) * 0.6f + Mathf.Sin(2 * Mathf.PI * 820f * t) * 0.5f + Mathf.Sin(2 * Mathf.PI * 1430f * t) * 0.3f);
                float t2 = t - 0.09f;
                float hit2 = t2 > 0 ? Mathf.Exp(-t2 * 55f) * Mathf.Sin(2 * Mathf.PI * 610f * t2) * 0.5f : 0f;
                d[i] = (hit + hit2) * 0.7f;
            }
            var c = AudioClip.Create("StrapLock", n, 1, rate, false); c.SetData(d, 0);
            sfx.PlayOneShot(c, 0.9f);
        }
    }
}
