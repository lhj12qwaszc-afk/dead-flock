using System.Collections;
using DeadFlock.Net;
using DeadFlock.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DeadFlock.GameRoom
{
    /// <summary>
    /// 게임 방에서 Esc → 일시 메뉴 (계속하기 / 설정 / 나가기).
    /// 온라인 게임이라 게임은 멈추지 않고 계속 진행된다. 나가기는 한 번 더 확인하고, 나가면 탈락 처리된다.
    /// 카드를 확대해 확정/취소를 기다리는 중에는 Esc를 카드 취소에 양보한다.
    /// 설정은 메인 메뉴와 같은 설정 창(프리팹)을 띄운다.
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        [SerializeField] SettingsMenu settingsPrefab;
        [SerializeField] Font font;

        Canvas canvas; GameObject root, mainPanel, confirmPanel;
        SettingsMenu settings;
        Button continueBtn;
        GameRoomController room;
        bool leaving;
        static readonly Color Cream = new Color(0.94f, 0.88f, 0.8f), Panel = new Color(0.07f, 0.065f, 0.06f, 0.96f),
            Btn = new Color(0.2f, 0.17f, 0.15f, 1f), Red = new Color(0.55f, 0.12f, 0.1f, 1f);

        public static bool IsOpen { get; private set; }

        void Start()
        {
            room = FindAnyObjectByType<GameRoomController>();
            if (!font) { var any = FindAnyObjectByType<Text>(); if (any) font = any.font; }
            Build();
            root.SetActive(false);
            IsOpen = false;
        }

        void OnDestroy() { IsOpen = false; }

        void Update()
        {
            if (leaving || Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame) return;
            if (settings && settings.IsOpen) return;            // 설정 창이 열려 있으면 Esc는 설정 창이 닫음
            if (CardTable.EscCancelsCard && !IsOpen) return;    // 카드 확정/취소 중엔 Esc = 카드 취소
            if (confirmPanel.activeSelf) { ShowConfirm(false); return; }
            SetOpen(!IsOpen);
        }

        void SetOpen(bool open)
        {
            IsOpen = open;
            root.SetActive(open);
            ShowConfirm(false);
            if (room) room.LookLocked = open;
            if (open && EventSystem.current) EventSystem.current.SetSelectedGameObject(continueBtn.gameObject);
        }

        void ShowConfirm(bool on)
        {
            confirmPanel.SetActive(on);
            mainPanel.SetActive(!on);
        }

        void OpenSettings()
        {
            if (!settingsPrefab) return;
            if (!settings)
            {
                settings = Instantiate(settingsPrefab, canvas.transform, false);
                settings.gameObject.SetActive(false);
            }
            settings.transform.SetAsLastSibling();
            settings.Open(continueBtn.gameObject);
        }

        IEnumerator Leave()
        {
            leaving = true;
            ShowConfirm(false); mainPanel.SetActive(false);
            var net = GameNet.Instance;
            if (net) net.EndMatch();
            var rs = FindAnyObjectByType<RoomService>();
            if (rs != null && rs.InRoom) { var task = rs.LeaveRoom(); while (!task.IsCompleted) yield return null; }
            IsOpen = false;
            SceneManager.LoadScene("MainMenu");
        }

        // ───────────── 화면 만들기 ─────────────

        void Build()
        {
            var go = new GameObject("PauseMenuUI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            canvas = go.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 500;
            var cs = go.GetComponent<CanvasScaler>(); cs.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; cs.referenceResolution = new Vector2(1920, 1080); cs.matchWidthOrHeight = 0.5f;
            if (!FindAnyObjectByType<EventSystem>())
                new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));

            root = new GameObject("Root", typeof(RectTransform), typeof(Image));
            var rr = (RectTransform)root.transform; rr.SetParent(canvas.transform, false); Stretch(rr);
            root.GetComponent<Image>().color = new Color(0, 0, 0, 0.55f);   // 뒤를 어둡게 + 뒤의 카드·상대 클릭 막기

            mainPanel = MakePanel(rr, "Main", new Vector2(520, 470));
            Label(mainPanel.transform, "일시 메뉴", 46, new Vector2(0, 165));
            Label(mainPanel.transform, "게임은 멈추지 않고 계속 진행됩니다", 24, new Vector2(0, 112), new Color(0.7f, 0.66f, 0.6f));
            continueBtn = MakeButton(mainPanel.transform, "계속하기", new Vector2(0, 30), Btn, () => SetOpen(false));
            MakeButton(mainPanel.transform, "설정", new Vector2(0, -60), Btn, OpenSettings);
            MakeButton(mainPanel.transform, "나가기", new Vector2(0, -150), Red, () => ShowConfirm(true));

            confirmPanel = MakePanel(rr, "Confirm", new Vector2(620, 360));
            Label(confirmPanel.transform, "게임을 나가시겠습니까?", 40, new Vector2(0, 100));
            Label(confirmPanel.transform, "나가면 이번 게임에서 탈락 처리됩니다", 26, new Vector2(0, 40), new Color(0.85f, 0.45f, 0.4f));
            MakeButton(confirmPanel.transform, "나가기", new Vector2(-125, -80), Red, () => StartCoroutine(Leave()), 220);
            MakeButton(confirmPanel.transform, "취소", new Vector2(125, -80), Btn, () => ShowConfirm(false), 220);
            confirmPanel.SetActive(false);
        }

        static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }

        GameObject MakePanel(RectTransform parent, string name, Vector2 size)
        {
            var p = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Outline));
            var r = (RectTransform)p.transform; r.SetParent(parent, false); r.sizeDelta = size;
            p.GetComponent<Image>().color = Panel;
            var o = p.GetComponent<Outline>(); o.effectColor = new Color(0.45f, 0.12f, 0.1f, 0.9f); o.effectDistance = new Vector2(3, -3);
            return p;
        }

        Text Label(Transform parent, string s, int size, Vector2 pos, Color? col = null)
        {
            var g = new GameObject("Text", typeof(RectTransform), typeof(Text));
            var r = (RectTransform)g.transform; r.SetParent(parent, false); r.anchoredPosition = pos; r.sizeDelta = new Vector2(600, 60);
            var t = g.GetComponent<Text>(); t.font = font; t.fontSize = size; t.text = s; t.alignment = TextAnchor.MiddleCenter; t.color = col ?? Cream; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            return t;
        }

        Button MakeButton(Transform parent, string s, Vector2 pos, Color col, UnityEngine.Events.UnityAction onClick, float width = 360)
        {
            var g = new GameObject("Btn_" + s, typeof(RectTransform), typeof(Image), typeof(Button));
            var r = (RectTransform)g.transform; r.SetParent(parent, false); r.anchoredPosition = pos; r.sizeDelta = new Vector2(width, 72);
            var img = g.GetComponent<Image>(); img.color = col;
            var b = g.GetComponent<Button>(); b.targetGraphic = img;
            var cb = b.colors; cb.highlightedColor = new Color(1.35f, 1.3f, 1.25f); cb.selectedColor = new Color(1.25f, 1.2f, 1.15f); cb.pressedColor = new Color(0.8f, 0.8f, 0.8f); b.colors = cb;
            b.onClick.AddListener(onClick);
            Label(g.transform, s, 34, Vector2.zero);
            return b;
        }
    }
}
