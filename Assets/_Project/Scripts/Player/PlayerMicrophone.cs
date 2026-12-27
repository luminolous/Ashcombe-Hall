using Ashcombe.AI;
using Ashcombe.Core;
using Ashcombe.UI;
using UnityEngine;

namespace Ashcombe.Player
{
    /// <summary>
    /// Fears-to-Fathom style real-time microphone detection that activates ONLY while hiding inside a wardrobe
    /// (and when enabled in Settings). Speaking or making loud noise emits a player-trace noise event from the
    /// wardrobe and marks nearby enemies to check the wardrobe. Safe on machines with no microphone.
    /// Attached automatically by <see cref="GameHUD"/>.
    /// </summary>
    public class PlayerMicrophone : MonoBehaviour
    {
        public static PlayerMicrophone Instance { get; private set; }

        [Range(0.1f, 0.9f)] public float alertThreshold = 0.30f;
        public float minNoiseRadius = 8f;
        public float maxNoiseRadius = 18f;
        public float emitCooldown = 0.65f;
        public float noiseFloor = 0.012f;
        public float gainScale = 8.5f;

        /// <summary>True while hiding in a wardrobe and gameplay is active (always on, cannot be turned off).</summary>
        public bool IsActive => m_Player != null && m_Player.IsHidden && !IsSuppressed() && (HasDevice || Time.unscaledTime <= m_InjectUntil);

        /// <summary>Smoothed normalized microphone loudness, 0..1.</summary>
        public float Level { get; private set; }

        /// <summary>True when loudness crosses the enemy-detection threshold.</summary>
        public bool IsLoud => IsActive && Level >= alertThreshold;

        /// <summary>Whether the host machine reported at least one microphone device.</summary>
        public static bool HasDevice => Microphone.devices != null && Microphone.devices.Length > 0;

        const int k_SampleRate = 16000;
        const int k_SampleWindow = 256;

        PlayerController m_Player;
        PlayerHealth m_Health;
        AudioClip m_Clip;
        string m_Device;
        bool m_Recording;
        readonly float[] m_Samples = new float[k_SampleWindow];
        float m_AdaptiveFloor = 0.012f;
        float m_NextEmit;
        float m_InjectedLevel;
        float m_InjectUntil = -1f;

        void Awake() => Instance = this;

        void OnDisable() => StopMic();

        void OnDestroy()
        {
            StopMic();
            if (Instance == this) Instance = null;
        }

        /// <summary>Test hook: injects a normalized loudness (0..1) so headless PlayMode tests can exercise mic detection.</summary>
        public void InjectTestLevel(float normalizedLevel, float duration = 0.35f)
        {
            m_InjectedLevel = Mathf.Clamp01(normalizedLevel);
            m_InjectUntil = Time.unscaledTime + Mathf.Max(0.05f, duration);
        }

        void Update()
        {
            if (m_Player == null && PlayerController.Instance != null)
            {
                m_Player = PlayerController.Instance;
                m_Health = PlayerHealth.Of(m_Player.gameObject);
            }

            if (!IsActive)
            {
                if (m_Recording) StopMic();
                Level = Mathf.MoveTowards(Level, 0f, Time.deltaTime * 4f);
                return;
            }

            if (!m_Recording && HasDevice) StartMic();

            float raw = Time.unscaledTime <= m_InjectUntil ? m_InjectedLevel : SampleMic();
            float speed = raw > Level ? 22f : 6.5f;
            Level = Mathf.Lerp(Level, raw, 1f - Mathf.Exp(-speed * Time.deltaTime));

            if (Level >= alertThreshold && Time.time >= m_NextEmit)
            {
                m_NextEmit = Time.time + emitCooldown;
                EmitWardrobeVoiceNoise(Level);
            }
        }

        void EmitWardrobeVoiceNoise(float loudness)
        {
            Vector3 pos = m_Player.CurrentHideSpot != null
                ? m_Player.CurrentHideSpot.transform.position
                : m_Player.transform.position;
            float t = Mathf.InverseLerp(alertThreshold, 1f, loudness);
            float radius = Mathf.Lerp(minNoiseRadius, maxNoiseRadius, t);

            NoiseSystem.Emit(pos, radius, NoiseType.Interaction, m_Player.gameObject, playerTrace: true);

            // An enemy that hears a voice coming from inside a wardrobe knows to check the wardrobe
            // (persists across Investigate -> Search so MayOpenWardrobes() does not clear it).
            for (int i = 0; i < GhostBrain.All.Count; i++)
            {
                var brain = GhostBrain.All[i];
                if (brain == null || !brain.isActiveAndEnabled) continue;
                float dist = Vector3.Distance(brain.transform.position, pos);
                float ear = brain.Perception != null ? brain.Perception.hearingMultiplier : 1f;
                if (dist <= radius * Mathf.Max(1f, ear))
                    brain.MarkWardrobeVoiceHeard(pos, 12f);
            }
        }

        void StartMic()
        {
            if (m_Recording || !HasDevice) return;
            try
            {
                m_Device = Microphone.devices[0];
                m_Clip = Microphone.Start(m_Device, loop: true, lengthSec: 1, frequency: k_SampleRate);
                m_Recording = m_Clip != null;
                m_AdaptiveFloor = noiseFloor;
            }
            catch
            {
                m_Recording = false;
                m_Clip = null;
            }
        }

        void StopMic()
        {
            if (!m_Recording) return;
            try
            {
                if (!string.IsNullOrEmpty(m_Device) && Microphone.IsRecording(m_Device))
                    Microphone.End(m_Device);
            }
            catch { /* ignore audio driver teardown errors */ }
            m_Recording = false;
            m_Clip = null;
        }

        float SampleMic()
        {
            if (!m_Recording || m_Clip == null) return 0f;
            int pos = Microphone.GetPosition(m_Device);
            if (pos <= 0) return 0f;

            int total = m_Clip.samples;
            if (total < k_SampleWindow) return 0f;
            int start = pos - k_SampleWindow;
            if (start < 0) start += total;

            if (!m_Clip.GetData(m_Samples, start)) return 0f;

            float sumSq = 0f;
            for (int i = 0; i < k_SampleWindow; i++)
                sumSq += m_Samples[i] * m_Samples[i];
            float rms = Mathf.Sqrt(sumSq / k_SampleWindow);

            // Slowly adapt to steady ambient room hum (laptop fan / AC), capped low so shouting cannot game the floor.
            float clampedRms = Mathf.Min(rms, 0.065f);
            float rate = clampedRms < m_AdaptiveFloor ? 1.5f : 0.25f;
            m_AdaptiveFloor = Mathf.Lerp(m_AdaptiveFloor, Mathf.Max(noiseFloor, clampedRms), 1f - Mathf.Exp(-rate * Time.deltaTime));

            float adjusted = Mathf.Max(0f, rms - m_AdaptiveFloor) * gainScale * GameSettings.MicSensitivity;
            return Mathf.Clamp01(adjusted);
        }

        bool IsSuppressed()
        {
            if (m_Health != null && m_Health.IsDead) return true;
            if (CutsceneDirector.IsPlaying || EleanorReunionScreen.IsOpen || JournalScreen.IsOpen
                || PauseMenu.IsOpen || EndingScreen.IsShowing || EndingScreen.TruthCardShowing)
                return true;
            return false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;
    }
}
