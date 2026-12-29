using System;
using System.Collections.Generic;
using Ashcombe.Core;
using Ashcombe.World;
using UnityEngine;

namespace Ashcombe.AI
{
    /// <summary>
    /// AI Director beat: after <see cref="wakeAfterSeconds"/> one random statue in the room of figures comes alive.
    /// The statue vanishes from its spot and the <see cref="effigy"/> (a blind, sound-hunting mob without a patrol
    /// route) takes its place. Call <see cref="WakeNow"/> to trigger it early (e.g. when the Book is taken).
    /// After <see cref="empowerAfterSeconds"/> it grows stronger: faster and sharper-eared (<see cref="EmpowerNow"/>).
    /// </summary>
    public class EffigyAwakener : MonoBehaviour
    {
        [Tooltip("The mob that wakes. Kept inactive until then.")]
        public GhostBrain effigy;
        [Tooltip("Candidate statues; one is picked at random.")]
        public List<GameObject> statues = new List<GameObject>();
        public float wakeAfterSeconds = 180f; // owner: minute 3
        [Tooltip("Seconds from the start of the level until it grows stronger (wakes first if still asleep).")]
        public float empowerAfterSeconds = 600f; // owner: minute 10
        public float empowerSpeedMultiplier = 1.35f;
        public float empowerHearingMultiplier = 1.5f;
        [Tooltip("Noise made where the statue cracks loose (ghosts hear it too).")]
        public float wakeNoiseRadius = 18f;

        public AudioSource wakeAudio;
        [Tooltip("Dust cloud where the statue cracks loose.")]
        public Material dustMaterial;
        [Tooltip("Stone chips flying off the statue.")]
        public Material rubbleMaterial;
        [Tooltip("Seconds it stands roaring before it hunts.")]
        public float roarSeconds = 2.1f;

        public bool IsAwake { get; private set; }
        public bool IsEmpowered { get; private set; }
        public float SecondsUntilWake => IsAwake ? 0f : Mathf.Max(0f, wakeAfterSeconds - (Time.time - m_StartTime));
        public float SecondsUntilEmpower => IsEmpowered ? 0f : Mathf.Max(0f, empowerAfterSeconds - (Time.time - m_StartTime));
        /// <summary>Seconds since the level started (the Effigy's own clock; checkpoints restore it).</summary>
        public float Elapsed => Time.time - m_StartTime;

        public static event Action<EffigyAwakener> Awakened;
        public static event Action<EffigyAwakener> Empowered;

        float m_StartTime;

        [Tooltip("The Effigy opens wardrobes only if the player's last sound came from this close (owner, 2026-10-26).")]
        public float wardrobeHearingRange = 5f;

        void Start()
        {
            m_StartTime = Time.time;
            if (effigy != null) effigy.wardrobeHearingRange = wardrobeHearingRange;
            if (effigy != null) effigy.gameObject.SetActive(false);
        }

        void Update()
        {
            float elapsed = Time.time - m_StartTime;
            if (!IsAwake && elapsed >= wakeAfterSeconds) RequestWake();
            if (!IsEmpowered && elapsed >= empowerAfterSeconds) EmpowerNow();
        }

        /// <summary>Checkpoint restore: resume the clock and bring the Effigy back to the saved phase.</summary>
        public void RestoreTimeline(float elapsed, bool awake, bool empowered)
        {
            m_StartTime = Time.time - elapsed;
            if (awake) WakeNow();
            if (empowered) EmpowerNow();
        }

        /// <summary>Faster and sharper-eared from now on.</summary>
        public void EmpowerNow()
        {
            if (IsEmpowered || effigy == null) return;
            if (!IsAwake) WakeNow();
            IsEmpowered = true;

            float k = empowerSpeedMultiplier;
            effigy.patrolSpeed *= k;
            effigy.investigateSpeed *= k;
            effigy.searchSpeed *= k;
            effigy.chaseSpeed *= k;
            effigy.returnSpeed *= k;
            effigy.alertRunSpeed *= k;
            if (effigy.Agent != null) effigy.Agent.speed *= k;
            var perception = effigy.GetComponent<GhostPerception>();
            if (perception != null) perception.hearingMultiplier *= empowerHearingMultiplier;
            var anim = effigy.GetComponentInChildren<Animator>();
            if (anim != null) anim.speed *= Mathf.Lerp(1f, k, 0.6f);

            NoiseSystem.Emit(effigy.transform.position, wakeNoiseRadius, NoiseType.Puzzle, gameObject, playerTrace: false);
            Empowered?.Invoke(this);
            Debug.Log("[Ashcombe] The Effigy grows stronger.");
        }

        GameObject m_Selected;

        [ContextMenu("Preview Effigy Awakening (Play Mode)")]
        public void RequestWake()
        {
            if (!Application.isPlaying || IsAwake || effigy == null || m_Selected != null) return;
            statues.RemoveAll(s => !s || !s.activeInHierarchy);
            if (!Checkpoint.Restoring && statues.Count > 0 && CutsceneDirector.Instance != null)
            {
                m_Selected = statues[UnityEngine.Random.Range(0, statues.Count)];
                if (CutsceneDirector.Instance.PlayEffigy(this, m_Selected.transform)) return;
            }
            WakeNow();
        }

        public void WakeNow()
        {
            if (IsAwake || effigy == null) return;
            IsAwake = true;

            statues.RemoveAll(s => s == null || !s.activeInHierarchy);
            Transform from = transform;
            Vector3 spot = transform.position;
            if (statues.Count > 0)
            {
                var statue = m_Selected && m_Selected.activeInHierarchy
                    ? m_Selected : statues[UnityEngine.Random.Range(0, statues.Count)];
                m_Selected = null;
                from = statue.transform;
                // It steps down in front of its plinth; the empty plinth is the tell.
                Vector3 ahead = from.position + Vector3.ProjectOnPlane(from.forward, Vector3.up).normalized * 1.3f;
                spot = UnityEngine.AI.NavMesh.SamplePosition(ahead, out var hit, 2.5f, UnityEngine.AI.NavMesh.AllAreas) ? hit.position : from.position;
                StatueBurst.Spawn(from.position, 2.9f, dustMaterial, rubbleMaterial);
                statue.SetActive(false);
            }
            else spot = from.position;

            effigy.transform.SetPositionAndRotation(spot, Quaternion.Euler(0f, from.eulerAngles.y, 0f));
            effigy.gameObject.SetActive(true);
            if (!Checkpoint.Restoring)
            {
                effigy.HoldUntil = Time.time + roarSeconds;
                var mob = effigy.GetComponent<MobAnimator>();
                if (mob != null) mob.Roar();
            }

            if (wakeAudio != null) wakeAudio.Play();
            NoiseSystem.Emit(from.position, wakeNoiseRadius, NoiseType.Puzzle, gameObject, playerTrace: false);
            Awakened?.Invoke(this);
            Debug.Log($"[Ashcombe] The Effigy has woken at {from.position}.");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Awakened = null;
            Empowered = null;
        }
    }
}
