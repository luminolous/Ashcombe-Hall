namespace Ashcombe.Core
{
    /// <summary>
    /// The level was enlarged ~1.5x for first person, so the player, ghosts and props are 1.5x too.
    /// Runtime defaults (speeds, ranges, noise radii, heights) are already authored at this scale;
    /// editor builders multiply tutorial model sizes by it.
    /// </summary>
    public static class CharacterScale
    {
        public const float Value = 1.5f;
    }
}
