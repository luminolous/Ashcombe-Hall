using System;
using UnityEngine;

namespace Ashcombe.Core
{
    /// <summary>
    /// Game-wide events that cross system boundaries (AI → game flow / GameState / UI).
    /// Source objects are passed as Component so Core doesn't depend on AI types.
    /// </summary>
    public static class GameEvents
    {
        /// <summary>A ghost entered Chase (a "full detection" for the stealth rating).</summary>
        public static event Action<Component> ChaseStarted;

        /// <summary>A ghost caught the player. Game over → checkpoint.</summary>
        public static event Action<Component> PlayerCaught;

        /// <summary>A Watcher screamed: every servant in the house answers (Rule 3). Args: source, position.</summary>
        public static event Action<Component, Vector3> SharedAlert;

        /// <summary>The story reached an ending (screens and epilogues: EndingManager).</summary>
        public static event Action<Ending> EndingRequested;

        /// <summary>The player took the Liber Vinculorum (AI Director: the house wakes up).</summary>
        public static event Action BookTaken;

        /// <summary>First time touching Eleanor (the healing spirit): triggers the reunion dialogue cutscene.</summary>
        public static event Action EleanorMet;

        public static void RaiseEndingRequested(Ending ending) => EndingRequested?.Invoke(ending);
        public static void RaiseBookTaken() => BookTaken?.Invoke();
        public static void RaiseEleanorMet() => EleanorMet?.Invoke();

        public static void RaiseSharedAlert(Component source, Vector3 position) => SharedAlert?.Invoke(source, position);
        public static void RaiseChaseStarted(Component ghost) => ChaseStarted?.Invoke(ghost);
        public static void RaisePlayerCaught(Component ghost) => PlayerCaught?.Invoke(ghost);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            ChaseStarted = null;
            PlayerCaught = null;
            SharedAlert = null;
            EndingRequested = null;
            BookTaken = null;
            EleanorMet = null;
        }
    }

    /// <summary>The three endings of the Story Bible.</summary>
    public enum Ending
    {
        Escape,
        Truth,
        Possessed
    }
}
