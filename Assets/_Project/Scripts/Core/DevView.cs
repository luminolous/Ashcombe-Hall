using UnityEngine;

namespace Ashcombe.Core
{
    /// <summary>
    /// Development overlays (ghost state labels, the player debug box) show only while the Game view's Gizmos
    /// button is on, in the Editor. Never in a build.
    /// </summary>
    public static class DevView
    {
#if UNITY_EDITOR
        static float s_NextCheck;
        static bool s_On;
        static System.Type s_GameView;
        static System.Reflection.PropertyInfo s_Property;
        static System.Reflection.FieldInfo s_Field;
#endif

        public static bool GizmosOn
        {
            get
            {
#if UNITY_EDITOR
                if (Time.unscaledTime < s_NextCheck) return s_On;
                s_NextCheck = Time.unscaledTime + 0.5f;
                s_On = ReadGameViewGizmos();
                return s_On;
#else
                return false;
#endif
            }
        }

#if UNITY_EDITOR
        static bool ReadGameViewGizmos()
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance |
                                                       System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            if (s_GameView == null)
            {
                s_GameView = typeof(UnityEditor.EditorWindow).Assembly.GetType("UnityEditor.GameView");
                if (s_GameView == null) return false;
                for (var t = s_GameView; t != null && s_Property == null && s_Field == null; t = t.BaseType)
                {
                    s_Property = t.GetProperty("drawGizmos", any);
                    if (s_Property == null) s_Field = t.GetField("m_Gizmos", any);
                }
            }
            foreach (var view in Resources.FindObjectsOfTypeAll(s_GameView))
            {
                object v = s_Property != null ? s_Property.GetValue(view) : s_Field?.GetValue(view);
                if (v is bool on && on) return true;
            }
            return false;
        }
#endif
    }
}
