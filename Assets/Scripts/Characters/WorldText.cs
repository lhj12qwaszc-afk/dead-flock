using UnityEngine;
using UnityEngine.Rendering;

namespace DeadFlock.Characters
{
    /// <summary>
    /// 캐릭터 가슴 번호 같은 3D 글자(TextMesh)가 다른 물체 위로 비쳐 보이지 않게 한다.
    /// 1) 기본 글꼴 셰이더는 깊이 비교 방식을 전역 값(unity_GUIZTestMode)에서 읽는데, 화면 UI를 그린 뒤
    ///    '항상 위에 그리기'로 남아 있을 때가 있다 → 카메라가 그리기 시작할 때마다 '가려지면 가려지게'로 되돌림.
    /// 2) 반투명으로 그려지는 카드가 번호보다 먼저 그려지면 번호가 카드 위에 덮인다
    ///    → 이 글자만 그리기 순서를 반투명 물체들보다 앞(2450)으로 당긴다. (글자 색·모양은 그대로)
    /// </summary>
    [RequireComponent(typeof(TextMesh))]
    public class WorldText : MonoBehaviour
    {
        [SerializeField] Shader shader;   // 예전 방식의 흔적 (쓰지 않음)
        static readonly int ZTestId = Shader.PropertyToID("unity_GUIZTestMode");
        static bool hooked;
        Material mat; TextMesh tm;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            if (hooked) return;
            hooked = true;
            RenderPipelineManager.beginCameraRendering += (_, __) => Shader.SetGlobalFloat(ZTestId, (float)CompareFunction.LessEqual);
        }

        void Awake()
        {
            tm = GetComponent<TextMesh>();
            var mr = GetComponent<MeshRenderer>();
            if (!tm.font || !mr) return;
            // 깊이를 지키는 전용 셰이더(Resources/WorldText.shader)로 그린다. 반투명(3000)보다 먼저 그려 카드에 가려지게.
            var sh = shader ? shader : Shader.Find("DeadFlock/WorldText");
            mat = sh ? new Material(sh) : new Material(tm.font.material);
            mat.mainTexture = tm.font.material.mainTexture;
            mat.renderQueue = 2450;
            mr.sharedMaterial = mat;
            Font.textureRebuilt += OnRebuilt;
        }

        void OnRebuilt(Font f) { if (mat && tm && f == tm.font) mat.mainTexture = f.material.mainTexture; }

        // 가슴 이름표에 글자를 넣되, 이름표 폭에 맞게 글자 크기를 줄인다 (11/30 닉네임).
        // 원래 크기는 'A-237'(5칸) 기준. 한글은 영문·숫자보다 넓어서 1.7칸으로 셈.
        [System.NonSerialized] float baseSize = -1f;
        public static void SetFitted(TextMesh label, string text)
        {
            if (!label) return;
            var wt = label.GetComponent<WorldText>();
            float b = wt ? (wt.baseSize > 0 ? wt.baseSize : (wt.baseSize = label.characterSize)) : label.characterSize;
            float units = 0f;
            foreach (var c in text ?? "") units += c < 128 ? 1f : 1.7f;
            // 12/1: 맞은편에서도 읽히게 전체적으로 키움 (짧은 이름은 원래의 1.3배까지, 긴 이름도 이름표 폭 안에서 최대한 크게)
            label.characterSize = b * Mathf.Min(1.3f, 7f / Mathf.Max(1f, units));
            label.text = text;
            label.color = new Color(0.88f, 0.87f, 0.82f, label.color.a);   // 어두운 천 위에서 더 또렷하게 (예전 0.58 회색)
        }

        void OnDestroy()
        {
            Font.textureRebuilt -= OnRebuilt;
            if (mat) Destroy(mat);
        }
    }
}
