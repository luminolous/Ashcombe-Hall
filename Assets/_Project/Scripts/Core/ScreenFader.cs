using System.Collections;
using UnityEngine;

namespace Ashcombe.Core
{
    /// <summary>
    /// Full-screen black fade. Self-creating singleton, usable from any coroutine:
    /// <c>yield return ScreenFader.FadeTo(1f, 0.5f);</c>
    /// Placeholder drawn with IMGUI until the UI Toolkit HUD exists.
    /// </summary>
    public class ScreenFader : MonoBehaviour
    {
        static ScreenFader s_Instance;

        public static float Alpha => s_Instance != null ? s_Instance.m_Alpha : 0f;

        float m_Alpha;

        static ScreenFader Instance
        {
            get
            {
                if (s_Instance == null)
                {
                    var go = new GameObject("ScreenFader");
                    s_Instance = go.AddComponent<ScreenFader>();
                }
                return s_Instance;
            }
        }

        public static Coroutine FadeTo(float alpha, float duration) =>
            Instance.StartCoroutine(Instance.Fade(alpha, duration));

        public static void Set(float alpha) => Instance.m_Alpha = Mathf.Clamp01(alpha);

        IEnumerator Fade(float target, float duration)
        {
            float start = m_Alpha;
            for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, duration))
            {
                m_Alpha = Mathf.Lerp(start, target, t);
                yield return null;
            }
            m_Alpha = target;
        }

        void OnGUI()
        {
            if (m_Alpha <= 0.001f) return;
            GUI.depth = -1000;
            var prev = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, m_Alpha);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = prev;
        }

        void OnDestroy()
        {
            if (s_Instance == this) s_Instance = null;
        }
    }
}
