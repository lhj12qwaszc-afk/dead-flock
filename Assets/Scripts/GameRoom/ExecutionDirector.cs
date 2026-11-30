using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DeadFlock.Cards;
using DeadFlock.Characters;
using DeadFlock.Lobby;
using UnityEngine;

namespace DeadFlock.GameRoom
{
    /// <summary>
    /// 탈락·처형 연출 (기획 6번, 105~107번, 129~137번). 잔혹한 장면은 직접 보여 주지 않는 간접 공포:
    /// 조명이 꺼지고, 의자에서 기계 소리가 나고, 불이 들어오면 의자가 비어 있다.
    ///
    /// - 일반 위험 카드 (3초): 철컥 → 조명이 깜빡이다 꺼짐 → 어둠 속 전기 소리 → 불이 켜지면 빈 의자, 벨트는 풀려 있음
    /// - 희귀 위험 카드 (5초): 기계 갈리는 소리가 커지고 붉은 경고등이 뜀 → 암전 → 쾅 → 빈 의자에 희미한 붉은 빛이 남음
    /// - 특수 카드 (8초): 일반 조명 소등, 붉은 경고등 천천히 점멸, 피해자 의자만 차가운 흰색 집중 조명
    ///                    → 의자가 비면 집중 조명부터 꺼지고 일반 조명이 서서히 복구, 다 켜지면 경고등도 꺼짐
    /// - 탈락자 본인: 1인칭으로 화면이 흔들리다 암전 → 감시카메라 위치에서 관전
    /// </summary>
    public class ExecutionDirector : MonoBehaviour
    {
        [SerializeField] GameRoomController room;
        [SerializeField] Transform spectatorPoint;   // 관전 카메라 위치 (CCTV)
        [SerializeField] Material blood;              // 희귀 위험 카드 핏자국
        [SerializeField] Material fireMat, smokeMat;  // 일반 처형(새 구이) 불길·연기 입자 (AgentScripts/MakeFireFx.cs가 연결)
        [SerializeField] GameObject roastChicken;     // 일반 처형 끝에 새 대신 의자 위에 놓이는 통닭 (없으면 새가 노릇하게 구워진 채 남음)
        [SerializeField] float chickenSeatHeight = 0.5f;   // 의자 앉는 판 높이

        readonly List<Light> roomLights = new List<Light>();
        readonly List<float> baseIntensity = new List<float>();
        Color baseAmbient;
        CeilingLampFlicker flicker;
        WarningLight warn;
        Light warnLamp;
        AudioSource sfx;
        AudioClip thud, buzz, grind, crash, hiss, hum, drag, whoosh, sizzle;
        float roomLevel = 1f;
        CctvView cctv;
        public CctvView Cctv => cctv;
        readonly HashSet<int> dead = new HashSet<int>();
        public bool IsDead(int seat) => dead.Contains(seat);
        SpectatorView spectator;
        public SpectatorView Spectator => spectator;

        public float RoomLevel => roomLevel;

        void Start()
        {
            if (!room) room = FindAnyObjectByType<GameRoomController>();
            warn = FindAnyObjectByType<WarningLight>();
            warnLamp = warn ? warn.GetComponentInChildren<Light>(true) : null;
            flicker = FindAnyObjectByType<CeilingLampFlicker>();
            foreach (var l in FindObjectsByType<Light>())
            {
                if (l == warnLamp || l.transform.IsChildOf(transform)) continue;
                roomLights.Add(l); baseIntensity.Add(l.intensity);
            }
            baseAmbient = RenderSettings.ambientLight;

            sfx = gameObject.AddComponent<AudioSource>();
            sfx.spatialBlend = 0f; sfx.outputAudioMixerGroup = room ? room.SfxGroup : null;
            cctv = new GameObject("Cctv").AddComponent<CctvView>(); cctv.transform.SetParent(transform, false); cctv.Init(room);
            thud = Synth.Thud(); buzz = Synth.Buzz(); grind = Synth.Grind(); crash = Synth.Crash(); hiss = Synth.Hiss(); hum = Synth.Hum(); drag = Synth.Drag(); whoosh = Synth.Whoosh(); sizzle = Synth.Sizzle();
        }

#if UNITY_EDITOR
        // 에디터 시험용 키: F1 일반 / F2 희귀 / F3 특수 (다른 플레이어 한 명), F4 내가 탈락
        bool testing;
        void Update()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null || testing || room == null || !room.Seated) return;
            CardKind? kind = kb.f1Key.wasPressedThisFrame ? CardKind.Danger : kb.f2Key.wasPressedThisFrame ? CardKind.RareDanger
                           : kb.f3Key.wasPressedThisFrame ? CardKind.Special : (CardKind?)null;
            if (kb.f4Key.wasPressedThisFrame) { StartCoroutine(Test(room.MySeat, CardKind.Danger, true)); return; }
            if (kind == null) return;
            var alive = Enumerable.Range(0, room.Order.Count).Where(i => i != room.MySeat && room.BirdAt(i) && !dead.Contains(i)).ToList();
            if (alive.Count == 0) return;
            StartCoroutine(Test(alive[Random.Range(0, alive.Count)], kind, false));
        }
        IEnumerator Test(int seat, CardKind? kind, bool me) { testing = true; yield return Execute(seat, kind, me); testing = false; }
