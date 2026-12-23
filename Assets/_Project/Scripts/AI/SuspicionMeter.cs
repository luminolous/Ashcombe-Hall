using System;
using Ashcombe.Core;
using UnityEngine;

namespace Ashcombe.AI
{
    /// <summary>
    /// 0..100 suspicion. Rises continuously while the player is seen (Rule 6 is a lie: standing
    /// still does not stop it) and in bursts when noises are heard; decays after a quiet period.
    /// Tracks where the most recent stimulus came from so the brain knows where to look.
    /// </summary>
    [RequireComponent(typeof(GhostPerception))]
    public class SuspicionMeter : MonoBehaviour
    {
        public const float Max = 100f;

        [Header("Sight")]
        [Tooltip("Suspicion per second at full sight strength. Edge-of-range sight gets ~30% of this.")]
        public float sightGainPerSecond = 80f;
        [Range(0f, 1f)] public float minSightFactor = 0.3f;

        [Header("Noise (added once per heard event, scaled by loudness)")]
        public float footstepGain = 22f;
        public float impactGain = 45f;
        public float interactionGain = 30f;
        public float puzzleGain = 60f;
        [Tooltip("Noise alone can make a ghost investigate but never start a chase.")]
        public float noiseCap = 90f;

        [Header("Decay")]
        public float decayDelay = 2.5f;
        public float decayPerSecond = 12f;

        /// <summary>Set by the brain: multiplies gains while alert (searching).</summary>
        [NonSerialized] public float gainMultiplier = 1f;

        public float Value { get; private set; }
        public float Normalized => Value / Max;
        public bool IsFull => Value >= Max - 0.01f;

        /// <summary>Where the most recent stimulus (sight or sound) came from.</summary>
        public Vector3 StimulusPosition { get; private set; }
        public float LastStimulusTime { get; private set; } = -999f;
        public bool LastStimulusWasSight { get; private set; }

        /// <summary>
        /// True if the last stimulus points at the player themselves (seen, footsteps, a door or
        /// hiding spot they used, a Watcher's scream) rather than at a lure or a changed object.
        /// Only player traces justify opening hiding spots.
        /// </summary>
        public bool LastStimulusIsPlayerTrace { get; private set; }

        /// <summary>How far away the last stimulus was when it came in (the Effigy opens wardrobes only up close).</summary>
        public float StimulusDistance { get; private set; } = float.MaxValue;

        /// <summary>Raised when a new stimulus arrives (sight each frame it's seen, or a heard noise).</summary>
        public event Action<Vector3> OnStimulus;

        GhostPerception m_Perception;

        void Awake() => m_Perception = GetComponent<GhostPerception>();
        void OnEnable() => m_Perception.OnHeardNoise += HandleNoise;
        void OnDisable() => m_Perception.OnHeardNoise -= HandleNoise;

        void Update()
        {
            if (m_Perception.CanSeePlayer)
            {
                float factor = Mathf.Lerp(minSightFactor, 1f, m_Perception.SightStrength);
                Add(sightGainPerSecond * factor * gainMultiplier * Time.deltaTime, Max);
                SetStimulus(m_Perception.LastSeenPosition, true, true);
            }
            else if (Time.time - LastStimulusTime > decayDelay)
            {
                Value = Mathf.Max(0f, Value - decayPerSecond * Time.deltaTime);
            }
        }

        void HandleNoise(NoiseEvent e, float loudness)
        {
            float gain = e.Type switch
            {
                NoiseType.Footstep => footstepGain,
                NoiseType.Impact => impactGain,
                NoiseType.Interaction => interactionGain,
                NoiseType.Puzzle => puzzleGain,
                _ => footstepGain
            };

            // Even a faint noise at the edge of hearing counts for something.
            Add(gain * Mathf.Lerp(0.35f, 1f, loudness) * gainMultiplier, noiseCap);
            // A thrown object lands away from the player: a lure, not a trace. World events (the Effigy waking,
            // an eye bursting) are not traces either: worth a look, but no reason to open wardrobes.
            SetStimulus(e.Position, false, e.PlayerTrace && e.Type != NoiseType.Impact);
        }

        void Add(float amount, float cap)
        {
            if (Value >= cap) return;
            Value = Mathf.Min(cap, Value + amount);
        }

        void SetStimulus(Vector3 position, bool sight, bool playerTrace)
        {
            StimulusPosition = position;
            StimulusDistance = Vector3.Distance(transform.position, position);
            LastStimulusTime = Time.time;
            LastStimulusWasSight = sight;
            LastStimulusIsPlayerTrace = playerTrace;
            OnStimulus?.Invoke(position);
        }

        /// <summary>Non-sight stimulus from another system (e.g. memory of a changed door), with its own cap.</summary>
        public void AddExternal(float amount, float cap, Vector3 position, bool playerTrace = false)
        {
            Add(amount * gainMultiplier, cap);
            SetStimulus(position, false, playerTrace);
        }

        /// <summary>External stimulus (e.g. Shared Alert from a gargoyle). Bypasses the noise cap.</summary>
        public void ForceStimulus(Vector3 position, float setAtLeast)
        {
            Value = Mathf.Max(Value, Mathf.Min(Max, setAtLeast));
            SetStimulus(position, false, true);
        }

        public void Set(float value) => Value = Mathf.Clamp(value, 0f, Max);
    }
}
