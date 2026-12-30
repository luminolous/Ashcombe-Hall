using System;
using System.Collections.Generic;
using Ashcombe.AI.States;
using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;
using UnityEngine.AI;

namespace Ashcombe.AI
{
    public enum GhostStateId
    {
        Patrol,
        Suspicious,
        Investigate,
        Chase,
        Search,
        Return,
        Caught
    }

    /// <summary>
    /// Finite state machine for a Bound servant:
    /// Patrol → Suspicious (stop, turn) → Investigate (walk to stimulus) → Search (look around)
    /// → Return → Patrol, with Chase whenever suspicion fills and Caught on contact.
    /// Holds shared context (agent, senses, route) and movement helpers used by the states.
    /// </summary>
    [DefaultExecutionOrder(10)]
    [RequireComponent(typeof(NavMeshAgent), typeof(GhostPerception), typeof(SuspicionMeter))]
    public class GhostBrain : MonoBehaviour
    {
        /// <summary>All active ghosts, for Shared Alert and the AI Director.</summary>
        public static readonly List<GhostBrain> All = new List<GhostBrain>();

        [Header("Route")]
        public PatrolRoute route;

        [Header("Roaming (no route)")]
        [Tooltip("Without a patrol route: wander instead of standing guard (the Effigy).")]
        public bool roam;
        public float roamRadius = 18f;
        public float roamPause = 2.5f;
        [Tooltip("Seconds a heard player trace keeps pulling the wandering toward it.")]
        public float roamMemory = 45f;

        [Header("Speeds (m/s)")]
        public float patrolSpeed = 1.8f;
        public float investigateSpeed = 1.65f;
        public float searchSpeed = 2.4f;
        public float chaseSpeed = 5.4f;
        public float returnSpeed = 1.95f;
        public float alertRunSpeed = 4.2f;
        [Tooltip("Degrees per second when turning to face something while standing.")]
        public float turnSpeed = 200f;

        [Header("Thresholds")]
        [Tooltip("Suspicion that makes the ghost stop and turn toward the stimulus.")]
        public float suspiciousThreshold = 25f;
        [Tooltip("Below this the ghost gives up investigating.")]
        public float calmThreshold = 8f;

        [Header("Timings")]
        [Tooltip("How long the ghost stops and stares before walking toward the stimulus.")]
        public float stareTime = 1.6f;
        public float searchDuration = 15f;
        public float searchRadius = 9f;
        public float shortSearchDuration = 7f;
        public float shortSearchRadius = 4.5f;
        [Tooltip("Hiding spots within this distance of the last known position get opened first (Rule 5 is a lie).")]
        public float hidingSpotSearchRadius = 9f;
        public int maxHidingSpotsToCheck = 2;

        [Header("Wardrobes (owner, 2026-10-26)")]
        [Tooltip("Volac: wardrobes are opened only after actually seeing the player vanish (then every one near), never for a sound.")]
        public bool wardrobesNeedSight;
        [Tooltip("Hearing-only hunters (the Effigy): open wardrobes only if the player's last sound came from this close. 0 = any player trace.")]
        public float wardrobeHearingRange;
        [Tooltip("Seconds a lost sighting still counts as 'saw them vanish'.")]
        public float sawVanishMemory = 10f;

        [Header("Catch")]
        public float catchDistance = 1.5f;

        public GhostStateId CurrentStateId => m_Current != null ? m_Current.Id : GhostStateId.Patrol;
        public GhostState CurrentState => m_Current;

        public NavMeshAgent Agent { get; private set; }
        public GhostPerception Perception { get; private set; }
        public SuspicionMeter Suspicion { get; private set; }
        public PlayerController Player => PlayerController.Instance;

        /// <summary>Best guess of where the player is, from the last sight or heard noise.</summary>
        public Vector3 LastKnownPosition { get; set; }

        /// <summary>Patrol progress, kept across interruptions so Return resumes the route.</summary>
        public int PatrolIndex { get; set; }
        public int PatrolDirection = 1;

        /// <summary>Search parameters for the next Search state.</summary>
        public Vector3 SearchCenter { get; set; }
        public float SearchTime { get; set; }
        public float SearchArea { get; set; }

