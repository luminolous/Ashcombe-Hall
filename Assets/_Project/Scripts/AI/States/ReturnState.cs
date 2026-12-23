namespace Ashcombe.AI.States
{
    /// <summary>Walk back to the nearest waypoint and resume patrol. Still a little jumpy.</summary>
    public class ReturnState : GhostState
    {
        public ReturnState(GhostBrain brain) : base(brain) { }

        public override GhostStateId Id => GhostStateId.Return;
        public override float SenseMultiplier => 1.1f;
        public override float SuspicionGainMultiplier => 1.25f;

        public override void Enter()
        {
            var route = Brain.route;
            if (route == null || route.Count == 0)
            {
                Brain.ChangeState(GhostStateId.Patrol);
                return;
            }

            Brain.PatrolIndex = route.NearestIndex(Brain.transform.position);
            Brain.MoveTo(route.GetPosition(Brain.PatrolIndex), Brain.returnSpeed);
        }

        public override void Tick()
        {
            if (BecameSuspicious()) return;
            if (Brain.HasArrived()) Brain.ChangeState(GhostStateId.Patrol);
        }
    }
}