#endif

        // ───────────── 방 전체 밝기 ─────────────

        void SetRoom(float k)
        {
            roomLevel = k;
            if (flicker) flicker.enabled = k >= 0.999f;
            for (int i = 0; i < roomLights.Count; i++) if (roomLights[i]) roomLights[i].intensity = baseIntensity[i] * k;
            RenderSettings.ambientLight = baseAmbient * Mathf.Lerp(0.15f, 1f, k);
            // 글씨(카드 글자, 번호표)는 빛을 받지 않아서 어둠 속에서 떠 보이므로 같이 어둡게
            foreach (var tm in FindObjectsByType<TextMesh>()) { var c = tm.color; c.a = k; tm.color = c; }
        }

        IEnumerator FadeRoom(float to, float time)
        {
            float from = roomLevel;
            for (float t = 0; t < time; t += Time.deltaTime) { SetRoom(Mathf.Lerp(from, to, t / time)); yield return null; }
            SetRoom(to);
        }

        IEnumerator FlickerOff(int times)
        {
            for (int i = 0; i < times; i++)
            {
                SetRoom(0.05f); yield return new WaitForSeconds(Random.Range(0.04f, 0.09f));
                SetRoom(Random.Range(0.6f, 1f)); yield return new WaitForSeconds(Random.Range(0.05f, 0.12f));
            }
            SetRoom(0f);
        }

        // ───────────── 특수 카드: 도전 시작 / 성공 ─────────────

        /// <summary>특수 카드 발동: 조명이 꺼진다 (기획 107번).</summary>
        public IEnumerator SpecialDarken()
        {
            sfx.PlayOneShot(thud, 0.6f);
            yield return FlickerOff(2);
            SetRoom(0.12f);
        }

        /// <summary>도전 성공: 조명이 두세 번 깜빡인 뒤 켜진다 (기획 131번).</summary>
        public IEnumerator SpecialSurvive()
        {
            int n = Random.Range(2, 4);
            for (int i = 0; i < n; i++)
            {
                SetRoom(0.9f); yield return new WaitForSeconds(0.08f);
                SetRoom(0.1f); yield return new WaitForSeconds(Random.Range(0.12f, 0.25f));
            }
            SetRoom(1f);
        }

        // ───────────── 탈락 ─────────────

        public IEnumerator Execute(int victim, CardKind? card, bool victimIsMe)
        {
            var seat = room.SeatAt(victim);
            var bird = room.BirdAt(victim);
            dead.Add(victim);
            if (victimIsMe) StartCoroutine(FirstPerson(card == CardKind.Special ? 7f : card == CardKind.RareDanger ? 4f : 3.8f));
            if (victimIsMe && VoiceChat.Instance) VoiceChat.Instance.BecomeGhost();   // 음성 채팅: 유령끼리만 들리는 채널로
            if (bird)   // 숨 쉬기·고개 기울이기 멈춤
            {
                var idle = bird.GetComponent<PlaceholderIdle>(); if (idle) idle.enabled = false;
                var idle2 = bird.GetComponent<BirdIdle>(); if (idle2) idle2.enabled = false;
            }

            // 생존자(와 이미 탈락해 관전 중인 사람)는 모두 같은 CCTV 화면으로 피해자를 지켜본다. 피해자 본인은 1인칭.
            bool watch = !victimIsMe;
            if (watch) yield return cctv.Begin(seat, victim + 1);

            switch (card)
            {
                case CardKind.Special: yield return Special(seat, bird); break;
                case CardKind.RareDanger: yield return Rare(seat, bird); break;
                default: yield return Normal(seat, bird); break;
            }
            if (watch) { yield return new WaitForSeconds(1.2f); yield return cctv.End(); }   // 남은 모습을 잠깐 더 보여 준 뒤 자리로

            if (victimIsMe)
            {
                // 관전: 감시카메라 시점에서 시작, ← → 로 살아 있는 사람 자리 시점과 바꿔 가며 보기 (기획 5번)
                var p = spectatorPoint ? spectatorPoint.position : new Vector3(3.0f, 2.8f, 3.0f);
                if (!spectator)
                {
                    spectator = new GameObject("Spectator").AddComponent<SpectatorView>();
                    spectator.transform.SetParent(transform, false);
                    spectator.Init(room, this, p, Quaternion.LookRotation(new Vector3(0, 0.8f, 0) - p));
                }
                var fade = FindAnyObjectByType<ScreenFade>(); if (fade) fade.FadeIn(1.2f);
            }
        }

        // ── 몸 움직임 (임시 캐릭터: Torso / HeadPivot) ──

        static readonly Vector3 Hip = new Vector3(0, 0.66f, -0.08f);   // 몸이 꺾이는 허리 위치 (캐릭터 기준)

        class Body
        {
            public Transform root, torso, head;
            public Vector3 torsoPos; public Quaternion torsoRot, headRot;
            bool bones;   // 진짜 캐릭터: 사람형 뼈(척추·머리)를 캐릭터 기준 축으로 돌린다
            public Body(GameObject bird)
            {
                root = bird.transform;
                var anim = bird.GetComponentInChildren<Animator>();
                if (anim && anim.isHuman)
                {
                    bones = true;
                    torso = anim.GetBoneTransform(HumanBodyBones.Spine);
                    head = anim.GetBoneTransform(HumanBodyBones.Head);
                }
                else { torso = root.Find("Torso"); head = torso ? torso.Find("HeadPivot") : null; }
                if (torso) { torsoPos = torso.localPosition; torsoRot = torso.localRotation; }
                if (head) headRot = head.localRotation;
            }
            // 허리를 축으로 상체를 숙이고(fwd) 옆으로 기울이고(side), 고개를 꺾는다
            public void Pose(float fwd, float side, Vector3 headEuler, Vector3 jitter = default)
            {
                if (!torso) return;
                if (bones)
                {
                    torso.localRotation = torsoRot;
                    torso.rotation = Quaternion.AngleAxis(fwd, root.right) * Quaternion.AngleAxis(-side, root.forward) * torso.rotation;
                    torso.localPosition = torsoPos + torso.parent.InverseTransformVector(jitter);
                    if (head)
                    {
                        head.localRotation = headRot;
                        var r = root.rotation;
                        head.rotation = r * Quaternion.Euler(headEuler) * Quaternion.Inverse(r) * head.rotation;
                    }
                    return;
                }
                var q = Quaternion.Euler(fwd, 0, -side);
                torso.localRotation = q * torsoRot;
                torso.localPosition = Hip + q * (torsoPos - Hip) + jitter;
                if (head) head.localRotation = headRot * Quaternion.Euler(headEuler);
            }
        }

        // 축 늘어지기: 힘이 빠지듯 빠르게 떨어지고 살짝 튕긴 뒤 멈춤
        IEnumerator Slump(Body b, float fwd, float side, Vector3 headEuler, float time, float fromFwd = 0, float fromSide = 0, Vector3 fromHead = default)
        {
            for (float t = 0; t < time; t += Time.deltaTime)
            {
                float k = t / time;
                float e = k < 0.75f ? (k / 0.75f) * (k / 0.75f) : 1f + Mathf.Sin((k - 0.75f) / 0.25f * Mathf.PI) * 0.07f;
                b.Pose(Mathf.LerpUnclamped(fromFwd, fwd, e), Mathf.LerpUnclamped(fromSide, side, e), Vector3.LerpUnclamped(fromHead, headEuler, e));
                yield return null;
            }
            b.Pose(fwd, side, headEuler);
        }

        // 눈 감김 (임시 캐릭터의 눈 구슬을 납작하게)
        static void CloseEyes(GameObject bird)
        {
            foreach (var t in bird.GetComponentsInChildren<Transform>())
            {
                if (t.name == "Pupil") t.gameObject.SetActive(false);
                else if (t.name == "Eye") { var s = t.localScale; t.localScale = new Vector3(s.x, s.y * 0.18f, s.z); }
            }
        }

        // 일반 위험 카드·선택 거부 (약 4.5초, 11/30 '새 구이'로 바꿈):
        // 철컥 → 방이 어두워지고 의자 밑에서 불길이 화르륵 솟음 → 지글지글 소리, 탄 깃털이 흩날리고 몸부림치며 점점 검게 그을림
        // → 불이 잦아들면 연기 속에 검게 그을린 몸이 고개를 떨군 채 늘어져 있음
        IEnumerator Normal(Transform seat, GameObject bird)
        {
            var b = bird ? new Body(bird) : null;
            sfx.PlayOneShot(thud, 1f);
            yield return new WaitForSeconds(0.25f);
            yield return FadeRoom(0.35f, 0.35f);

            var basePos = seat.position + Vector3.up * 0.1f;
            var glow = MakePoint(basePos + Vector3.up * 0.5f + seat.forward * 0.15f, new Color(1f, 0.45f, 0.12f), 3.2f);
            var fire = MakeFx("Flames", basePos, fireMat, fireColor: true);
            var embers = MakeFx("Feathers", basePos + Vector3.up * 0.5f, smokeMat, feathers: true);
            var smoke = MakeFx("Smoke", basePos + Vector3.up * 0.9f, smokeMat);
            var bodyFire = MakeBodyFire(bird);   // 몸 전체에서 솟는 불꽃 (11/30)
            sfx.PlayOneShot(whoosh, 1f);
            var loop = gameObject.AddComponent<AudioSource>();
            loop.clip = sizzle; loop.loop = true; loop.spatialBlend = 0f; loop.volume = 0f; loop.outputAudioMixerGroup = sfx.outputAudioMixerGroup; loop.Play();

            const float burn = 2.6f;
            for (float t = 0; t < burn; t += Time.deltaTime)
            {
                float k = t / burn;
                float up = Mathf.Clamp01(t / 0.35f);                         // 처음 0.35초 동안 확 타오름
                SetRate(fire, 160f * up); SetRate(embers, 18f * up); SetRate(smoke, 10f * k);
                float spread = Mathf.Clamp01((t - 0.2f) / 0.6f);              // 의자 밑에서 붙은 불이 0.6초 만에 온몸으로 번짐
                foreach (var bf in bodyFire) SetRate(bf.ps, bf.rate * spread);
                glow.intensity = (2.2f + Mathf.PerlinNoise(t * 9f, 0.3f) * 1.6f) * up;
                loop.volume = 0.8f * up;
                Char(bird, k * 0.8f);   // 11/30: 치킨 통구이처럼 노릇하게
                // 몸부림: 벨트에 묶인 채 점점 심하게 → 끝으로 갈수록 힘이 빠짐
                float thrash = Mathf.Sin(k * Mathf.PI) * (k < 0.75f ? 1f : (1f - k) * 4f);
                if (b != null) b.Pose(Mathf.Sin(t * 19f) * 7f * thrash + Mathf.Lerp(0f, 14f, k), Mathf.Sin(t * 14f) * 8f * thrash,
                                      new Vector3(Mathf.Sin(t * 23f) * 16f * thrash - 15f * thrash + 20f * k, 0, Mathf.Sin(t * 11f) * 18f * thrash),
                                      Random.insideUnitSphere * 0.012f * thrash);
                yield return null;
            }

            // 통닭 모델이 연결돼 있으면: 연기가 확 덮였다 걷히면 새 대신 의자 위에 통닭 (11/30 "죽으면 통닭이 된다")
            GameObject chicken = null;
            if (roastChicken && bird)
            {
                smoke.Emit(45);
                sfx.PlayOneShot(whoosh, 0.6f);
                yield return new WaitForSeconds(0.25f);
                foreach (var bf in bodyFire) if (bf.ps) Destroy(bf.ps.gameObject);
                bodyFire.Clear();
                bird.SetActive(false);
                chicken = SpawnChicken(seat);
            }
            // 불이 잦아듦 → 연기만 남음
            else
            {
                if (b != null) StartCoroutine(Slump(b, 26f, 7f, new Vector3(55f, 0, 15f), 0.5f, 14f, 0f, new Vector3(20f, 0, 0)));
                if (bird) CloseEyes(bird);
            }
            for (float t = 0; t < 0.8f; t += Time.deltaTime)
            {
                float k = t / 0.8f;
                SetRate(fire, 160f * (1 - k)); SetRate(embers, 0f); SetRate(smoke, Mathf.Lerp(10f, 22f, k));
                foreach (var bf in bodyFire) SetRate(bf.ps, bf.rate * (1 - k));
                glow.intensity = Mathf.Lerp(3f, 0.25f, k);
                loop.volume = 0.8f * (1 - k);
                if (!chicken) Char(bird, Mathf.Lerp(0.8f, 0.92f, k));
                yield return null;
            }
            if (chicken) StartCoroutine(Steam(chicken.transform.position + Vector3.up * 0.2f, 6f));
            loop.Stop(); Destroy(loop);
            sfx.PlayOneShot(hiss, 0.5f);
            SetRate(fire, 0f);
            StartCoroutine(FadeOutFx(glow, smoke, 4f));
            Destroy(fire.gameObject, 2f); Destroy(embers.gameObject, 3f);
            foreach (var bf in bodyFire) { SetRate(bf.ps, 0f); if (bf.ps) Destroy(bf.ps.gameObject, 1.5f); }
            yield return FadeRoom(1f, 0.9f);
        }

        // 몸을 검게 그을림 (k: 0 = 원래 색, 1 = 숯처럼 검게). 가슴 번호 글자는 건드리지 않음.
        readonly Dictionary<Renderer, Color[]> charBase = new Dictionary<Renderer, Color[]>();
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), SmoothId = Shader.PropertyToID("_Smoothness");
        void Char(GameObject bird, float k)
        {
            if (!bird) return;
            var burnt = new Color(0.66f, 0.34f, 0.11f);   // 통닭처럼 노릇한 황금 갈색 (11/30)
            foreach (var r in bird.GetComponentsInChildren<Renderer>())
            {
                if (r.GetComponent<TextMesh>() || r is ParticleSystemRenderer) continue;
                var mats = r.sharedMaterials;
                if (!charBase.TryGetValue(r, out var baseCols))
                {
                    baseCols = new Color[mats.Length];
                    for (int i = 0; i < mats.Length; i++) baseCols[i] = mats[i] && mats[i].HasProperty(BaseColorId) ? mats[i].GetColor(BaseColorId) : Color.white;
                    charBase[r] = baseCols;
                }
                for (int i = 0; i < mats.Length; i++)
                {
                    var mpb = new MaterialPropertyBlock();
                    r.GetPropertyBlock(mpb, i);
                    var c = Color.Lerp(baseCols[i], burnt, k); c.a = baseCols[i].a;
                    mpb.SetColor(BaseColorId, c);
                    if (mats[i] && mats[i].HasProperty(SmoothId)) mpb.SetFloat(SmoothId, Mathf.Lerp(mats[i].GetFloat(SmoothId), 0.72f, k));   // 기름기 도는 윤기
                    r.SetPropertyBlock(mpb, i);
                }
            }
        }

        // 불길·탄 깃털·연기 입자 (재질은 GameRoom 장면에 연결된 fireMat / smokeMat)
        ParticleSystem MakeFx(string name, Vector3 pos, Material mat, bool fireColor = false, bool feathers = false)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, true); go.transform.position = pos;
            go.transform.rotation = Quaternion.LookRotation(Vector3.up);   // 입자는 위로
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 600; main.playOnAwake = false;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box;
            var col = ps.colorOverLifetime; col.enabled = true;
            var size = ps.sizeOverLifetime; size.enabled = true;
            var em = ps.emission; em.rateOverTime = 0f;
            if (fireColor)
            {
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.9f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.38f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                shape.scale = new Vector3(0.55f, 0.55f, 0.05f);
                col.color = new Gradient
                {
                    colorKeys = new[] { new GradientColorKey(new Color(1f, 0.85f, 0.4f), 0f), new GradientColorKey(new Color(1f, 0.4f, 0.08f), 0.45f), new GradientColorKey(new Color(0.5f, 0.06f, 0.02f), 1f) },
                    alphaKeys = new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.7f, 0.6f), new GradientAlphaKey(0f, 1f) }
                };
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));
                var noise = ps.noise; noise.enabled = true; noise.strength = 0.6f; noise.frequency = 1.5f;
            }
            else if (feathers)
            {
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.6f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.06f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.gravityModifier = 0.05f;
                main.startColor = new Color(0.12f, 0.1f, 0.09f);
                shape.scale = new Vector3(0.45f, 0.45f, 0.4f);
                col.color = new Gradient
                {
                    colorKeys = new[] { new GradientColorKey(new Color(1f, 0.55f, 0.2f), 0f), new GradientColorKey(Color.white, 0.25f), new GradientColorKey(Color.white, 1f) },
                    alphaKeys = new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) }
                };
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.7f));
                var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-4f, 4f);
                var noise = ps.noise; noise.enabled = true; noise.strength = 0.8f; noise.frequency = 0.8f;
            }
            else
            {
                main.startLifetime = new ParticleSystem.MinMaxCurve(2f, 3.2f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startColor = new Color(0.22f, 0.21f, 0.2f);
                shape.scale = new Vector3(0.45f, 0.45f, 0.2f);
                col.color = new Gradient
                {
                    colorKeys = new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                    alphaKeys = new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.55f, 0.2f), new GradientAlphaKey(0f, 1f) }
                };
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.8f, 1f, 2.4f));
                var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
            }
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = mat; pr.renderMode = ParticleSystemRenderMode.Billboard;
            pr.sortingFudge = fireColor ? 0f : 1f;
            ps.Play();
            return ps;
        }

        static void SetRate(ParticleSystem ps, float r) { if (!ps) return; var em = ps.emission; em.rateOverTime = r; }

        // 새의 몸(옷·머리·신발) 표면 곳곳에서 불꽃이 솟아오르게: 몸 부위마다 불꽃 입자를 하나씩, 크기에 맞춰 양을 정함
        List<(ParticleSystem ps, float rate)> MakeBodyFire(GameObject bird)
        {
            var list = new List<(ParticleSystem, float)>();
            if (!bird || !fireMat) return list;
            foreach (var smr in bird.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!smr.enabled || !smr.sharedMesh) continue;
                var ps = MakeFx("BodyFire", smr.bounds.center, fireMat, fireColor: true);
                ps.transform.rotation = Quaternion.identity;
                var main = ps.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.65f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.25f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.2f);
                var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.SkinnedMeshRenderer; shape.skinnedMeshRenderer = smr;
                shape.meshShapeType = ParticleSystemMeshShapeType.Triangle; shape.normalOffset = 0.01f;
                var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f); vel.y = new ParticleSystem.MinMaxCurve(0.6f, 1.2f); vel.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);   // 불꽃은 위로
                float rate = Mathf.Clamp(smr.bounds.size.magnitude * 140f, 25f, 160f);
                list.Add((ps, rate));
            }
            return list;
        }

        // 의자 위에 통닭을 놓는다: 모델 크기와 상관없이 폭 0.55m 로 맞추고, 앉는 판 위(바닥에서 약 0.5m)에 얹음
        GameObject SpawnChicken(Transform seat)
        {
            var c = Instantiate(roastChicken);
            c.name = "RoastChicken";
            c.transform.rotation = Quaternion.LookRotation(seat.forward);
            c.transform.localScale = Vector3.one;
            var rs = c.GetComponentsInChildren<Renderer>();
            if (rs.Length > 0)
            {
                var bb = rs[0].bounds; foreach (var r in rs) bb.Encapsulate(r.bounds);
                float s = 0.55f / Mathf.Max(0.001f, Mathf.Max(bb.size.x, bb.size.z));
                c.transform.localScale = Vector3.one * s;
                bb = rs[0].bounds; foreach (var r in rs) bb.Encapsulate(r.bounds);
                var seatTop = seat.position + Vector3.up * chickenSeatHeight;
                c.transform.position += seatTop - new Vector3(bb.center.x, bb.min.y, bb.center.z);
            }
            c.transform.SetParent(seat, true);
            return c;
        }

        // 갓 구운 통닭에서 피어오르는 김
        IEnumerator Steam(Vector3 pos, float time)
        {
            var ps = MakeFx("Steam", pos, smokeMat);
            var main = ps.main; main.startColor = new Color(0.85f, 0.85f, 0.82f); main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.25f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
            var sh = ps.shape; sh.scale = new Vector3(0.3f, 0.3f, 0.05f);
            for (float t = 0; t < time; t += Time.deltaTime) { SetRate(ps, 8f * (1f - t / time)); yield return null; }
            SetRate(ps, 0f);
            Destroy(ps.gameObject, 3.5f);
        }

        IEnumerator FadeOutFx(Light glow, ParticleSystem smoke, float time)
        {
            float g0 = glow ? glow.intensity : 0f;
            for (float t = 0; t < time; t += Time.deltaTime)
            {
                float k = t / time;
                if (glow) glow.intensity = g0 * (1 - k);
                SetRate(smoke, 22f * (1 - k));
                yield return null;
            }
            if (glow) Destroy(glow.gameObject);
            if (smoke) Destroy(smoke.gameObject, 3.5f);
        }

        // (예전 일반 처형: 전기 경련 3초 — 11/30 '새 구이'로 바꾸면서 쓰지 않음)
        IEnumerator NormalElectric(Transform seat, GameObject bird)
        {
            var b = bird ? new Body(bird) : null;
            sfx.PlayOneShot(thud, 1f);
            yield return new WaitForSeconds(0.25f);
            yield return FlickerOff(3);
            sfx.PlayOneShot(buzz, 0.8f);
            var spark = MakePoint(seat.position + Vector3.up * 1.3f + seat.forward * 0.45f, new Color(0.7f, 0.85f, 1f), 2.2f);
            for (float t = 0; t < 1.3f; t += Time.deltaTime)
            {
                bool flash = Random.value < 0.4f;
                spark.intensity = flash ? Random.Range(1.2f, 3.5f) : 0f;
                float k = t / 1.3f;
                // 경련: 등이 젖혀졌다 앞으로 꺾이며 점점 힘이 빠짐
                if (b != null) b.Pose(Mathf.Lerp(-6f, 18f, k), Random.Range(-4f, 4f), new Vector3(Mathf.Lerp(-20f, 30f, k) + Random.Range(-8f, 8f), 0, Random.Range(-10f, 10f)), Random.insideUnitSphere * 0.01f * (1 - k));
                yield return null;
            }
            Destroy(spark.gameObject);
            if (b != null) { b.Pose(24f, 6f, new Vector3(52f, 0, 14f)); CloseEyes(bird); }
            yield return FadeRoom(1f, 0.9f);
        }

        // 희귀 위험 카드 (5초): 기계 소리와 붉은 빛 속에서 점점 심하게 떨림 → 암전, 쾅 → 불이 켜지면 옆으로 쓰러져 있고 의자 밑에 핏자국이 번짐
        IEnumerator Rare(Transform seat, GameObject bird)
        {
            var b = bird ? new Body(bird) : null;
            sfx.PlayOneShot(grind, 0.9f);
            var redSeat = MakePoint(seat.position + Vector3.up * 0.6f + seat.forward * 0.3f, new Color(1f, 0.08f, 0.04f), 2.4f);
            for (float t = 0; t < 2.2f; t += Time.deltaTime)
            {
                float k = t / 2.2f;
                float pulse = Mathf.Repeat(t * Mathf.Lerp(1.5f, 6f, k), 1f) < 0.5f ? 1f : 0.15f;
                redSeat.intensity = pulse * Mathf.Lerp(1f, 3.5f, k);
                if (warn) warn.SetManual(pulse);
                SetRoom(Mathf.Lerp(1f, 0.45f, k) * (Random.value < 0.04f ? 0.2f : 1f));
                // 몸부림: 벨트에 묶인 채 점점 심하게 흔들림
                if (b != null) b.Pose(Mathf.Sin(t * 23f) * 6f * k, Mathf.Sin(t * 17f) * 9f * k, new Vector3(Mathf.Sin(t * 29f) * 18f * k - 10f * k, 0, Mathf.Sin(t * 13f) * 20f * k), Random.insideUnitSphere * 0.015f * k);
                yield return null;
            }
            SetRoom(0f); redSeat.intensity = 0f; if (warn) warn.SetManual(0f);
            sfx.PlayOneShot(crash, 1f);
            if (b != null) { b.Pose(14f, 22f, new Vector3(25f, 0, 62f)); CloseEyes(bird); }
            yield return new WaitForSeconds(0.4f);
            sfx.PlayOneShot(hiss, 0.7f);
            var pool = MakeBloodPool(seat);
            yield return new WaitForSeconds(0.9f);
            // 불이 서서히 들어오는 동안 핏자국이 번지고, 의자에는 희미한 붉은 빛이 남는다
            redSeat.range = 1.4f;
            for (float t = 0; t < 1.5f; t += Time.deltaTime)
            {
                float k = t / 1.5f;
                SetRoom(k); redSeat.intensity = Mathf.Lerp(0f, 0.6f, k);
                if (pool) pool.localScale = Vector3.one * Mathf.Lerp(0.2f, 0.75f, Mathf.Sqrt(k));
                yield return null;
            }
            SetRoom(1f);
            if (pool) StartCoroutine(Grow(pool, 0.75f, 0.95f, 4f));
        }

        // 특수 카드 (8초): 흰 집중 조명 아래 떨다가 고개가 뒤로 꺾이며 축 늘어짐
        //                 → 조명이 끊길 때마다 몸이 의자 뒤 어둠 속으로 조금씩 끌려가 사라지고 빈 의자만 남음 (기획 135번)
        IEnumerator Special(Transform seat, GameObject bird)
        {
            var b = bird ? new Body(bird) : null;
            if (roomLevel > 0.2f) yield return FlickerOff(2);
            SetRoom(0f);
            sfx.PlayOneShot(thud, 0.9f);
            var spot = MakeSpot(seat.position + Vector3.up * 3.0f, seat.position + Vector3.up * 0.7f);
            var humSrc = gameObject.AddComponent<AudioSource>();
            humSrc.clip = hum; humSrc.loop = true; humSrc.volume = 0.5f; humSrc.outputAudioMixerGroup = sfx.outputAudioMixerGroup; humSrc.Play();

            float tWarn = 0f;
            void Warn(float dt) { tWarn += dt; if (warn) warn.SetManual(Mathf.Repeat(tWarn, 1.6f) < 0.8f ? 1f : 0f); }   // 천천히 점멸

            // 0~3.6초: 고개를 들어 조명을 올려다보며 점점 심하게 떤다
            for (float t = 0; t < 3.6f; t += Time.deltaTime)
            {
                Warn(Time.deltaTime);
                float k = t / 3.6f;
                if (b != null) b.Pose(-4f * k, 0, new Vector3(-22f * k + Random.Range(-3f, 3f) * k, Random.Range(-4f, 4f) * k, 0), Random.insideUnitSphere * Mathf.Lerp(0.002f, 0.014f, k));
                yield return null;
            }
            // 3.6초: 큰 소리와 함께 고개가 뒤로 꺾이고, 축 늘어진다
            sfx.PlayOneShot(crash, 0.9f);
            spot.intensity = 14f;
            if (b != null) yield return Slump(b, 10f, 4f, new Vector3(-48f, 0, 10f), 0.35f, -4f, 0, new Vector3(-22f, 0, 0));
            for (float t = 0; t < 1.0f; t += Time.deltaTime) { Warn(Time.deltaTime); spot.intensity = Mathf.Lerp(14f, 9f, t); yield return null; }
            if (b != null) CloseEyes(bird);

            // 5~6.3초: 조명이 끊길 때마다 몸이 의자 뒤로 끌려 내려간다
            sfx.PlayOneShot(drag, 0.9f);
            Vector3 home = bird ? bird.transform.localPosition : Vector3.zero;
            for (int i = 1; i <= 5; i++)
            {
                spot.enabled = false; Warn(0.1f); yield return new WaitForSeconds(0.1f);
                if (bird)
                {
                    float k = i / 5f;
                    bird.transform.localPosition = home + new Vector3(0, -0.55f * k * k, -0.6f * k);
                    if (b != null) b.Pose(10f - 30f * k, 4f, new Vector3(-48f, 0, 10f));
                    if (i == 5) bird.SetActive(false);
                }
                spot.enabled = true; Warn(0.16f); yield return new WaitForSeconds(0.16f);
            }
            // 6.3~8초: 빈 의자만 비춤
            for (float t = 0; t < 1.7f; t += Time.deltaTime) { Warn(Time.deltaTime); humSrc.volume = Mathf.Lerp(0.5f, 0.15f, t / 1.7f); yield return null; }

            // 복구: 집중 조명부터 꺼지고 일반 조명이 서서히, 다 켜지면 경고등 꺼짐 (기획 135·136번)
            Destroy(spot.gameObject);
            for (float t = 0; t < 2f; t += Time.deltaTime) { Warn(Time.deltaTime); SetRoom(t / 2f); humSrc.volume = Mathf.Lerp(0.15f, 0f, t / 2f); yield return null; }
            SetRoom(1f);
            if (warn) warn.SetManual(0f);
            Destroy(humSrc);
        }

        Transform MakeBloodPool(Transform seat)
        {
            if (!blood) return null;
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = "BloodPool";
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(transform, true);
            q.transform.position = seat.position + seat.forward * 0.15f + Vector3.up * 0.004f;
            q.transform.rotation = Quaternion.Euler(90, Random.Range(0f, 360f), 0);
            q.transform.localScale = Vector3.one * 0.2f;
            q.GetComponent<Renderer>().sharedMaterial = blood;
            return q.transform;
        }

        IEnumerator Grow(Transform t, float from, float to, float time)
        {
            for (float x = 0; x < time && t; x += Time.deltaTime) { t.localScale = Vector3.one * Mathf.Lerp(from, to, x / time); yield return null; }
        }

        // 1인칭 탈락자: 화면이 점점 흔들리다 암전
        IEnumerator FirstPerson(float time)
        {
            var cam = room.PlayerCamera.transform;
            var p0 = cam.position;
            var fade = FindAnyObjectByType<ScreenFade>();
            bool faded = false;
            for (float t = 0; t < time; t += Time.deltaTime)
            {
                float k = t / time;
                cam.position = p0 + Random.insideUnitSphere * Mathf.Lerp(0.002f, 0.02f, k);
                if (!faded && k > 0.8f && fade) { fade.FadeOut(time * 0.2f); faded = true; }
                yield return null;
            }
            cam.position = p0;
        }

        Light MakePoint(Vector3 pos, Color c, float range)
        {
            var l = new GameObject("ExecLight").AddComponent<Light>();
            l.transform.SetParent(transform, true); l.transform.position = pos;
            l.type = LightType.Point; l.color = c; l.range = range; l.intensity = 0f; l.shadows = LightShadows.None;
            return l;
        }

        Light MakeSpot(Vector3 from, Vector3 to)
        {
            var l = new GameObject("ExecSpot").AddComponent<Light>();
            l.transform.SetParent(transform, true);
            l.transform.SetPositionAndRotation(from, Quaternion.LookRotation(to - from));
            l.type = LightType.Spot; l.spotAngle = 34f; l.innerSpotAngle = 18f; l.range = 6f; l.intensity = 9f;
            l.color = new Color(0.82f, 0.9f, 1f); l.shadows = LightShadows.Soft;
            return l;
        }

        // ───────────── 코드로 만든 소리 ─────────────

        static class Synth
        {
            const int Rate = 44100;

            static AudioClip Make(string name, float seconds, System.Func<float, System.Random, float> f, int seed)
            {
                int n = (int)(Rate * seconds); var d = new float[n]; var r = new System.Random(seed);
                for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(f(i / (float)Rate, r), -1f, 1f);
                var c = AudioClip.Create(name, n, 1, Rate, false); c.SetData(d, 0); return c;
            }

            static float N(System.Random r) => (float)(r.NextDouble() * 2 - 1);

            // 무거운 쇳덩이가 떨어지는 '쿵'
            public static AudioClip Thud() => Make("Thud", 1.2f, (t, r) =>
                Mathf.Sin(2 * Mathf.PI * (55f + 40f * Mathf.Exp(-t * 20f)) * t) * Mathf.Exp(-t * 5f) * 0.9f
                + N(r) * Mathf.Exp(-t * 40f) * 0.4f
                + Mathf.Sin(2 * Mathf.PI * 740f * t) * Mathf.Exp(-t * 18f) * 0.15f, 21);

            // 전기가 흐르는 '지지직'
            public static AudioClip Buzz() => Make("Buzz", 1.4f, (t, r) =>
            {
                float sq = Mathf.Sign(Mathf.Sin(2 * Mathf.PI * 120f * t)) * 0.35f + Mathf.Sin(2 * Mathf.PI * 240f * t) * 0.2f;
                float crackle = r.NextDouble() < 0.02 ? N(r) * 0.9f : N(r) * 0.12f;
                float env = Mathf.Clamp01(t * 20f) * Mathf.Clamp01((1.4f - t) * 4f);
                return (sq + crackle) * env * 0.7f;
            }, 22);

            // 점점 빨라지는 기계 갈리는 소리
            public static AudioClip Grind()
            {
                float lp = 0f, ph = 0f;
                return Make("Grind", 2.4f, (t, r) =>
                {
                    float k = t / 2.4f;
                    ph += 2 * Mathf.PI * Mathf.Lerp(40f, 150f, k * k) / Rate;
                    float saw = (Mathf.Repeat(ph / (2 * Mathf.PI), 1f) * 2f - 1f);
                    lp += (N(r) - lp) * 0.08f;
                    return (saw * 0.35f + lp * 0.8f + Mathf.Sin(ph * 7f) * 0.1f) * Mathf.Lerp(0.3f, 1f, k);
                }, 23);
            }

            // 쾅 하고 무언가 닫히는 소리
            public static AudioClip Crash() => Make("Crash", 1.6f, (t, r) =>
                N(r) * Mathf.Exp(-t * 9f) * 0.7f
                + Mathf.Sin(2 * Mathf.PI * 70f * t) * Mathf.Exp(-t * 4f) * 0.8f
                + Mathf.Sin(2 * Mathf.PI * 311f * t) * Mathf.Exp(-t * 6f) * 0.2f, 24);

            // 압력이 빠지는 '쉬익'
            public static AudioClip Hiss() => Make("Hiss", 1.5f, (t, r) => N(r) * Mathf.Exp(-t * 2.2f) * Mathf.Clamp01(t * 30f) * 0.35f, 25);

            // 불이 확 붙는 '화르륵'
            public static AudioClip Whoosh()
            {
                float lp = 0f;
                return Make("Whoosh", 1.2f, (t, r) =>
                {
                    lp += (N(r) - lp) * Mathf.Lerp(0.05f, 0.4f, Mathf.Clamp01(t * 3f));
                    return lp * 1.6f * Mathf.Clamp01(t * 12f) * Mathf.Exp(-t * 2.2f)
                         + Mathf.Sin(2 * Mathf.PI * 45f * t) * Mathf.Exp(-t * 5f) * 0.4f;
                }, 28);
            }

            // 고기가 구워지는 '지글지글' + 장작 타닥 (반복)
            public static AudioClip Sizzle()
            {
                float hp = 0f, prev = 0f;
                return Make("Sizzle", 2f, (t, r) =>
                {
                    float n = N(r); hp = 0.85f * (hp + n - prev); prev = n;          // 높은 '쏴아' 소리
                    float pop = r.NextDouble() < 0.0016 ? N(r) * 0.9f : 0f;          // 타닥
                    float flutter = 0.6f + 0.4f * Mathf.Sin(2 * Mathf.PI * 9f * t + Mathf.Sin(t * 21f));
                    return hp * 0.35f * flutter + pop;
                }, 29);
            }

            // 무거운 것이 바닥에 끌려가는 소리
            public static AudioClip Drag()
            {
                float lp = 0f;
                return Make("Drag", 1.5f, (t, r) =>
                {
                    lp += (N(r) - lp) * 0.12f;
                    float judder = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(2 * Mathf.PI * 7f * t + Mathf.Sin(t * 13f)));
                    float env = Mathf.Clamp01(t * 8f) * Mathf.Clamp01((1.5f - t) * 2.5f);
                    return (lp * 1.4f * judder + Mathf.Sin(2 * Mathf.PI * 48f * t) * 0.15f) * env;
                }, 27);
            }

            // 집중 조명이 켜져 있는 동안의 낮은 전기 웅웅거림 (반복)
            public static AudioClip Hum() => Make("Hum", 2f, (t, r) =>
                Mathf.Sin(2 * Mathf.PI * 60f * t) * 0.3f + Mathf.Sin(2 * Mathf.PI * 180f * t) * 0.12f + N(r) * 0.03f, 26);
        }
    }
}
