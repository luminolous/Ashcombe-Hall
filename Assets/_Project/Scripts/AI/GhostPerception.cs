using System;
using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;

namespace Ashcombe.AI
{
    /// <summary>
    /// Ghost senses. Sight range scales with how lit the player is (Rule 2: "The Bound see only
    /// what the light shows them"); hearing reacts to <see cref="NoiseSystem"/> events (Rule 1).
    /// Perception only reports; <see cref="SuspicionMeter"/> and <see cref="GhostBrain"/> decide.
    /// </summary>
    public class GhostPerception : MonoBehaviour
    {
        [Header("Sight")]
        [Tooltip("Eye transform. Defaults to this transform + eyeHeight.")]
        public Transform eye;
        public float eyeHeight = 2.25f;
        [Tooltip("Sight range against a fully lit player.")]
        public float litViewDistance = 21f;
        [Tooltip("Sight range against a player in total darkness.")]
        public float darkViewDistance = 3.75f;
        [Tooltip("Shapes the light → range curve. >1 makes dim light count for less.")]
        public float lightExponent = 1.5f;
        [Range(10f, 360f)] public float fieldOfView = 110f;
        [Tooltip("Crouching makes the player a smaller silhouette.")]
        [Range(0.3f, 1f)] public float crouchVisibility = 0.8f;
        [Tooltip("Within this distance the ghost senses the player regardless of angle or light.")]
        public float proximityRadius = 1.8f;

        [Header("Hearing")]
        [Tooltip("Scales every noise radius for this ghost (1 = hears exactly the emitted radius).")]
        public float hearingMultiplier = 1f;
        [Tooltip("Radius multiplier when a wall is between the ghost and the noise.")]
        [Range(0f, 1f)] public float wallMuffling = 0.6f;

        /// <summary>Set by the brain: >1 while alert (chasing/searching) widens range and FOV.</summary>
        [NonSerialized] public float alertMultiplier = 1f;

        /// <summary>True this frame if the player is visible.</summary>
        public bool CanSeePlayer { get; private set; }

        /// <summary>0..1, how strongly the player is seen (closer and more central = stronger).</summary>
        public float SightStrength { get; private set; }

        /// <summary>Current sight range against the player's actual light level.</summary>
        public float EffectiveViewDistance { get; private set; }

        public Vector3 LastSeenPosition { get; private set; }
        public float LastSeenTime { get; private set; } = -999f;

        public Vector3 EyePosition => eye != null ? eye.position : transform.position + Vector3.up * eyeHeight;

        /// <summary>Raised when a noise reaches this ghost. Argument: event and 0..1 loudness at the ghost.</summary>
        public event Action<NoiseEvent, float> OnHeardNoise;

        PlayerController m_Player;
        PlayerLightSensor m_PlayerLight;

        void OnEnable() => NoiseSystem.OnNoise += HandleNoise;
        void OnDisable() => NoiseSystem.OnNoise -= HandleNoise;

        void Update()
        {
            if (m_Player == null)
            {
                m_Player = PlayerController.Instance;
                if (m_Player != null) m_PlayerLight = m_Player.GetComponent<PlayerLightSensor>();
            }

            UpdateSight();
        }

        // ---------- Sight ----------

        void UpdateSight()
        {
            CanSeePlayer = false;
            SightStrength = 0f;
            if (m_Player == null) return;

            float light = m_PlayerLight != null ? m_PlayerLight.LightLevel : 1f;
            float range = Mathf.Lerp(darkViewDistance, litViewDistance, Mathf.Pow(Mathf.Clamp01(light), lightExponent));
            if (m_Player.IsCrouching) range *= crouchVisibility;
            range *= alertMultiplier;
            EffectiveViewDistance = range;

            if (m_Player.IsHidden) return;

            Vector3 eyePos = EyePosition;
            Vector3 target = m_Player.ChestPosition;
            Vector3 to = target - eyePos;
            float dist = to.magnitude;

            bool inProximity = HorizontalDistance(transform.position, m_Player.transform.position) <= proximityRadius;
            if (!inProximity)
            {
                if (dist > range) return;
                float halfFov = Mathf.Min(180f, fieldOfView * 0.5f * alertMultiplier);
                if (Vector3.Angle(transform.forward, Flat(to)) > halfFov) return;
            }

            // Visible if the chest is in line of sight, or, standing, the eyes (peeking over cover counts). Crouched
            // behind cover only the chest counts: the head over a crate does not give you away (owner, 2026-10-26).
            if (!HasLineOfSight(eyePos, target) && (m_Player.IsCrouching || !HasLineOfSight(eyePos, m_Player.EyePosition))) return;

            CanSeePlayer = true;
            float closeness = inProximity ? 1f : 1f - dist / range;
            float centred = 1f - Vector3.Angle(transform.forward, Flat(to)) / 180f;
            SightStrength = Mathf.Clamp01(closeness * 0.8f + centred * 0.2f);
            LastSeenPosition = m_Player.transform.position;
            LastSeenTime = Time.time;
        }