        /// <summary>Whether the next Search opens nearby hiding spots (only when chasing a player trace).</summary>
        public bool SearchHidingSpots { get; set; }

        public event Action<GhostStateId, GhostStateId> OnStateChanged;

        readonly Dictionary<GhostStateId, GhostState> m_States = new Dictionary<GhostStateId, GhostState>();
        GhostState m_Current;

        void Awake()
        {
            Agent = GetComponent<NavMeshAgent>();
            Perception = GetComponent<GhostPerception>();
            Suspicion = GetComponent<SuspicionMeter>();

            Register(new PatrolState(this));
            Register(new SuspiciousState(this));
            Register(new InvestigateState(this));
            Register(new ChaseState(this));
            Register(new SearchState(this));
            Register(new ReturnState(this));
            Register(new CaughtState(this));
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void Start()
        {
            // NavMesh may be baked at runtime after the agent was enabled; snap onto it.
            if (!Agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3f, NavMesh.AllAreas))
                Agent.Warp(hit.position);

            if (route != null && route.Count > 0) PatrolIndex = route.NearestIndex(transform.position);
            ChangeState(GhostStateId.Patrol);
        }

        void Update()
        {
            if (m_Current == null) return;

            if (m_Current.Id != GhostStateId.Caught)
            {
                // Cutscene active: freeze movement and block catches completely.
                if (CutsceneDirector.IsPlaying)
                {
                    PauseMovement();
                    return;
                }

                if (CanCatchPlayer())
                {
                    ChangeState(GhostStateId.Caught);
                    return;
                }

                // Held in place (the Effigy roaring as it wakes): it can still catch, but doesn't move or decide.
                if (Time.time < HoldUntil)
                {
                    PauseMovement();
                    return;
                }

                ResumeMovement();

                if (m_Current.Id != GhostStateId.Chase && Suspicion.IsFull)
                {
                    ChangeState(GhostStateId.Chase);
                    return;
                }
            }

            m_Current.Tick();
        }

        void Register(GhostState state) => m_States[state.Id] = state;

        public void ChangeState(GhostStateId id)
        {
            GhostStateId previous = CurrentStateId;
            m_Current?.Exit();
            m_Current = m_States[id];
            m_Current.EnterTime = Time.time;

            Perception.alertMultiplier = m_Current.SenseMultiplier;
            Suspicion.gainMultiplier = m_Current.SuspicionGainMultiplier;

            GhostState entered = m_Current;
            entered.Enter();
            // Enter may immediately redirect to another state; that call already reported itself.
            if (m_Current != entered) return;
            OnStateChanged?.Invoke(previous, id);
        }

        bool CanCatchPlayer()
        {
            var player = Player;
            if (player == null || player.IsHidden || !Perception.CanSeePlayer) return false;
            Vector3 d = player.transform.position - transform.position;
            d.y = 0f;
            return d.magnitude <= catchDistance;
        }

        // ---------- External stimuli ----------

        /// <summary>
        /// Shared Alert: another sentry reports the player at <paramref name="position"/>.
        /// The ghost hurries there and searches (Rule 3).
        /// </summary>
        public void ReceiveAlert(Vector3 position)
        {
            if (CurrentStateId == GhostStateId.Chase || CurrentStateId == GhostStateId.Caught) return;
            Suspicion.ForceStimulus(position, 90f);
            LastKnownPosition = position;
            ChangeState(GhostStateId.Investigate);
            ((InvestigateState)m_States[GhostStateId.Investigate]).Hurry = true;
            MoveTo(position, alertRunSpeed);
        }

        /// <summary>Until this time a Watcher has the player marked: Chase follows them even out of sight.</summary>
        public float HuntUntil { get; private set; } = -999f;
        public bool IsHunting => Time.time < HuntUntil;

        /// <summary>
        /// Watcher's scream for an eye: chase the player straight away and keep tracking them for
        /// <paramref name="seconds"/> (Rule 3, sharpened in the 2026-10-20 redesign).
        /// </summary>
        public void Hunt(Vector3 position, float seconds)
        {
            if (CurrentStateId == GhostStateId.Caught) return;
            HuntUntil = Time.time + seconds;
            Suspicion.ForceStimulus(position, SuspicionMeter.Max);
            LastKnownPosition = position;
            if (CurrentStateId != GhostStateId.Chase) ChangeState(GhostStateId.Chase);
        }

