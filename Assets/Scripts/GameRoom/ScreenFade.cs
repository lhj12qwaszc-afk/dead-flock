using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace DeadFlock.GameRoom
{
    /// <summary>화면 전체를 검게 덮었다가 걷어내는 간단한 페이드.</summary>
    [RequireComponent(typeof(Image))]
    public class ScreenFade : MonoBehaviour
    {
        Image img;
        void Awake() { img = GetComponent<Image>(); img.color = Color.black; img.raycastTarget = false; }
        public void FadeIn(float time) { StopAllCoroutines(); StartCoroutine(Go(1f, 0f, time)); }
        public void FadeOut(float time) { StopAllCoroutines(); StartCoroutine(Go(img.color.a, 1f, time)); }
        IEnumerator Go(float a, float b, float time)
        {
            for (float t = 0; t < time; t += Time.unscaledDeltaTime) { img.color = new Color(0, 0, 0, Mathf.Lerp(a, b, t / time)); yield return null; }
            img.color = new Color(0, 0, 0, b);
        }
    }
}
