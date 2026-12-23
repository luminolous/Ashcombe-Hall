namespace Ashcombe.AI.States
{
    /// <summary>
    /// "When a servant stops and turns its head..." The ghost halts and turns toward the
    /// stimulus. Standing still does not help: suspicion keeps rising while the player is seen
    /// (Rule 6 is a lie), and after <see cref="GhostBrain.stareTime"/> it comes closer.
    /// </summary>
    public class SuspiciousState : GhostState
    {
        public SuspiciousState(GhostBrain brain) : base(brain) { }

        public override GhostStateId Id => GhostStateId.Suspicious;

        public override void Enter()
        {
            Brain.Stop();
            Brain.LastKnownPosition = Suspicion.StimulusPosition;
        }

        public override void Tick()
        {
            Brain.LastKnownPosition = Suspicion.StimulusPosition;
            Brain.FaceTowards(Brain.LastKnownPosition);

            if (TimeInState >= Brain.stareTime)
                Brain.ChangeState(GhostStateId.Investigate);
        }
    }
}