        // ---------- Movement helpers (used by states) ----------

        /// <summary>Until this time (Time.time) the brain stands still: the Effigy's roar when it wakes.</summary>
        [NonSerialized] public float HoldUntil;

        /// <summary>Set by <see cref="ConfinedPatrol"/>: targets outside this box are pulled back inside it.</summary>
        [NonSerialized] public Bounds? confineArea;

        public void MoveTo(Vector3 position, float speed)
        {
            if (!Agent.isOnNavMesh) return;
            if (confineArea.HasValue)
            {
                Bounds c = confineArea.Value;
                position.x = Mathf.Clamp(position.x, c.min.x, c.max.x);
                position.z = Mathf.Clamp(position.z, c.min.z, c.max.z);
            }
            Agent.isStopped = false;
            m_StoppedByState = false;
            Agent.updateRotation = true;
            Agent.speed = speed;
            if (NavMesh.SamplePosition(position, out NavMeshHit hit, 2f, NavMesh.AllAreas))
                Agent.SetDestination(hit.position);
            else
                Agent.SetDestination(position);
        }

        bool m_Paused;
        bool m_StoppedByState;

        /// <summary>
        /// Freeze in place but keep the path (cutscenes, <see cref="HoldUntil"/>). Clearing it like <see cref="Stop"/>
        /// made <see cref="HasArrived"/> true afterwards: a Volac on its way to a wardrobe opened it from across the room.
        /// </summary>
        void PauseMovement()
        {
            m_Paused = true;
            if (!Agent.isOnNavMesh) return;
            Agent.isStopped = true;
            Agent.velocity = Vector3.zero;
        }

        /// <summary>Walk on after a pause, unless the state itself had stopped.</summary>
        void ResumeMovement()
        {
            if (!m_Paused) return;
            m_Paused = false;
            if (Agent.isOnNavMesh) Agent.isStopped = m_StoppedByState;
        }

        public void Stop()
        {
            m_StoppedByState = true;
            if (!Agent.isOnNavMesh) return;
            Agent.isStopped = true;
            Agent.ResetPath();
            Agent.velocity = Vector3.zero;
        }

        public bool HasArrived(float tolerance = 0.25f)
        {
            if (!Agent.isOnNavMesh || Agent.pathPending) return false;
            if (Agent.pathStatus == NavMeshPathStatus.PathInvalid) return true;
            return Agent.remainingDistance <= Agent.stoppingDistance + tolerance;
        }

        /// <summary>Turn in place toward a point. Returns true when facing it.</summary>
        public bool FaceTowards(Vector3 point, float degreesPerSecond = -1f)
        {
            Agent.updateRotation = false;
            Vector3 dir = point - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return true;

            float speed = degreesPerSecond > 0f ? degreesPerSecond : turnSpeed;
            Quaternion target = Quaternion.LookRotation(dir);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, speed * Time.deltaTime);
            return Quaternion.Angle(transform.rotation, target) < 3f;
        }

