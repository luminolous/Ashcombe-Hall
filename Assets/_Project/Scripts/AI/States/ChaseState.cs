using Ashcombe.Core;
using UnityEngine;

namespace Ashcombe.AI.States
{
    /// <summary>
    /// Full detection. Run at the player while visible; when sight is broken, run to the last
    /// known position and search there. Breaking line of sight is the way out (Note 1:
    /// "it lost me only when the wall stood between us").
    /// </summary>
    public class ChaseState : GhostState
    {
        public ChaseState(GhostBrain brain) : base(brain) { }

        public override GhostStateId Id => GhostStateId.Chase;
        public override float SenseMultiplier => 1.5f;

        const float k_RepathInterval = 0.2f;
        float m_NextRepath;

        public override void Enter()
        {
            GameEvents.RaiseChaseStarted(Brain);
            m_NextRepath = 0f;
            Brain.LastKnownPosition = Suspicion.StimulusPosition;
        }

        public override void Tick()
        {
            if (Brain.IsHunting && Brain.Player != null && !Brain.Player.IsHidden)
            {
                // Marked by a Watcher: they know where the player is until the mark fades (hiding still works).
                Suspicion.Set(SuspicionMeter.Max);
                Brain.LastKnownPosition = Brain.Player.transform.position;
            }
            else if (Perception.CanSeePlayer)
            {
                Suspicion.Set(SuspicionMeter.Max);
                Brain.LastKnownPosition = Perception.LastSeenPosition;
            }
            else if (!Suspicion.LastStimulusWasSight && Suspicion.LastStimulusIsPlayerTrace)
            {
                // Out of sight but still heard (running footsteps): follow the sound. Lures don't redirect a chase.
                Brain.LastKnownPosition = Suspicion.StimulusPosition;
            }

            if (Time.time >= m_NextRepath)
            {
                m_NextRepath = Time.time + k_RepathInterval;
                Brain.MoveTo(Brain.LastKnownPosition, Brain.chaseSpeed);
            }

            if (!Perception.CanSeePlayer && Brain.HasArrived(0.6f))
                Brain.BeginSearch(Brain.LastKnownPosition, Brain.searchDuration, Brain.searchRadius, true);
        }
    }
}
