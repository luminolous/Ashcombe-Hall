using UnityEngine;

namespace Ashcombe.AI.States
{
    /// <summary>Walk the route, pausing at each waypoint to look around.</summary>
    public class PatrolState : GhostState
    {
        public PatrolState(GhostBrain brain) : base(brain) { }

        public override GhostStateId Id => GhostStateId.Patrol;

        bool m_Waiting;
        float m_WaitUntil;
        float m_WaitStart;
        float m_BaseYaw;

        public override void Enter()
        {
            m_Waiting = false;
            GoToCurrentPoint();
        }

        public override void Tick()
        {
            if (BecameSuspicious()) return;

            var route = Brain.route;
            if ((route == null || route.Count == 0) && Brain.roam)
            {
                Roam();
                return;
            }
            if (route == null || route.Count == 0)
            {
                // No route: stand guard and look around.
                if (!m_Waiting)
                {
                    m_Waiting = true;
                    m_WaitStart = Time.time;
                    m_BaseYaw = Brain.transform.eulerAngles.y;
                }
                Brain.LookAround(m_BaseYaw, Time.time - m_WaitStart);
                return;
            }

            if (!m_Waiting)
            {
                if (!Brain.HasArrived()) return;
                m_Waiting = true;
                m_WaitStart = Time.time;
                m_WaitUntil = Time.time + route.GetWait(Brain.PatrolIndex);
                m_BaseYaw = Brain.transform.eulerAngles.y;
                Brain.Stop();
                return;
            }

            Brain.LookAround(m_BaseYaw, Time.time - m_WaitStart, 45f, 4f);

            if (Time.time >= m_WaitUntil)
            {
                Brain.PatrolIndex = route.Next(Brain.PatrolIndex, ref Brain.PatrolDirection);
                m_Waiting = false;
                GoToCurrentPoint();
            }
        }

        /// <summary>
        /// No patrol route: drift toward where the player was last heard (recent trace), otherwise wander to random
        /// reachable spots, pausing to listen at each.
        /// </summary>
        void Roam()
        {
            if (!m_Waiting)
            {
                if (Brain.Agent.pathPending || (Brain.Agent.hasPath && !Brain.HasArrived())) return;
                m_Waiting = true;
                m_WaitStart = Time.time;
                m_WaitUntil = Time.time + Brain.roamPause;
                m_BaseYaw = Brain.transform.eulerAngles.y;
                Brain.Stop();
                return;
            }

            Brain.LookAround(m_BaseYaw, Time.time - m_WaitStart, 60f, 3f);
            if (Time.time < m_WaitUntil) return;

            bool recentTrace = Suspicion.LastStimulusIsPlayerTrace && Time.time - Suspicion.LastStimulusTime < Brain.roamMemory;
            Vector3 centre = recentTrace ? Suspicion.StimulusPosition : Brain.transform.position;
            float radius = recentTrace ? Brain.roamRadius * 0.5f : Brain.roamRadius;
            if (Brain.RandomNavPoint(centre, radius, out Vector3 target))
                Brain.MoveTo(target, Brain.patrolSpeed);
            m_Waiting = false;
        }

        void GoToCurrentPoint()
        {
            var route = Brain.route;
            if (route == null || route.Count == 0) return;
            Brain.PatrolIndex = Mathf.Clamp(Brain.PatrolIndex, 0, route.Count - 1);
            Brain.MoveTo(route.GetPosition(Brain.PatrolIndex), Brain.patrolSpeed);
        }
    }
}
