using UnityEngine;

namespace Ashcombe.AI.States
{
    /// <summary>Base class for one state of <see cref="GhostBrain"/>'s FSM.</summary>
    public abstract class GhostState
    {
        protected readonly GhostBrain Brain;

        protected GhostState(GhostBrain brain) => Brain = brain;

        public abstract GhostStateId Id { get; }

        /// <summary>Multiplies sight range/FOV while in this state (alert ghosts see further).</summary>
        public virtual float SenseMultiplier => 1f;

        /// <summary>Multiplies suspicion gain while in this state (alert ghosts react faster).</summary>
        public virtual float SuspicionGainMultiplier => 1f;

        public float EnterTime { get; set; }
        public float TimeInState => Time.time - EnterTime;

        public virtual void Enter() { }
        public virtual void Tick() { }
        public virtual void Exit() { }

        protected SuspicionMeter Suspicion => Brain.Suspicion;
        protected GhostPerception Perception => Brain.Perception;

        /// <summary>Common check for calm states: something caught the ghost's attention.</summary>
        protected bool BecameSuspicious()
        {
            if (Suspicion.Value < Brain.suspiciousThreshold) return false;
            Brain.ChangeState(GhostStateId.Suspicious);
            return true;
        }
    }
}
