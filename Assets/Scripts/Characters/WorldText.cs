using UnityEngine;
using UnityEngine.Rendering;

namespace DeadFlock.Characters
{
    /// <summary>
    /// 3D 글자(TextMesh)가 몸·벽 너머로 비쳐 보이지 않게 한다.
    /// 기본 글꼴 셰이더는 깊이 비교 방식을 전역 값(unity_GUIZTestMode)에서 읽는데,
    /// 화면 UI를 그린 뒤 이 값이 '항상 위에 그리기'로 남아 있을 때가 있다.
    /// 카메라가 그리기 시작할 때마다 '가려지면 가려지게'로 되돌린다. (글자 색·모양은 그대로)
    /// </summary>
    [RequireComponent(typeof(TextMesh))]
    public class WorldText : MonoBehaviour
    {
        [SerializeField] Shader shader;   // 예전 방식의 흔적 (쓰지 않음)
        static readonly int ZTestId = Shader.PropertyToID("unity_GUIZTestMode");
        static bool hooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            if (hooked) return;
            hooked = true;
            RenderPipelineManager.beginCameraRendering += (_, __) => Shader.SetGlobalFloat(ZTestId, (float)CompareFunction.LessEqual);
        }

        public void SetShader(Shader s) => shader = s;
    }
}