        bool HasLineOfSight(Vector3 from, Vector3 to)
        {
            return !Physics.Linecast(from, to, GameLayers.SightBlockerMask, QueryTriggerInteraction.Ignore);
        }

        // ---------- Hearing ----------

        void HandleNoise(NoiseEvent e)
        {
            // Own noises (the Effigy's statue cracking is made by its awakener, its parent) are not news.
            if (e.Source != null && (e.Source == gameObject || transform.IsChildOf(e.Source.transform) || e.Source.transform.IsChildOf(transform)))
                return;

            float radius = e.Radius * hearingMultiplier;
            float dist = Vector3.Distance(transform.position, e.Position);
            if (dist > radius) return; // no way round is shorter than the straight line

            // How far the sound really travels: straight on with a clear line; otherwise the shorter of going round
            // along the floor (through doorways and corridors, 2026-10-21: rooms are big since the map was scaled)
            // and going through the walls (muffled = as if farther).
            float heardAt = dist;
            Vector3 earPos = EyePosition;
            Vector3 noisePos = e.Position + Vector3.up * 0.3f;
            if (!HasLineOfSight(earPos, noisePos))
                heardAt = Mathf.Min(dist / Mathf.Max(0.01f, wallMuffling), WalkingDistance(transform.position, e.Position, radius));
            if (heardAt > radius) return;

            float loudness = 1f - heardAt / radius;
            OnHeardNoise?.Invoke(e, loudness);
        }

        static UnityEngine.AI.NavMeshPath s_Path;

        /// <summary>Length of the walk between two points on the NavMesh (infinite when there is none, or past <paramref name="cutoff"/>).</summary>
        static float WalkingDistance(Vector3 from, Vector3 to, float cutoff)
        {
            if (!UnityEngine.AI.NavMesh.SamplePosition(from, out var a, 2.5f, UnityEngine.AI.NavMesh.AllAreas)) return float.PositiveInfinity;
            if (!UnityEngine.AI.NavMesh.SamplePosition(to, out var b, 2.5f, UnityEngine.AI.NavMesh.AllAreas)) return float.PositiveInfinity;
            s_Path ??= new UnityEngine.AI.NavMeshPath();
            if (!UnityEngine.AI.NavMesh.CalculatePath(a.position, b.position, UnityEngine.AI.NavMesh.AllAreas, s_Path) ||
                s_Path.status != UnityEngine.AI.NavMeshPathStatus.PathComplete) return float.PositiveInfinity;
            float length = 0f;
            var corners = s_Path.corners;
            for (int i = 1; i < corners.Length && length <= cutoff; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
            return length;
        }

        // ---------- Helpers ----------

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }

        static float HorizontalDistance(Vector3 a, Vector3 b) => Flat(a - b).magnitude;

        // ---------- Gizmos ----------

        /// <summary>
        /// Selected in the Scene view (Edit or Play): the view cone at the dark range (blue) and the lit range
        /// (yellow), the touch range (white circle). A blind sensor (the Effigy) shows only the touch range.
        /// </summary>
        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 1f, 1f, 0.7f);
            DrawCircle(transform.position + Vector3.up * 0.05f, proximityRadius);
            if (litViewDistance <= 0f && darkViewDistance <= 0f) return;
            DrawViewCone(new Color(0.35f, 0.55f, 1f), darkViewDistance);
            DrawViewCone(new Color(1f, 0.85f, 0.3f), litViewDistance);
        }

        /// <summary>The horizontal view cone from the eye, <paramref name="range"/> long (also used by debug views).</summary>
        public void DrawViewCone(Color color, float range)
        {
            if (range <= 0f) return;
            Gizmos.color = color;
            float half = Mathf.Min(180f, fieldOfView * 0.5f * alertMultiplier);
            Vector3 eyePos = EyePosition;
            Vector3 prev = eyePos;
            const int seg = 20;
            for (int i = 0; i <= seg; i++)
            {
                float a = Mathf.Lerp(-half, half, i / (float)seg);
                Vector3 point = eyePos + Quaternion.Euler(0f, a, 0f) * Flat(transform.forward).normalized * range;
                if (i == 0 || i == seg) Gizmos.DrawLine(eyePos, point);
                if (i > 0) Gizmos.DrawLine(prev, point);
                prev = point;
            }
        }

        static void DrawCircle(Vector3 centre, float radius)
        {
            if (radius <= 0f) return;
            Vector3 prev = centre + Vector3.forward * radius;
            for (int i = 1; i <= 32; i++)
            {
                float a = i / 32f * Mathf.PI * 2f;
                Vector3 p = centre + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * radius;
                Gizmos.DrawLine(prev, p);
                prev = p;
            }
        }
    }
}
