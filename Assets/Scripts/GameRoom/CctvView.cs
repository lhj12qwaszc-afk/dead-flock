using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace DeadFlock.GameRoom
{
    /// <summary>
    /// 처형 장면 동안 생존자 모두가 같은 감시카메라(CCTV) 화면으로 피해자를 지켜본다.
    /// - 피해자 맞은편 천장 구석에서 피해자 의자를 비추는 구도, 아주 천천히 다가감
    /// - 흑백 + 밝기 올림(적외선 야간 촬영 느낌이라 암전 중에도 형체가 희미하게 보임) + 거친 입자
    /// - 화면 위: REC 빨간 점, 카메라 번호, 시각 / 잡음과 가로 줄무늬
    /// 끝나면 원래 자리 시점으로 돌아간다.
    /// </summary>
    public class CctvView : MonoBehaviour
    {
        GameRoomController room;
        Volume volume;
        Canvas canvas;
        RawImage noise;
        Text recText, camText, timeText;
        Texture2D noiseTex;
        Light ir;                 // 적외선 조명 흉내: 암전 중에도 형체가 희미하게 보이도록 (CCTV를 보는 사람 화면에만)
        Canvas hiddenUi;
        Vector3 savedPos; Quaternion savedRot; float savedFov;
        bool shownMine;   // CCTV 동안만 잠깐 보여 준 내 몸
        Vector3 camFrom, camTo, lookAt;
        float t0, clockStart;
        public bool Active { get; private set; }

        public void Init(GameRoomController r)
        {
            room = r;
            // 흑백·밝기·입자 효과 (평소엔 꺼 둠)
            var vgo = new GameObject("CctvVolume"); vgo.transform.SetParent(transform, false);
            volume = vgo.AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 50; volume.weight = 0f;
            var prof = ScriptableObject.CreateInstance<VolumeProfile>();
            var ca = prof.Add<ColorAdjustments>(true); ca.saturation.Override(-100f); ca.postExposure.Override(2.2f); ca.contrast.Override(28f);
            var fg = prof.Add<FilmGrain>(true); fg.type.Override(FilmGrainLookup.Medium4); fg.intensity.Override(0.85f); fg.response.Override(0.3f);
            var vg = prof.Add<Vignette>(true); vg.intensity.Override(0.45f); vg.smoothness.Override(0.6f);
            var ld = prof.Add<LensDistortion>(true); ld.intensity.Override(-0.18f);
            volume.sharedProfile = prof;

            // 화면 위 표시
            var cgo = new GameObject("CctvOverlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            cgo.transform.SetParent(transform, false);
            canvas = cgo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 40;
            var sc = cgo.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080);
            var root = (RectTransform)cgo.transform;
            noiseTex = new Texture2D(320, 180, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            noise = new GameObject("Noise", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            noise.transform.SetParent(root, false); noise.texture = noiseTex; noise.raycastTarget = false;
            var nrt = noise.rectTransform; nrt.anchorMin = Vector2.zero; nrt.anchorMax = Vector2.one; nrt.offsetMin = nrt.offsetMax = Vector2.zero;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            recText = Label(root, font, new Vector2(0, 1), new Vector2(60, -50), TextAnchor.UpperLeft, 46, new Color(1f, 0.15f, 0.1f));
            recText.text = "● REC";
            camText = Label(root, font, new Vector2(1, 1), new Vector2(-60, -50), TextAnchor.UpperRight, 40, new Color(0.9f, 0.9f, 0.9f));
            timeText = Label(root, font, new Vector2(1, 0), new Vector2(-60, 50), TextAnchor.LowerRight, 36, new Color(0.9f, 0.9f, 0.9f));
            canvas.enabled = false;
            clockStart = Random.Range(2f * 3600f, 4f * 3600f);
            ir = new GameObject("IrLight").AddComponent<Light>(); ir.transform.SetParent(transform, false);
            ir.type = LightType.Point; ir.range = 9f; ir.intensity = 0.45f; ir.color = Color.white; ir.shadows = LightShadows.None; ir.enabled = false;
        }

        static Text Label(RectTransform root, Font font, Vector2 anchor, Vector2 pos, TextAnchor align, int size, Color c)
        {
            var t = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            t.transform.SetParent(root, false);
            var rt = t.rectTransform; rt.anchorMin = rt.anchorMax = rt.pivot = anchor; rt.anchoredPosition = pos; rt.sizeDelta = new Vector2(600, 80);
            t.font = font; t.fontSize = size; t.alignment = align; t.color = c; t.raycastTarget = false;
            return t;
        }

        /// <summary>피해자 의자를 비추는 CCTV 화면으로 전환.</summary>
        public IEnumerator Begin(Transform victimSeat, int camNumber)
        {
            var cam = room.PlayerCamera;
            savedPos = cam.transform.position; savedRot = cam.transform.rotation; savedFov = cam.fieldOfView;
            room.LookLocked = true;
            // 1인칭이라 평소엔 없는 내 몸을 CCTV 화면에서는 보이게 (살아 있을 때만)
            var ed = FindAnyObjectByType<ExecutionDirector>();
            shownMine = !(ed && ed.IsDead(room.MySeat));
            if (shownMine) room.SetMyBodyVisible(true);

            // 피해자 맞은편 천장 구석 (살짝 옆으로 비껴서) → 피해자 상반신을 내려다봄
            var dir = new Vector3(victimSeat.position.x, 0, victimSeat.position.z).normalized;
            var side = Vector3.Cross(Vector3.up, dir);
            camFrom = -dir * 2.9f + side * 0.9f + Vector3.up * 2.75f;
            lookAt = victimSeat.position + Vector3.up * 0.9f;
            camTo = Vector3.Lerp(camFrom, lookAt, 0.3f);                  // 아주 천천히 다가감
            camText.text = $"CAM {camNumber:00}";

            yield return Static(0.18f);
            cam.transform.SetPositionAndRotation(camFrom, Quaternion.LookRotation(lookAt - camFrom));
            cam.fieldOfView = 36f;
            volume.weight = 1f; canvas.enabled = true; Active = true; t0 = Time.time;
            ir.enabled = true; ir.transform.position = camFrom;
            var ct = FindAnyObjectByType<CardTable>(); var ui = ct ? ct.transform.Find("CardUI") : null; hiddenUi = ui ? ui.GetComponent<Canvas>() : null; if (hiddenUi) hiddenUi.enabled = false;   // 카드 게임 글자는 잠시 숨김
        }

        /// <summary>원래 자리 시점으로 돌아감.</summary>
        public IEnumerator End()
        {
            if (!Active) yield break;
            yield return Static(0.18f);
            Active = false; volume.weight = 0f; canvas.enabled = false; ir.enabled = false;
            if (hiddenUi) hiddenUi.enabled = true;
            var cam = room.PlayerCamera;
            cam.transform.SetPositionAndRotation(savedPos, savedRot); cam.fieldOfView = savedFov;
            if (shownMine) { room.SetMyBodyVisible(false); shownMine = false; }
            room.LookLocked = false;
        }

        // 화면 전환 때 잠깐 지지직
        IEnumerator Static(float time)
        {
            bool was = canvas.enabled;
            canvas.enabled = true;
            for (float t = 0; t < time; t += Time.deltaTime) { FillNoise(200, 255); yield return null; }
            canvas.enabled = was;
        }

        void FillNoise(byte bandA, byte baseA)
        {
            var px = noiseTex.GetPixels32();
            int w = noiseTex.width, band = Random.Range(0, noiseTex.height);
            for (int i = 0; i < px.Length; i++)
            {
                int y = i / w; byte v = (byte)Random.Range(0, 255);
                byte a = (byte)(Mathf.Abs(y - band) < 3 ? bandA : (y % 2 == 0 ? baseA : baseA / 2));
                px[i] = new Color32(v, v, v, a);
            }
            noiseTex.SetPixels32(px); noiseTex.Apply(false);
        }

        void Update()
        {
            if (!Active) return;
            var cam = room.PlayerCamera.transform;
            float k = Mathf.Clamp01((Time.time - t0) / 10f);
            var p = Vector3.Lerp(camFrom, camTo, k);
            cam.SetPositionAndRotation(p, Quaternion.LookRotation(lookAt - p));
            var ex = GetComponentInParent<ExecutionDirector>();
            ir.intensity = Mathf.Lerp(2.2f, 0.3f, ex ? ex.RoomLevel : 1f);   // 방이 어두울수록 적외선을 세게
            recText.enabled = Mathf.Repeat(Time.time, 1f) < 0.6f;
            timeText.text = System.DateTime.Now.ToString("yyyy-MM-dd") + "  " + System.TimeSpan.FromSeconds(clockStart + Time.timeSinceLevelLoad).ToString(@"hh\:mm\:ss");
            if (Time.frameCount % 2 == 0) FillNoise(40, 9);
        }
    }
}
