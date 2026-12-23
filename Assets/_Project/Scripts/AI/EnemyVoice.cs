using Ashcombe.Core;
using UnityEngine;

namespace Ashcombe.AI
{
    /// <summary>
    /// Looping 3D voice that follows the <see cref="GhostBrain"/> state: <see cref="idle"/> on patrol / return,
    /// <see cref="search"/> while suspicious, investigating or searching, <see cref="chase"/> in a chase. Silent when
    /// caught (the eye bursts, the Effigy attacks). Only what the player hears; the AI never listens to audio.
    /// Made to be located by ear (owner, headset): a steep fall-off instead of a linear one, a point source for sharp
    /// left / right panning, and occlusion: behind a wall or a closed door the voice is quieter and muffled
    /// (low-pass), in plain view it is clear.
    /// </summary>
    [RequireComponent(typeof(GhostBrain))]
    public class EnemyVoice : MonoBehaviour
    {
        public AudioClip idle, search, chase;
        [Range(0f, 1f)] public float volume = 0.8f;
        public float minDistance = 1.5f;
        public float maxDistance = 20f;
        [Tooltip("Volume behind a wall / closed door.")]
        [Range(0f, 1f)] public float occludedVolume = 0.4f;
        [Tooltip("Low-pass cutoff behind a wall (Hz); 22000 = clear.")]
        public float occludedCutoff = 1100f;

        GhostBrain m_Brain;
        AudioSource m_Source;
        AudioLowPassFilter m_LowPass;
        AudioListener m_Listener;
        float m_Occlusion; // 0 clear .. 1 behind a wall (smoothed)
        float m_NextCheck;
        bool m_Blocked;
        float m_CurveFor = -1f;

        /// <summary>The loop for the current state (null = silent).</summary>
        public AudioClip Current { get; private set; }

        /// <summary>A wall or closed door between the listener and this enemy (last check).</summary>
        public bool Occluded => m_Blocked;

        public AudioSource Source => m_Source;

        void Awake()
        {
            m_Brain = GetComponent<GhostBrain>();
            m_Source = gameObject.AddComponent<AudioSource>();
            m_Source.loop = true;
            m_Source.playOnAwake = false;
            m_Source.spatialBlend = 1f;
            m_Source.spread = 0f;
            m_Source.dopplerLevel = 0f;
            m_LowPass = gameObject.AddComponent<AudioLowPassFilter>();
            m_LowPass.cutoffFrequency = 22000f;
        }

        /// <summary>
        /// Loud close by, then falling away fast (≈45% at 30% of the range, ≈15% at 60%, silent at the edge), so
        /// distance can be judged by ear. Unity's linear roll-off kept ~half the volume at half the range.
        /// </summary>
        void BuildCurve()
        {
            m_CurveFor = maxDistance;
            float near = Mathf.Clamp01(minDistance / Mathf.Max(0.01f, maxDistance));
            // Tangents set by hand (always falling): auto-smoothing overshot above full volume next to the enemy.
            float t1 = Mathf.Max(near + 0.01f, 0.3f), t2 = Mathf.Max(near + 0.02f, 0.6f);
            float s1 = (0.15f - 1f) / (t2 - near), s2 = (0f - 0.45f) / (1f - t1);
            var curve = new AnimationCurve(
                new Keyframe(0f, 1f, 0f, 0f),
                new Keyframe(near, 1f, 0f, 0f),
                new Keyframe(t1, 0.45f, s1, s1),
                new Keyframe(t2, 0.15f, s2, s2),
                new Keyframe(1f, 0f, -0.3f, 0f));
            m_Source.rolloffMode = AudioRolloffMode.Custom;
            m_Source.maxDistance = maxDistance;
            m_Source.minDistance = minDistance;
            m_Source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, curve);
        }

        /// <summary>Volume factor at a distance (for tests and tuning).</summary>
        public float RolloffAt(float distance)
        {
            if (!Mathf.Approximately(m_CurveFor, maxDistance)) BuildCurve();
            return m_Source.GetCustomCurve(AudioSourceCurveType.CustomRolloff).Evaluate(Mathf.Clamp01(distance / maxDistance));
        }

        void Update()
        {
            if (!Mathf.Approximately(m_CurveFor, maxDistance)) BuildCurve();
            UpdateOcclusion();
            m_Source.volume = volume * GameSettings.SfxVolume * Mathf.Lerp(1f, occludedVolume, m_Occlusion);
            m_LowPass.cutoffFrequency = Mathf.Lerp(22000f, occludedCutoff, m_Occlusion);

            AudioClip want = ClipFor(m_Brain.CurrentStateId);
            Current = want;
            if (want == null)
            {
                if (m_Source.isPlaying) m_Source.Stop();
                return;
            }
            if (m_Source.clip == want && m_Source.isPlaying) return;
            bool sameLoop = m_Source.clip == want;
            m_Source.clip = want;
            if (!sameLoop) m_Source.time = Random.value * want.length * 0.5f;
            m_Source.Play();
        }

        /// <summary>A few times a second: is a wall between the listener's head and this voice? Smoothed.</summary>
        void UpdateOcclusion()
        {
            if (Time.unscaledTime >= m_NextCheck)
            {
                m_NextCheck = Time.unscaledTime + 0.12f;
                if (m_Listener == null || !m_Listener.isActiveAndEnabled) m_Listener = FindAnyObjectByType<AudioListener>();
                if (m_Listener != null)
                {
                    Vector3 ear = m_Listener.transform.position;
                    Vector3 mouth = m_Brain.Perception != null ? m_Brain.Perception.EyePosition : transform.position + Vector3.up;
                    m_Blocked = Physics.Linecast(ear, mouth, GameLayers.SightBlockerMask & ~GameLayers.PlayerMask, QueryTriggerInteraction.Ignore);
                }
            }
            m_Occlusion = Mathf.MoveTowards(m_Occlusion, m_Blocked ? 1f : 0f, Time.unscaledDeltaTime * 4f);
        }

        AudioClip ClipFor(GhostStateId state)
        {
            switch (state)
            {
                case GhostStateId.Chase: return chase;
                case GhostStateId.Suspicious:
                case GhostStateId.Investigate:
                case GhostStateId.Search: return search;
                case GhostStateId.Caught: return null;
                default: return idle;
            }
        }
    }
}
