using UnityEngine;
using UnityEngine.Audio;

namespace DeadFlock.Lobby
{
    /// <summary>
    /// 밀실의 공기 소리: 낮은 환기 소음이 계속 깔리고, 가끔 물방울이 떨어지거나
    /// 멀리서 쇠가 부딪히는 소리가 난다. 소리는 모두 코드로 만들어 파일이 필요 없다.
    /// </summary>
    public class RoomTone : MonoBehaviour
    {
        [SerializeField] AudioMixerGroup output;
        [SerializeField, Range(0f, 1f)] float droneVolume = 0.35f;
        [SerializeField, Range(0f, 1f)] float dripVolume = 0.25f;
        [SerializeField, Range(0f, 1f)] float clankVolume = 0.2f;
        [SerializeField] Vector2 dripEvery = new Vector2(2.5f, 7f);
        [SerializeField] Vector2 clankEvery = new Vector2(12f, 28f);

        const int Rate = 44100;
        AudioSource drone, oneShots;
        AudioClip[] drips;
        AudioClip[] clanks;
        float nextDrip, nextClank;

        void Start()
        {
            drone = gameObject.AddComponent<AudioSource>();
            drone.clip = MakeDrone();
            drone.loop = true; drone.volume = 0f; drone.spatialBlend = 0f;
            drone.outputAudioMixerGroup = output;
            drone.Play();

            oneShots = gameObject.AddComponent<AudioSource>();
            oneShots.spatialBlend = 0f;
            oneShots.outputAudioMixerGroup = output;

            drips = new[] { MakeDrip(1400f, 1), MakeDrip(1750f, 2), MakeDrip(1150f, 3) };
            clanks = new[] { MakeClank(4), MakeClank(5) };
            nextDrip = Time.time + Random.Range(dripEvery.x, dripEvery.y);
            nextClank = Time.time + Random.Range(clankEvery.x, clankEvery.y);
        }

        void Update()
        {
            if (drone) drone.volume = Mathf.MoveTowards(drone.volume, droneVolume, Time.deltaTime * 0.15f);
            if (Time.time >= nextDrip)
            {
                oneShots.pitch = Random.Range(0.92f, 1.08f);
                oneShots.PlayOneShot(drips[Random.Range(0, drips.Length)], dripVolume * Random.Range(0.6f, 1f));
                nextDrip = Time.time + Random.Range(dripEvery.x, dripEvery.y);
            }
            if (Time.time >= nextClank)
            {
                oneShots.pitch = Random.Range(0.8f, 1f);
                oneShots.PlayOneShot(clanks[Random.Range(0, clanks.Length)], clankVolume);
                nextClank = Time.time + Random.Range(clankEvery.x, clankEvery.y);
            }
        }

        // 환기구에서 나는 듯한 낮은 바람 소리 (갈색 잡음 + 아주 낮은 웅웅거림), 8초 반복.
        static AudioClip MakeDrone()
        {
            int n = Rate * 8;
            var d = new float[n];
            var rng = new System.Random(11);
            float brown = 0f, lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                brown = Mathf.Clamp(brown + ((float)rng.NextDouble() * 2f - 1f) * 0.02f, -1f, 1f);
                lp += (brown - lp) * 0.05f;
                float hum = Mathf.Sin(2f * Mathf.PI * 47.5f * t) * 0.08f + Mathf.Sin(2f * Mathf.PI * 95f * t) * 0.03f;
                float swell = 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * 0.125f * t);
                d[i] = (lp * 1.6f * swell + hum) * 0.6f;
            }
            // 이음새가 튀지 않도록 앞뒤 0.5초를 겹쳐 섞는다.
            int x = Rate / 2;
            for (int i = 0; i < x; i++)
            {
                float k = i / (float)x;
                d[i] = d[i] * k + d[n - x + i] * (1f - k);
            }
            var c = AudioClip.Create("RoomDrone", n - x, 1, Rate, false);
            var trimmed = new float[n - x];
            System.Array.Copy(d, trimmed, n - x);
            c.SetData(trimmed, 0);
            return c;
        }

        // 물방울: 위로 살짝 미끄러지는 짧은 '똑' 소리 + 작은 울림.
        static AudioClip MakeDrip(float freq, int seed)
        {
            int n = (int)(Rate * 0.6f);
            var d = new float[n];
            var rng = new System.Random(seed);
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float f = freq * (1f + 0.6f * Mathf.Exp(-t * 60f)) + freq * 0.15f * t;
                phase += 2f * Mathf.PI * f / Rate;
                float env = Mathf.Exp(-t * 28f);
                float echo = t > 0.11f ? Mathf.Sin(phase * 0.98f) * Mathf.Exp(-(t - 0.11f) * 30f) * 0.25f : 0f;
                d[i] = (Mathf.Sin(phase) * env + echo) * 0.7f + ((float)rng.NextDouble() - 0.5f) * 0.01f * env;
            }
            var c = AudioClip.Create("Drip" + seed, n, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }

        // 멀리서 쇠가 부딪히는 소리: 어긋난 배음 여러 개가 천천히 사라짐 + 낮게 걸러서 멀게 들리게.
        static AudioClip MakeClank(int seed)
        {
            int n = Rate * 3;
            var d = new float[n];
            var rng = new System.Random(seed);
            float[] partials = { 180f, 427f, 611f, 893f, 1240f };
            for (int p = 0; p < partials.Length; p++) partials[p] *= 0.9f + (float)rng.NextDouble() * 0.2f;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float s = 0f;
                for (int p = 0; p < partials.Length; p++)
                    s += Mathf.Sin(2f * Mathf.PI * partials[p] * t) * Mathf.Exp(-t * (1.5f + p * 1.2f)) / (p + 1);
                float hit = t < 0.03f ? ((float)rng.NextDouble() * 2f - 1f) * (1f - t / 0.03f) : 0f;
                lp += ((s + hit) - lp) * 0.12f;
                d[i] = lp * 0.8f;
            }
            var c = AudioClip.Create("Clank" + seed, n, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }
    }
}
