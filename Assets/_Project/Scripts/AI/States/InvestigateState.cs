namespace Ashcombe.AI.States
{
    /// <summary>
    /// Walk to where the stimulus came from, following newer stimuli on the way.
    /// On arrival, do a short search there.
    /// </summary>
    public class InvestigateState : GhostState
    {
        public InvestigateState(GhostBrain brain) : base(brain) { }

        public override GhostStateId Id => GhostStateId.Investigate;
        public override float SenseMultiplier => 1.1f;

        /// <summary>Set by Shared Alert: run instead of walk.</summary>
        public bool Hurry { get; set; }

        float m_TargetStimulusTime;
        bool m_TargetIsPlayerTrace;

        public override void Enter()
        {
            Brain.LastKnownPosition = Suspicion.StimulusPosition;
            m_TargetStimulusTime = Suspicion.LastStimulusTime;
            m_TargetIsPlayerTrace = Suspicion.LastStimulusIsPlayerTrace;
            Brain.MoveTo(Brain.LastKnownPosition, Speed);
        }

        public override void Exit() => Hurry = false;

        float Speed => Hurry ? Brain.alertRunSpeed : Brain.investigateSpeed;

        public override void Tick()
        {
            // A newer sight or sound redirects the ghost.
            if (Suspicion.LastStimulusTime > m_TargetStimulusTime + 0.2f)
            {
                m_TargetStimulusTime = Suspicion.LastStimulusTime;
                m_TargetIsPlayerTrace = Suspicion.LastStimulusIsPlayerTrace;
                Brain.LastKnownPosition = Suspicion.StimulusPosition;
                Brain.MoveTo(Brain.LastKnownPosition, Speed);
            }

            if (!Hurry && Suspicion.Value < Brain.calmThreshold)
            {
                Brain.ChangeState(GhostStateId.Return);
                return;
            }

            if (Brain.HasArrived(0.5f))
            {
                // Hiding spots are only opened when following the player's own trace, not a lure or a moved object.
                bool checkSpots = Hurry || m_TargetIsPlayerTrace;
                if (Hurry) Brain.BeginSearch(Brain.LastKnownPosition, Brain.TakeAlertSearchSeconds(), Brain.searchRadius, checkSpots);
                else Brain.BeginSearch(Brain.LastKnownPosition, Brain.shortSearchDuration, Brain.shortSearchRadius, checkSpots);
            }
        }
    }
}
