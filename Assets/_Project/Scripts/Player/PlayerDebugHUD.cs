using System.Collections.Generic;
using Ashcombe.Core;
using UnityEngine;

namespace Ashcombe.Player
{
    /// <summary>
    /// Development overlay (Game view with Gizmos on only): gait, noise, light level, hidden, holding; draws recent
    /// noise events as rings. The crosshair and prompts players see are in the HUD (GameHUD).
    /// </summary>
    public class PlayerDebugHUD : MonoBehaviour
    {
        public bool showOverlay = true;
        public float noiseRingLifetime = 1.0f;

        PlayerController m_Player;
        PlayerLightSensor m_Light;
        PlayerInteractor m_Interactor;
        PlayerThrower m_Thrower;

        struct Ring
        {
            public NoiseEvent e;
            public float time;
        }

        readonly List<Ring> m_Rings = new List<Ring>();
        GUIStyle m_Style;

        void Awake()
        {
            m_Player = GetComponent<PlayerController>();
            m_Light = GetComponent<PlayerLightSensor>();
            m_Interactor = GetComponent<PlayerInteractor>();
            m_Thrower = GetComponent<PlayerThrower>();
        }

        void OnEnable() => NoiseSystem.OnNoise += OnNoise;
        void OnDisable() => NoiseSystem.OnNoise -= OnNoise;

        void OnNoise(NoiseEvent e) => m_Rings.Add(new Ring { e = e, time = Time.time });

        void Update()
        {
            m_Rings.RemoveAll(r => Time.time - r.time > noiseRingLifetime);
        }

        void OnDrawGizmos()
        {
            if (!Application.isPlaying) return;
            foreach (var r in m_Rings)
            {
                float t = (Time.time - r.time) / noiseRingLifetime;
                Gizmos.color = new Color(1f, 0.85f, 0.2f, 1f - t);
                DrawCircle(r.e.Position, r.e.Radius);
            }
        }

        static void DrawCircle(Vector3 c, float radius)
        {
            const int seg = 32;
            Vector3 prev = c + new Vector3(radius, 0.05f, 0f);
            for (int i = 1; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                Vector3 next = c + new Vector3(Mathf.Cos(a) * radius, 0.05f, Mathf.Sin(a) * radius);
                Gizmos.DrawLine(prev, next);
                prev = next;
            }
        }

        void OnGUI()
        {
            if (!showOverlay || m_Player == null || m_Player.InputLocked || !DevView.GizmosOn) return;

            m_Style ??= new GUIStyle(GUI.skin.label) { fontSize = 16, richText = true };

            GUILayout.BeginArea(new Rect(12, 12, 340, 220), GUI.skin.box);
            GUILayout.Label($"<b>Gait</b>: {m_Player.CurrentGait}{(m_Player.IsMoving ? "" : " (still)")}", m_Style);
            GUILayout.Label($"<b>Noise radius</b>: {m_Player.CurrentNoiseRadius:0.0} m", m_Style);
            if (m_Light != null)
                GUILayout.Label($"<b>Light</b>: {Bar(m_Light.LightLevel)} {m_Light.LightLevel:0.00}", m_Style);
            GUILayout.Label($"<b>Hidden</b>: {m_Player.IsHidden}", m_Style);
            if (m_Thrower != null)
                GUILayout.Label($"<b>Holding</b>: {(m_Thrower.IsHolding ? m_Thrower.Held.itemName : "-")}", m_Style);
            GUILayout.EndArea();
        }

        static string Bar(float v)
        {
            int n = Mathf.RoundToInt(Mathf.Clamp01(v) * 10f);
            return "[" + new string('#', n) + new string('.', 10 - n) + "]";
        }
    }
}
