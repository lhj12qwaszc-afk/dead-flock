using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeadFlock.GameRoom
{
    /// <summary>
    /// 탈락 후 관전 (기획 5번).
    /// - 감시카메라(방 전체) 시점과 살아 있는 사람들의 자리 시점을 ← → 키(또는 A D)로 바꿔 가며 본다.
    /// - 남의 자리 시점일 땐 그 사람 몸을 잠깐 안 보이게 해서 머리에 가리지 않게 한다.
    /// - 다른 사람 처형 CCTV가 나오는 동안은 쉬고, 끝나면 다시 이어서 보여 준다. 보던 사람이 탈락했으면 감시카메라로.
    /// - 오른쪽 클릭 드래그로 둘러보기는 그대로 된다.
    /// </summary>
    public class SpectatorView : MonoBehaviour
    {
        GameRoomController room;
        ExecutionDirector ed;
        Vector3 overviewPos; Quaternion overviewRot;
        int current = -1;                 // -1 = 감시카메라, 그 밖엔 자리 번호
        readonly List<Renderer> hidden = new List<Renderer>();
        Canvas canvas; Text label;
        bool wasCctv;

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
            rt.anchoredPosition = new Vector2(0, 40); rt.sizeDelta = new Vector2(1200, 110);
            var ct = FindAnyObjectByType<CardTable>();
            label.font = ct && ct.UiFont ? ct.UiFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 30; label.alignment = TextAnchor.LowerCenter; label.color = new Color(0.85f, 0.83f, 0.8f, 0.85f);
            label.raycastTarget = false;

            Show(-1);
        }

        List<int> Alive()
        {
            var list = new List<int>();
            for (int i = 0; i < room.SeatCount; i++)
                if (i != room.MySeat && room.BirdAt(i) && !ed.IsDead(i)) list.Add(i);
            return list;
        }

        void Show(int seat)
        {
            Unhide();
            current = seat;
            var ct = FindAnyObjectByType<CardTable>(); if (ct) ct.SetViewSeat(seat);
            if (seat < 0)
            {
                room.Spectate(overviewPos, overviewRot);
                label.text = "관전 중  ·  지금: 감시카메라\n← → 시점 바꾸기   ·   오른쪽 드래그 둘러보기";
                return;
            }
            var s = room.SeatAt(seat);
            var eye = s.position + Vector3.up * 1.3f - s.forward * 0.05f;
            room.Spectate(eye, Quaternion.LookRotation((new Vector3(0, 0.85f, 0) - eye).normalized));
            foreach (var r in room.BirdAt(seat).GetComponentsInChildren<Renderer>())
                if (r.enabled) { r.enabled = false; hidden.Add(r); }
            label.text = $"관전 중  ·  지금: {seat + 1}번 {room.LabelOf(seat)} 시점\n← → 시점 바꾸기   ·   오른쪽 드래그 둘러보기";
        }

        void Unhide()
        {
            foreach (var r in hidden) if (r) r.enabled = true;
            hidden.Clear();
        }

        void Step(int dir)
        {
            var views = Alive(); views.Insert(0, -1);
            int k = Mathf.Max(0, views.IndexOf(current));
            Show(views[(k + dir + views.Count) % views.Count]);
        }

        void Update()
        {
            bool cctv = ed.Cctv && ed.Cctv.Active;
            if (cctv)
            {
                // 처형 화면 동안: 숨겼던 몸을 돌려놓고 안내 글자도 숨김
                if (!wasCctv) { Unhide(); canvas.enabled = false; }
                wasCctv = true; return;
            }
            if (wasCctv)
            {
                wasCctv = false; canvas.enabled = true;
                Show(current >= 0 && !ed.IsDead(current) ? current : -1);
            }
            if (room.LookLocked) return;   // 일시 메뉴 등

            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) Step(1);
            else if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) Step(-1);
        }

        void OnDisable() => Unhide();
    }
}
