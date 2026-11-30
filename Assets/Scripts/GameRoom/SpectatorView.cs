using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace DeadFlock.GameRoom
{
    /// <summary>
    /// 탈락 후 관전 (기획 5번 + 11/29 지인 테스트 피드백 '유령 모드').
    /// - 죽으면 바로 유령 모드: 방 안을 자유롭게 날아다니며 본다 (WASD 이동, 마우스 휠 위아래, 오른쪽 드래그로 둘러보기, Shift 빠르게).
    /// - (11/30) 관전은 유령 모드로 고정. 감시카메라·다른 사람 시점 코드는 남아 있지만 쓰지 않음.
    /// - 죽은 동안 화면은 푸르스름하고 흐릿한 유령 느낌 (가장자리 어둡게, 살짝 번짐).
    /// - 남의 자리 시점일 땐 그 사람 몸을 잠깐 안 보이게 하고, 카드 줄도 그 사람 쪽으로 돌린다.
    /// - 다른 사람 처형 CCTV가 나오는 동안은 쉬고, 끝나면 보던 시점(유령이면 있던 자리)으로 돌아간다.
    /// </summary>
    public class SpectatorView : MonoBehaviour
    {
        const int Ghost = -2, Overview = -1;
        GameRoomController room;
        ExecutionDirector ed;
        Vector3 overviewPos; Quaternion overviewRot;
        int current = Ghost;               // -2 = 유령, -1 = 감시카메라, 그 밖엔 자리 번호
        readonly List<Renderer> hidden = new List<Renderer>();
        Canvas canvas; Text label;
        bool wasCctv;
        Volume ghostVolume;

        // 유령 카메라
        Vector3 ghostPos; float ghostYaw, ghostPitch, ghostVertVel;
        const float Speed = 1.6f, FastSpeed = 3.5f, LookSpeed = 0.12f;
        static readonly Vector3 RoomMin = new Vector3(-3.2f, 0.25f, -3.2f), RoomMax = new Vector3(3.2f, 2.7f, 3.2f);   // 7×7m 방 안쪽

        public void Init(GameRoomController r, ExecutionDirector d, Vector3 pos, Quaternion rot)
        {
            room = r; ed = d; overviewPos = pos; overviewRot = rot;

            var cgo = new GameObject("SpectatorHud", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            cgo.transform.SetParent(transform, false);
            canvas = cgo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 30;
            var sc = cgo.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080);
            label = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            label.transform.SetParent(cgo.transform, false);
            var rt = label.rectTransform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0, 40); rt.sizeDelta = new Vector2(1500, 110);
            var ct = FindAnyObjectByType<CardTable>();
            label.font = ct && ct.UiFont ? ct.UiFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 28; label.alignment = TextAnchor.LowerCenter; label.color = new Color(0.8f, 0.88f, 0.95f, 0.85f);
            label.raycastTarget = false;

            MakeGhostLook();

            // 유령 시작 위치: 내 자리 위로 살짝 떠올라 테이블을 내려다봄
            var mine = room.SeatAt(room.MySeat);
            ghostPos = mine.position + Vector3.up * 1.6f - mine.forward * 0.3f;
            var look = Quaternion.LookRotation((new Vector3(0, 0.85f, 0) - ghostPos).normalized);
            ghostYaw = look.eulerAngles.y; ghostPitch = look.eulerAngles.x > 180 ? look.eulerAngles.x - 360 : look.eulerAngles.x;
            Show(Ghost);
        }

        // 푸른빛 유령 화면: 파랗게 물들이고 채도를 낮추고, 가장자리를 어둡게, 살짝 번지게 (CCTV 화면보다 우선순위 낮음)
        void MakeGhostLook()
        {
            var go = new GameObject("GhostVolume"); go.transform.SetParent(transform, false);
            ghostVolume = go.AddComponent<Volume>(); ghostVolume.isGlobal = true; ghostVolume.priority = 40; ghostVolume.weight = 0f;
            var prof = ScriptableObject.CreateInstance<VolumeProfile>();
            var ca = prof.Add<ColorAdjustments>(true); ca.colorFilter.Override(new Color(0.62f, 0.8f, 1f)); ca.saturation.Override(-45f); ca.postExposure.Override(0.35f); ca.contrast.Override(-8f);
            var vg = prof.Add<Vignette>(true); vg.color.Override(new Color(0.02f, 0.05f, 0.12f)); vg.intensity.Override(0.42f); vg.smoothness.Override(0.7f);
            var cab = prof.Add<ChromaticAberration>(true); cab.intensity.Override(0.35f);
            var bl = prof.Add<Bloom>(true); bl.intensity.Override(0.6f); bl.threshold.Override(0.8f); bl.tint.Override(new Color(0.6f, 0.8f, 1f));
            ghostVolume.sharedProfile = prof;
            StartCoroutine(FadeGhost(1.5f));
        }

        System.Collections.IEnumerator FadeGhost(float time)
        {
            for (float t = 0; t < time; t += Time.deltaTime) { ghostVolume.weight = t / time; yield return null; }
            ghostVolume.weight = 1f;
        }

        List<int> Alive()
        {
            var list = new List<int>();
            for (int i = 0; i < room.SeatCount; i++)
                if (i != room.MySeat && room.BirdAt(i) && !ed.IsDead(i)) list.Add(i);
            return list;
        }

        const string Keys = "← → 시점 바꾸기";
        void Show(int seat)
        {
            Unhide();
            current = seat;
            room.GhostCam = seat == Ghost;
            var ct = FindAnyObjectByType<CardTable>(); if (ct) ct.SetViewSeat(seat >= 0 ? seat : -1);
            if (seat == Ghost)
            {
                ApplyGhost();
                label.text = "관전 중  ·  유령 모드\nWASD 이동  ·  마우스 휠 위아래  ·  Shift 빠르게  ·  오른쪽 드래그 둘러보기";
                return;
            }
            if (seat == Overview)
            {
                room.Spectate(overviewPos, overviewRot);
                label.text = "관전 중  ·  지금: 감시카메라\n" + Keys + "   ·   오른쪽 드래그 둘러보기";
                return;
            }
            var s = room.SeatAt(seat);
            var eye = s.position + Vector3.up * 1.3f - s.forward * 0.05f;
            room.Spectate(eye, Quaternion.LookRotation((new Vector3(0, 0.85f, 0) - eye).normalized));
            foreach (var r in room.BirdAt(seat).GetComponentsInChildren<Renderer>())
                if (r.enabled) { r.enabled = false; hidden.Add(r); }
            label.text = $"관전 중  ·  지금: {seat + 1}번 {room.LabelOf(seat)} 시점\n" + Keys + "   ·   오른쪽 드래그 둘러보기";
        }

        void ApplyGhost()
        {
            room.PlayerCamera.transform.SetPositionAndRotation(ghostPos, Quaternion.Euler(ghostPitch, ghostYaw, 0f));
        }

        void Unhide()
        {
            foreach (var r in hidden) if (r) r.enabled = true;
            hidden.Clear();
        }

        void Step(int dir)
        {
            var views = Alive(); views.Insert(0, Overview); views.Insert(0, Ghost);
            int k = Mathf.Max(0, views.IndexOf(current));
            Show(views[(k + dir + views.Count) % views.Count]);
        }

        void Update()
        {
            bool cctv = ed.Cctv && ed.Cctv.Active;
            if (cctv)
            {
                // 처형 화면 동안: 숨겼던 몸을 돌려놓고 안내 글자도 숨김
                if (!wasCctv) { Unhide(); canvas.enabled = false; room.GhostCam = false; }
                wasCctv = true; return;
            }
            if (wasCctv)
            {
                wasCctv = false; canvas.enabled = true;
                Show(Ghost);
            }
            if (room.LookLocked) return;   // 일시 메뉴 등

            var kb = Keyboard.current;
            if (kb == null) return;
            // 11/30: 관전은 유령 모드로 고정 (감시카메라·다른 사람 시점으로 바꾸기는 뺌)
            if (current != Ghost) Show(Ghost);
            MoveGhost(kb);
        }

        void MoveGhost(Keyboard kb)
        {
            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                var d = mouse.delta.ReadValue() * LookSpeed;
                ghostYaw += d.x; ghostPitch = Mathf.Clamp(ghostPitch - d.y, -80f, 85f);
            }
            var rot = Quaternion.Euler(ghostPitch, ghostYaw, 0f);
            var fwd = rot * Vector3.forward; var right = rot * Vector3.right;
            var move = Vector3.zero;
            if (kb.wKey.isPressed) move += fwd;
            if (kb.sKey.isPressed) move -= fwd;
            if (kb.dKey.isPressed) move += right;
            if (kb.aKey.isPressed) move -= right;
            float sp = kb.leftShiftKey.isPressed ? FastSpeed : Speed;
            if (move.sqrMagnitude > 0.0001f) ghostPos += move.normalized * sp * Time.deltaTime;
            // 위아래: 마우스 휠 (위로 굴리면 올라감, 한 칸에 약 12cm) — 11/30 Space/Ctrl 에서 바꿈
            if (mouse != null)
            {
                float wheel = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(wheel) > 0.01f) ghostVertVel += Mathf.Sign(wheel) * 1.2f;
            }
            ghostPos.y += ghostVertVel * Time.deltaTime;
            ghostVertVel = Mathf.MoveTowards(ghostVertVel, 0f, 8f * Time.deltaTime);   // 부드럽게 멈춤
            // 둥실 떠 있는 느낌: 아주 살짝 위아래로 흔들림
            ghostPos = Vector3.Max(RoomMin, Vector3.Min(RoomMax, ghostPos));
            var bob = Vector3.up * Mathf.Sin(Time.time * 1.3f) * 0.012f;
            room.PlayerCamera.transform.SetPositionAndRotation(ghostPos + bob, rot);
        }

        void OnDisable() { Unhide(); if (room) room.GhostCam = false; }
    }
}
