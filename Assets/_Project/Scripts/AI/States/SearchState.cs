using System.Collections.Generic;
using Ashcombe.World;
using UnityEngine;
using UnityEngine.AI;

namespace Ashcombe.AI.States
{
    /// <summary>
    /// Rule 5 is a lie: "When they lose you, they search the places nearest to where they saw
    /// you last" (Note 2). The ghost first opens the hiding spots closest to the last known
    /// position, then looks around and sweeps random reachable points. Alert: sees further and
    /// grows suspicious faster. Ends by returning to patrol.
    /// </summary>
    public class SearchState : GhostState
    {
        public SearchState(GhostBrain brain) : base(brain) { }

        public override GhostStateId Id => GhostStateId.Search;
        public override float SenseMultiplier => 1.25f;
        public override float SuspicionGainMultiplier => 1.75f;

        const float k_InitialLookTime = 3f;
        const float k_LookPerPoint = 1.8f;
        const float k_OpenSpotTime = 1.2f;

        enum Phase
        {
            GoToSpot,
            OpenSpot,
            LookAround,
            Moving,
            Looking
        }

        /// <summary>The hiding spot being checked, for debug display.</summary>
        public HidingSpot CurrentSpot { get; private set; }

        readonly Queue<HidingSpot> m_Spots = new Queue<HidingSpot>();
        readonly List<(HidingSpot spot, float score)> m_Candidates = new List<(HidingSpot, float)>();
        Phase m_Phase;
        float m_PhaseStart;
        float m_BaseYaw;
        float m_EnterStimulusTime;

        public override void Enter()
        {
            Brain.Stop();
            m_EnterStimulusTime = Suspicion.LastStimulusTime;

            // Keep the ghost uneasy for the whole search, so a glimpse escalates quickly.
            Suspicion.Set(Mathf.Max(Suspicion.Value, Brain.suspiciousThreshold + 10f));

            m_Spots.Clear();
            if (Brain.SearchHidingSpots) QueueNearestSpots();
            if (!NextSpot()) StartLook(Phase.LookAround);
        }

        public override void Exit() => CurrentSpot = null;

        public override void Tick()
        {
            if (TimeInState >= Brain.SearchTime && m_Phase != Phase.OpenSpot)
            {
                Brain.ChangeState(GhostStateId.Return);
                return;
            }

            // A fresh noise elsewhere: go check it.
            if (Suspicion.LastStimulusTime > m_EnterStimulusTime + 0.5f && !Suspicion.LastStimulusWasSight
                && Vector3.Distance(Suspicion.StimulusPosition, Brain.SearchCenter) > 2f)
            {
                Brain.ChangeState(GhostStateId.Investigate);
                return;
            }

            switch (m_Phase)
            {
                case Phase.GoToSpot:
                    if (Brain.HasArrived(0.3f))
                    {
                        m_Phase = Phase.OpenSpot;
                        m_PhaseStart = Time.time;
                        Brain.Stop();
                    }
                    break;

                case Phase.OpenSpot:
                    Brain.FaceTowards(CurrentSpot.InsidePosition);
                    if (Time.time - m_PhaseStart >= k_OpenSpotTime)
                    {
                        if (CurrentSpot.Search() != null)
                        {
                            Brain.ChangeState(GhostStateId.Caught);
                            return;
                        }
                        if (!NextSpot()) StartLook(Phase.LookAround);
                    }
                    break;

                case Phase.LookAround:
                    Brain.LookAround(m_BaseYaw, Time.time - m_PhaseStart, 120f, k_InitialLookTime);
                    if (Time.time - m_PhaseStart >= k_InitialLookTime) MoveToNextPoint();
                    break;

                case Phase.Moving:
                    if (Brain.HasArrived()) StartLook(Phase.Looking);
                    break;

                case Phase.Looking:
                    Brain.LookAround(m_BaseYaw, Time.time - m_PhaseStart, 80f, k_LookPerPoint);
                    if (Time.time - m_PhaseStart >= k_LookPerPoint) MoveToNextPoint();
                    break;
            }

            // Seeing the player while searching keeps the stimulus fresh.
            if (Perception.CanSeePlayer) Brain.LastKnownPosition = Perception.LastSeenPosition;
        }

        void QueueNearestSpots()
        {
            m_Spots.Clear();
            m_Candidates.Clear();

            Vector3 lkp = Brain.LastKnownPosition;
            bool checkNav = Brain.Agent != null && Brain.Agent.isOnNavMesh;
            float maxPathLen = Brain.hidingSpotSearchRadius * 2.2f;
            var path = checkNav ? new NavMeshPath() : null;

            foreach (var spot in HidingSpot.All)
            {
                if (spot == null) continue;
                Vector3 sp = spot.SearchPosition;
                float direct = Vector3.Distance(sp, lkp);
                if (direct > Brain.hidingSpotSearchRadius) continue;

                float score = direct;
                if (checkNav)
                {
                    Vector3 target = NavMesh.SamplePosition(sp, out NavMeshHit hit, 2f, NavMesh.AllAreas) ? hit.position : sp;
                    if (!Brain.Agent.CalculatePath(target, path) || path.status != NavMeshPathStatus.PathComplete)
                        continue; // unreachable (e.g. behind a locked door)

                    float pathLen = PathLength(path);
                    if (pathLen > maxPathLen)
                        continue; // behind a wall in a distant wing
                    score = direct + pathLen * 0.25f;
                }
                m_Candidates.Add((spot, score));
            }

            m_Candidates.Sort((a, b) => a.score.CompareTo(b.score));

            for (int i = 0; i < m_Candidates.Count && i < Brain.WardrobesToCheck; i++)
                m_Spots.Enqueue(m_Candidates[i].spot);
        }

        static float PathLength(NavMeshPath path)
        {
            var corners = path.corners;
            if (corners == null || corners.Length < 2) return 0f;
            float sum = 0f;
            for (int i = 1; i < corners.Length; i++)
                sum += Vector3.Distance(corners[i - 1], corners[i]);
            return sum;
        }

        bool NextSpot()
        {
            while (m_Spots.Count > 0)
            {
                CurrentSpot = m_Spots.Dequeue();
                if (CurrentSpot == null) continue;
                Brain.MoveTo(CurrentSpot.SearchPosition, Brain.searchSpeed);
                m_Phase = Phase.GoToSpot;
                m_PhaseStart = Time.time;
                return true;
            }

            CurrentSpot = null;
            return false;
        }

        void StartLook(Phase phase)
        {
            m_Phase = phase;
            m_PhaseStart = Time.time;
            m_BaseYaw = Brain.transform.eulerAngles.y;
            Brain.Stop();
        }

        void MoveToNextPoint()
        {
            Brain.RandomNavPoint(Brain.SearchCenter, Brain.SearchArea, out Vector3 point);
            Brain.MoveTo(point, Brain.searchSpeed);
            m_Phase = Phase.Moving;
            m_PhaseStart = Time.time;
        }
    }
}
