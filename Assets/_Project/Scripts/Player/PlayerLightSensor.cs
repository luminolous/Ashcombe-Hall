using System.Collections.Generic;
using Ashcombe.Core;
using UnityEngine;

namespace Ashcombe.Player
{
    /// <summary>
    /// Estimates how lit the player is, 0 (pitch dark) to 1 (fully lit).
    /// Ghost sight multiplies its detection range by this (Rule 2: "Keep to the dark").
    /// Reads every point/spot Light in the scene, so candles and lamps work without extra components;
    /// a snuffed candle is simply a disabled Light.
    /// </summary>
    public class PlayerLightSensor : MonoBehaviour
    {
        [Tooltip("Light level when no local light reaches the player (moonlight, ambient).")]
        [Range(0f, 1f)] public float ambient = 0.15f;

        [Tooltip("Height of the sample point above the player's pivot (roughly chest).")]
        public float sampleHeight = 1.5f;

        [Tooltip("Scales each light's intensity contribution. Tune so a nearby candle gives ~0.6-0.8.")]
        public float intensityScale = 0.6f;

        [Tooltip("Lights whose path to the player is blocked by walls don't count.")]
        public bool checkOcclusion = true;

        [Tooltip("Seconds between light list refreshes, picks up lights spawned at runtime.")]
        public float refreshInterval = 2f;

        [Tooltip("Smoothing so the value doesn't flicker with flickering lights.")]
        public float smoothing = 6f;

        [Tooltip("Light level while the flashlight is on.")]
        [Range(0f, 1f)] public float flashlightLevel = 1f;

        /// <summary>Smoothed light level, 0..1.</summary>
        public float LightLevel { get; private set; }

        /// <summary>Raw (unsmoothed) light level of the last sample.</summary>
        public float RawLightLevel { get; private set; }

        readonly List<Light> m_Lights = new List<Light>();
        float m_RefreshTimer;

        void Start()
        {
            RefreshLights();
            LightLevel = Sample();
        }

        void Update()
        {
            m_RefreshTimer -= Time.deltaTime;
            if (m_RefreshTimer <= 0f) RefreshLights();

            RawLightLevel = Sample();
            LightLevel = Mathf.Lerp(LightLevel, RawLightLevel, 1f - Mathf.Exp(-smoothing * Time.deltaTime));
            // A lit flashlight gives the player away like a lantern (owner, 2026-10-26).
            var flashlight = PlayerFlashlight.Instance;
            if (flashlight != null && flashlight.IsOn) RawLightLevel = LightLevel = Mathf.Max(LightLevel, flashlightLevel);
        }

        public void RefreshLights()
        {
            m_RefreshTimer = refreshInterval;
            m_Lights.Clear();
            foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if ((l.type == LightType.Point || l.type == LightType.Spot) && !l.transform.IsChildOf(transform)) m_Lights.Add(l);
            }
        }

        float Sample()
        {
            Vector3 p = transform.position + Vector3.up * sampleHeight;
            float total = ambient;

            foreach (var l in m_Lights)
            {
                if (l == null || !l.isActiveAndEnabled || l.intensity <= 0f) continue;

                Vector3 toPlayer = p - l.transform.position;
                float dist = toPlayer.magnitude;
                if (dist >= l.range) continue;

                if (l.type == LightType.Spot)
                {
                    float angle = Vector3.Angle(l.transform.forward, toPlayer);
                    if (angle > l.spotAngle * 0.5f) continue;
                }

                if (checkOcclusion && IsOccluded(l, p, dist)) continue;

                // Smooth quadratic falloff to zero at range, similar to URP's attenuation shape.
                float t = 1f - dist / l.range;
                total += t * t * l.intensity * intensityScale;
            }

            return Mathf.Clamp01(total);
        }

        static bool IsOccluded(Light l, Vector3 point, float dist)
        {
            Vector3 from = l.transform.position;
            Vector3 dir = (point - from) / Mathf.Max(dist, 0.0001f);

            // Start slightly away from the light so the lamp/candle mesh itself doesn't block.
            const float skip = 0.35f;
            if (dist <= skip) return false;

            return Physics.Raycast(from + dir * skip, dir, dist - skip, GameLayers.SightBlockerMask,
                QueryTriggerInteraction.Ignore);
        }
    }
}
