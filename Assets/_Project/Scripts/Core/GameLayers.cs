using UnityEngine;

namespace Ashcombe.Core
{
    /// <summary>
    /// Layer indices and masks. Must match ProjectSettings/TagManager.asset.
    /// </summary>
    public static class GameLayers
    {
        public const int Player = 6;
        public const int Enemy = 7;
        public const int Interactable = 8;

        public static readonly int PlayerMask = 1 << Player;
        public static readonly int EnemyMask = 1 << Enemy;
        public static readonly int InteractableMask = 1 << Interactable;

        /// <summary>What a body stands on and bumps into: everything but characters and interact zones.</summary>
        public static readonly int SolidMask = Physics.DefaultRaycastLayers & ~(PlayerMask | EnemyMask | InteractableMask | (1 << 2));

        /// <summary>Everything that can block a ghost's line of sight (walls, furniture, doors).</summary>
        public static readonly int SightBlockerMask =
            Physics.DefaultRaycastLayers & ~(PlayerMask | EnemyMask | (1 << 2) /* Ignore Raycast */);
    }
}
