using UnityEngine;
using UnityEngine.UI;

namespace DeadFlock.UI.Ambience
{
    /// <summary>
    /// 공기 중에 떠다니는 먼지. 작은 점들이 천천히 위로 흘러가며 좌우로 흔들리고,
    /// 천장 조명 아래(화면 가운데)에서 더 잘 보인다.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class DustMotes : MonoBehaviour
    {
        [SerializeField] Sprite dotSprite;
        [SerializeField] int count = 45;
        [SerializeField] Vector2 sizeRange = new Vector2(3f, 9f);
        [SerializeField] Vector2 speedRange = new Vector2(6f, 22f);
        [SerializeField] float maxAlpha = 0.35f;
        [SerializeField] Color tint = new Color(0.95f, 0.9f, 0.82f);

        struct Mote
        {
            public RectTransform rt;
            public Image img;
            public Vector2 pos;
            public float speed, swayAmp, swayFreq, phase, alpha;
        }

        Mote[] motes;
        RectTransform area;

        void Start()
        {
            area = (RectTransform)transform;
            motes = new Mote[count];
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("Mote", typeof(RectTransform), typeof(Image));
                go.layer = gameObject.layer;
                var rt = (RectTransform)go.transform;
                rt.SetParent(transform, false);
                float size = Random.Range(sizeRange.x, sizeRange.y);
                rt.sizeDelta = new Vector2(size, size);
                var img = go.GetComponent<Image>();
                img.sprite = dotSprite;
                img.raycastTarget = false;
                motes[i] = new Mote
                {
                    rt = rt,
                    img = img,
                    pos = RandomPoint(),
                    speed = Random.Range(speedRange.x, speedRange.y),
                    swayAmp = Random.Range(4f, 18f),
                    swayFreq = Random.Range(0.1f, 0.4f),
                    phase = Random.value * 10f,
                    alpha = Random.Range(0.3f, 1f) * maxAlpha,
                };
            }
        }

        Vector2 RandomPoint()
        {
            var r = area.rect;
            return new Vector2(Random.Range(r.xMin, r.xMax), Random.Range(r.yMin, r.yMax));
        }

        void Update()
        {
            if (motes == null) return;
            var r = area.rect;
            float t = Time.unscaledTime;
            float dt = Time.unscaledDeltaTime;
            for (int i = 0; i < motes.Length; i++)
            {
                ref var m = ref motes[i];
                m.pos.y += m.speed * dt;
                if (m.pos.y > r.yMax + 10f) { m.pos = RandomPoint(); m.pos.y = r.yMin - 10f; }

                float x = m.pos.x + Mathf.Sin(t * m.swayFreq * Mathf.PI * 2f + m.phase) * m.swayAmp;
                m.rt.anchoredPosition = new Vector2(x, m.pos.y);

                // 가운데(조명 아래)일수록, 위아래 끝으로 갈수록 흐려진다. 반짝임도 조금.
                float center = 1f - Mathf.Clamp01(Mathf.Abs(x - r.center.x) / (r.width * 0.5f));
                float edge = Mathf.Clamp01(Mathf.Min(m.pos.y - r.yMin, r.yMax - m.pos.y) / 120f);
                float twinkle = 0.75f + 0.25f * Mathf.Sin(t * 1.7f + m.phase * 3f);
                var c = tint;
                c.a = m.alpha * Mathf.Lerp(0.35f, 1f, center) * edge * twinkle;
                m.img.color = c;
            }
        }
    }
}
