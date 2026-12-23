using Ashcombe.Core;

namespace Ashcombe.AI.States
{
    /// <summary>Terminal: the ghost has the player. Stops and stares; game flow takes over (an eye bursts instead).</summary>
    public class CaughtState : GhostState
    {
        public CaughtState(GhostBrain brain) : base(brain) { }

        public override GhostStateId Id => GhostStateId.Caught;

        public override void Enter()
        {
            Brain.Stop();
            // Eyes don't catch: they burst (damage) and come back later.
            if (Brain.TryGetComponent(out KamikazeEye eye))
            {
                eye.Detonate();
                return;
            }
            GameEvents.RaisePlayerCaught(Brain);
        }

        public override void Tick()
        {
            if (Brain.Player != null) Brain.FaceTowards(Brain.Player.transform.position);
        }
    }
}
