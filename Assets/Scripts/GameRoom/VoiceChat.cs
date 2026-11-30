using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using DeadFlock.Net;
using DeadFlock.Settings;
using Unity.Services.Vivox;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DeadFlock.GameRoom
{
    /// <summary>
    /// 게임 방 음성 채팅 (Unity Vivox, 11/30).
    /// - 온라인 게임 방에서만: 들어오면 '살아 있는 사람' 채널에 자동 접속, 탈락하면 '유령' 채널로 옮김 (서로 완전히 따로).
    /// - 마이크는 항상 켜짐, M 키로 내 마이크 끄기/켜기. 오른쪽 위에 마이크 상태 표시.
    /// - 말하는 사람은 왼쪽 아래 참가자 목록에서 이름이 초록색이 됨.
    /// - 받는 소리 크기는 설정의 '음성 채팅' 음량을 따름.
    /// </summary>
    public class VoiceChat : MonoBehaviour
    {
        public static VoiceChat Instance { get; private set; }

        GameRoomController room;
        CardTable table;
        string aliveChannel, deadChannel, current;
        bool ready, dead, busy;
        Text micText;
        readonly Dictionary<VivoxParticipant, Action> speechHandlers = new Dictionary<VivoxParticipant, Action>();

        public static void Create(GameRoomController r, string roomKey)
        {
            if (Instance) return;
            var go = new GameObject("VoiceChat");
            Instance = go.AddComponent<VoiceChat>();
            Instance.room = r;
            // 채널 이름은 영문·숫자만 (방마다 다르게)
            var key = new System.Text.StringBuilder();
            foreach (var ch in roomKey ?? "") if (char.IsLetterOrDigit(ch) && ch < 128) key.Append(ch);
            Instance.aliveChannel = "df" + key + "alive";
            Instance.deadChannel = "df" + key + "dead";
            Instance.Begin();
        }

        async void Begin()
        {
            table = FindAnyObjectByType<CardTable>();
            MakeMicLabel();
            try
            {
                await VivoxService.Instance.InitializeAsync();
                if (!VivoxService.Instance.IsLoggedIn) await VivoxService.Instance.LoginAsync(new LoginOptions());
                VivoxService.Instance.ParticipantAddedToChannel += OnAdded;
                VivoxService.Instance.ParticipantRemovedFromChannel += OnRemoved;
                ApplyVolume();
                ready = true;
                await Switch(dead ? deadChannel : aliveChannel);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Voice] 음성 채팅 연결 실패: " + e.Message);
                if (micText) micText.text = "음성 채팅 연결 실패";
            }
        }

        /// <summary>내가 탈락: 유령 채널로 옮김 (살아 있는 사람과 서로 안 들림).</summary>
        public async void BecomeGhost()
        {
            if (dead) return;
            dead = true;
            if (ready) await Switch(deadChannel);
        }

        async Task Switch(string channel)
        {
            if (busy || current == channel) return;
            busy = true;
            try
            {
                if (current != null) await VivoxService.Instance.LeaveChannelAsync(current);
                ClearSpeaking();
                current = channel;
                await VivoxService.Instance.JoinGroupChannelAsync(channel, ChatCapability.AudioOnly);
                UpdateMicLabel();
            }
            catch (Exception e) { Debug.LogWarning("[Voice] 채널 이동 실패: " + e.Message); }
            finally { busy = false; }
            if (dead && current != deadChannel) await Switch(deadChannel);   // 옮기는 중에 탈락했으면 한 번 더
        }

        void OnAdded(VivoxParticipant p)
        {
            if (p.ChannelName != current || p.IsSelf) return;
            Action h = () => MarkSpeaking(p);
            speechHandlers[p] = h;
            p.ParticipantSpeechDetected += h;
        }

        void OnRemoved(VivoxParticipant p)
        {
            if (speechHandlers.TryGetValue(p, out var h)) { p.ParticipantSpeechDetected -= h; speechHandlers.Remove(p); }
            int seat = SeatOf(p.PlayerId);
            if (seat >= 0 && table) table.SetSpeaking(seat, false);
        }

        void MarkSpeaking(VivoxParticipant p)
        {
            int seat = SeatOf(p.PlayerId);
            if (seat >= 0 && table) table.SetSpeaking(seat, p.SpeechDetected);
        }

        int SeatOf(string playerId)
        {
            if (room == null || string.IsNullOrEmpty(playerId)) return -1;
            for (int i = 0; i < room.Order.Count; i++) if (room.Order[i] == playerId) return i;
            return -1;
        }

        void ClearSpeaking()
        {
            foreach (var kv in speechHandlers) kv.Key.ParticipantSpeechDetected -= kv.Value;
            speechHandlers.Clear();
            if (table && room != null) for (int i = 0; i < room.Order.Count; i++) table.SetSpeaking(i, false);
        }

        // 설정의 '음성 채팅' 음량(0~1) → Vivox 받는 소리 크기(-50~+50, 0 = 기본)
        void ApplyVolume()
        {
            float v = GameSettings.GetVolume(VolumeChannel.Voice) * GameSettings.GetVolume(VolumeChannel.Master);
            int vol = v <= 0.001f ? -50 : Mathf.Clamp(Mathf.RoundToInt(20f * Mathf.Log10(v)), -50, 0);
            VivoxService.Instance.SetOutputDeviceVolume(vol);
        }

        void Update()
        {
            if (!ready) return;
            var kb = Keyboard.current;
            if (kb != null && kb.mKey.wasPressedThisFrame)
            {
                if (VivoxService.Instance.IsInputDeviceMuted) VivoxService.Instance.UnmuteInputDevice();
                else VivoxService.Instance.MuteInputDevice();
                UpdateMicLabel();
            }
            if (Time.frameCount % 30 == 0) ApplyVolume();   // 설정에서 음량을 바꾸면 바로 반영
        }

        void MakeMicLabel()
        {
            var cgo = new GameObject("VoiceHud", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            cgo.transform.SetParent(transform, false);
            var canvas = cgo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 35;
            var sc = cgo.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080);
            micText = new GameObject("Mic", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            micText.transform.SetParent(cgo.transform, false);
            var rt = micText.rectTransform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 1);
            rt.anchoredPosition = new Vector2(-30, -24); rt.sizeDelta = new Vector2(600, 40);
            micText.font = table && table.UiFont ? table.UiFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            micText.fontSize = 24; micText.alignment = TextAnchor.UpperRight; micText.raycastTarget = false;
            micText.color = new Color(0.85f, 0.83f, 0.8f, 0.8f);
            micText.text = "음성 채팅 연결 중…";
        }

        void UpdateMicLabel()
        {
            if (!micText) return;
            bool muted = VivoxService.Instance.IsInputDeviceMuted;
            string who = dead ? "유령끼리" : "생존자끼리";
            micText.text = (muted ? "마이크 꺼짐" : "마이크 켜짐") + $"  ·  {who}  ·  M 키로 켜기/끄기";
            micText.color = muted ? new Color(0.9f, 0.45f, 0.4f, 0.85f) : new Color(0.6f, 0.95f, 0.65f, 0.85f);
        }

        async void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (!ready) return;
            VivoxService.Instance.ParticipantAddedToChannel -= OnAdded;
            VivoxService.Instance.ParticipantRemovedFromChannel -= OnRemoved;
            ClearSpeaking();
            try { if (VivoxService.Instance.IsInputDeviceMuted) VivoxService.Instance.UnmuteInputDevice(); await VivoxService.Instance.LeaveAllChannelsAsync(); } catch (Exception) { }
        }
    }
}
