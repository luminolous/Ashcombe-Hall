using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;

namespace Ashcombe.Puzzles
{
    /// <summary>
    /// The Liber Vinculorum on the altar. Taking it is the objective (Story Bible): <see cref="GameState.HasBook"/>,
    /// and the house wakes up (<see cref="GameEvents.BookTaken"/> → AI Director).
    /// </summary>
    public class LiberPickup : MonoBehaviour, IInteractable, ICollectible
    {
        public const string Id = "Liber";
        public float pickupNoiseRadius = 3f;

        public string CollectId => Id;
        public string Prompt => $"Take the {StoryText.BookTitle}";

        public bool CanInteract(GameObject interactor) => interactor.GetComponent<PlayerController>() != null;

        public void Interact(GameObject interactor)
        {
            var state = GameState.Instance;
            state.Collect(Id);
            state.SetHasBook();
            NoiseSystem.Emit(transform.position, pickupNoiseRadius, NoiseType.Interaction, gameObject);
            GameAudio.PlayAt(GameAudio.Bank != null ? GameAudio.Bank.pagePickup : null, transform.position);
            gameObject.SetActive(false);
            GameState.ShowToast("The Book is heavy and cold. Somewhere in the house, something stirs.");
            GameEvents.RaiseBookTaken();
        }
    }
}