        /// <summary>Sweep the gaze left and right around <paramref name="baseYaw"/>.</summary>
        public void LookAround(float baseYaw, float elapsed, float amplitude = 70f, float period = 3f)
        {
            Agent.updateRotation = false;
            float yaw = baseYaw + Mathf.Sin(elapsed / period * Mathf.PI * 2f) * amplitude;
            Quaternion target = Quaternion.Euler(0f, yaw, 0f);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * Time.deltaTime);
        }

        public bool RandomNavPoint(Vector3 center, float radius, out Vector3 point)
        {
            for (int i = 0; i < 10; i++)
            {
                Vector2 r = UnityEngine.Random.insideUnitCircle * radius;
                Vector3 candidate = center + new Vector3(r.x, 0f, r.y);
                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
                {
                    // Only points actually reachable from here.
                    var path = new NavMeshPath();
                    if (Agent.CalculatePath(hit.position, path) && path.status == NavMeshPathStatus.PathComplete)
                    {
                        point = hit.position;
                        return true;
                    }
                }
            }

            point = center;
            return false;
        }

        /// <summary>Back on duty at <paramref name="position"/> with a calm mind (respawned eyes).</summary>
        public void Respawn(Vector3 position, float yaw)
        {
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (NavMesh.SamplePosition(position, out NavMeshHit hit, 3f, NavMesh.AllAreas)) position = hit.position;
            if (Agent.isOnNavMesh) Agent.Warp(position);
            else transform.position = position;
            Suspicion.Set(0f);
            WardrobeVoiceHeardUntil = -999f;
            PatrolDirection = 1;
            if (route != null && route.Count > 0) PatrolIndex = route.NearestIndex(position);
            ChangeState(GhostStateId.Patrol);
        }

        /// <summary>Until this time the enemy clearly heard a player voice coming from inside a wardrobe (mic > threshold).</summary>
        public float WardrobeVoiceHeardUntil { get; private set; } = -999f;
        public bool HeardWardrobeVoice => Time.time <= WardrobeVoiceHeardUntil;

        /// <summary>
        /// Called by <see cref="PlayerMicrophone"/> when a voice spike from inside a wardrobe reaches this enemy:
        /// allows both Volac and Effigy to open the wardrobe upon arrival (or immediately if already searching nearby).
        /// </summary>
        public void MarkWardrobeVoiceHeard(Vector3 wardrobePos, float memorySeconds = 12f)
        {
            if (CurrentStateId == GhostStateId.Caught) return;
            WardrobeVoiceHeardUntil = Time.time + Mathf.Max(2f, memorySeconds);
            LastKnownPosition = wardrobePos;
            SearchHidingSpots = true;

            // Ensure even a brief mic spike raises enough suspicion to investigate the wardrobe.
            if (Suspicion != null)
                Suspicion.AddExternal(Mathf.Max(0f, suspiciousThreshold + 18f - Suspicion.Value), Suspicion.noiseCap, wardrobePos, playerTrace: true);

            // If already searching without opening a spot yet, either open immediately (if right outside) or hurry over.
            if (CurrentStateId == GhostStateId.Search && m_Current is SearchState search && search.CurrentSpot == null)
            {
                if (Vector3.Distance(transform.position, wardrobePos) <= 4f)
                    BeginSearch(wardrobePos, Mathf.Max(shortSearchDuration, 10f), shortSearchRadius, checkHidingSpots: true);
                else
                    ChangeState(GhostStateId.Investigate);
            }
        }

        public void BeginSearch(Vector3 center, float duration, float radius, bool checkHidingSpots)
        {
            SearchCenter = center;
            SearchTime = duration;
            SearchArea = radius;
            SearchHidingSpots = checkHidingSpots && MayOpenWardrobes();
            ChangeState(GhostStateId.Search);
        }

        /// <summary>The player was in sight a moment ago and is gone: they hid nearby.</summary>
        public bool SawPlayerVanish => Time.time - Perception.LastSeenTime <= sawVanishMemory;

        bool MayOpenWardrobes()
        {
            if (HeardWardrobeVoice) return true;
            if (wardrobesNeedSight) return SawPlayerVanish;
            if (wardrobeHearingRange > 0f)
                return SawPlayerVanish || (Suspicion.LastStimulusIsPlayerTrace && Suspicion.StimulusDistance <= wardrobeHearingRange);
            return true;
        }

        /// <summary>Wardrobes a search opens: every one near for a Volac that saw the player vanish, else the nearest few.</summary>
        public int WardrobesToCheck => wardrobesNeedSight ? int.MaxValue : maxHidingSpotsToCheck;

        float m_CallSearchSeconds = -1f;

        /// <summary>
        /// A Watcher's scream (owner, 2026-10-26): come to the Watcher, look around for <paramref name="searchSeconds"/>,
        /// then back to the round. No chase unless the player is actually seen there.
        /// </summary>
        public void AnswerCall(Vector3 position, float searchSeconds)
        {
            if (CurrentStateId == GhostStateId.Chase || CurrentStateId == GhostStateId.Caught) return;
            m_CallSearchSeconds = searchSeconds;
            ReceiveAlert(position);
        }

        /// <summary>The search length after an alert: a Watcher's call sets its own once.</summary>
        public float TakeAlertSearchSeconds()
        {
            float s = m_CallSearchSeconds > 0f ? m_CallSearchSeconds : searchDuration;
            m_CallSearchSeconds = -1f;
            return s;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();
    }
}
