using System.Collections.Generic;
using Ashcombe.AI;
using Ashcombe.Core;
using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// Candle that lights itself when someone passes, then dies out again.
    /// - Player: reacts to footstep noise (NoiseSystem), so walking lights a wide stretch and
    ///   crouching only the candle right beside you. Lit candles make the player visible (Rule 2).
    /// - Ghosts: light candles they pass within <see cref="ghostRadius"/>, so the player can see
    ///   something approaching by the candles igniting toward them.
    /// Not a MemoryObject: ghosts expect these to come and go.
    /// </summary>
    public class ProximityCandle : MonoBehaviour
    {
        public static readonly List<ProximityCandle> All = new List<ProximityCandle>();

        [Tooltip("Lights toggled by this candle. Empty = all Lights in children.")]
        public Light[] lights;
        [Tooltip("Flame VFX. Empty = all ParticleSystems in children.")]
        public GameObject[] flames;

        [Header("Triggering")]
        [Tooltip("Fraction of a footstep's noise radius within which this candle ignites.")]
        [Range(0.1f, 1.5f)] public float noiseSensitivity = 0.8f;
        [Tooltip("Ghosts within this distance ignite the candle.")]
        public float ghostRadius = 3.75f;

        [Header("Timing")]
        public float stayLitTime = 8f;
        public float igniteTime = 0.25f;
        public float fadeOutTime = 1.5f;
        public bool startsLit;

        public AudioSource igniteAudio;

        public bool IsLit => m_LitUntil > Time.time;

        float[] m_BaseIntensity;
        float m_LitUntil = -1f;
        float m_Level; // 0..1 brightness
        float m_NextGhostCheck;

        void Awake()
        {
            if (lights == null || lights.Length == 0) lights = GetComponentsInChildren<Light>(true);
            if (flames == null || flames.Length == 0)
            {
                var systems = GetComponentsInChildren<ParticleSystem>(true);
                flames = new GameObject[systems.Length];
                for (int i = 0; i < systems.Length; i++) flames[i] = systems[i].gameObject;
            }

            m_BaseIntensity = new float[lights.Length];
            for (int i = 0; i < lights.Length; i++) m_BaseIntensity[i] = lights[i] != null ? lights[i].intensity : 0f;

            if (startsLit) m_LitUntil = float.MaxValue;
            m_Level = startsLit ? 1f : 0f;
            Apply();
        }

        void OnEnable()
        {
            All.Add(this);
            NoiseSystem.OnNoise += OnNoise;
        }

        void OnDisable()
        {
            All.Remove(this);
            NoiseSystem.OnNoise -= OnNoise;
        }

        void OnNoise(NoiseEvent e)
        {
            if (e.Type != NoiseType.Footstep) return;
            if ((e.Position - transform.position).sqrMagnitude <= Sq(e.Radius * noiseSensitivity))
                Ignite();
        }

        void Update()
        {
            if (Time.time >= m_NextGhostCheck)
            {
                m_NextGhostCheck = Time.time + 0.2f;
                foreach (var ghost in GhostBrain.All)
                {
                    if ((ghost.transform.position - transform.position).sqrMagnitude <= Sq(ghostRadius))
                    {
                        Ignite();
                        break;
                    }
                }
            }

            float target = IsLit ? 1f : 0f;
            float rate = target > m_Level ? 1f / Mathf.Max(0.01f, igniteTime) : 1f / Mathf.Max(0.01f, fadeOutTime);
            float next = Mathf.MoveTowards(m_Level, target, rate * Time.deltaTime);
            if (!Mathf.Approximately(next, m_Level))
            {
                m_Level = next;
                Apply();
            }
        }

        public void Ignite()
        {
            bool wasLit = IsLit;
            m_LitUntil = Mathf.Max(m_LitUntil, Time.time + stayLitTime);
            if (!wasLit && igniteAudio != null) igniteAudio.Play();
        }

        public void Extinguish() => m_LitUntil = -1f;

        void Apply()
        {
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] == null) continue;
                lights[i].intensity = m_BaseIntensity[i] * m_Level;
                lights[i].enabled = m_Level > 0.01f;
            }

            bool flameOn = m_Level > 0.05f;
            foreach (var f in flames)
                if (f != null && f.activeSelf != flameOn) f.SetActive(flameOn);
        }

        static float Sq(float v) => v * v;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.5f);
            Gizmos.DrawWireSphere(transform.position, ghostRadius);
        }
    }
}
