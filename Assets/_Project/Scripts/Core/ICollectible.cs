namespace Ashcombe.Core
{
    /// <summary>
    /// A one-time pickup (note, rules book, key). Its <see cref="CollectId"/> is stored in <see cref="GameState"/>,
    /// so a checkpoint restore can remove the ones already taken.
    /// </summary>
    public interface ICollectible
    {
        string CollectId { get; }
    }
}
