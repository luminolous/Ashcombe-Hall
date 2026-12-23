using System;
using UnityEngine;

namespace Ashcombe.Core
{
    public enum NoiseType
    {
        Footstep,
        Impact,     // thrown object landing
        Interaction, // door, drawer, candle
        Puzzle      // music box, gong
    }

    public readonly struct NoiseEvent
    {
        public readonly Vector3 Position;
        public readonly float Radius;
        public readonly NoiseType Type;
        public readonly GameObject Source;
        /// <summary>
        /// Made by (or because of) the player: something hearers may trace back to them (Rule 5 searches hiding
        /// spots near it). False for world events (the Effigy waking, an eye bursting).
        /// </summary>
        public readonly bool PlayerTrace;

        public NoiseEvent(Vector3 position, float radius, NoiseType type, GameObject source, bool playerTrace = true)
        {
            Position = position;
            Radius = radius;
            Type = type;
            Source = source;
            PlayerTrace = playerTrace;
        }
    }

    /// <summary>
    /// Global bus for gameplay noise. AI hearing subscribes to <see cref="OnNoise"/>;
    /// noise is a logic event, independent of any AudioSource.
    /// </summary>
    public static class NoiseSystem
    {
        public static event Action<NoiseEvent> OnNoise;

        /// <summary>Last few events, for debug drawing.</summary>
        public static NoiseEvent LastEvent { get; private set; }
        public static float LastEventTime { get; private set; } = -999f;

        public static void Emit(Vector3 position, float radius, NoiseType type, GameObject source = null, bool playerTrace = true)
        {
            if (radius <= 0f) return;

            var e = new NoiseEvent(position, radius, type, source, playerTrace);
            LastEvent = e;
            LastEventTime = Time.time;
            OnNoise?.Invoke(e);
        }

        // Statics survive play-mode restarts when domain reload is disabled.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            OnNoise = null;
            LastEventTime = -999f;
        }
    }
}
