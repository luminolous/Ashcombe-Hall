using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// The front door in the Foyer: the extraction point (Story Bible OnPlayerReachFoyerExit). Without the Book it
    /// stays shut; with it, leaving ends the game: Truth if the Book was unmade, otherwise Escape.
    /// </summary>
    public class ExitDoor : MonoBehaviour, IInteractable
    {
        public float rattleNoiseRadius = 2.25f;

        public string Prompt => GameState.Instance.HasBook ? "Leave Ashcombe Hall" : "Front door";

        public bool CanInteract(GameObject interactor) => interactor.GetComponent<PlayerController>() != null;

        public void Interact(GameObject interactor)
        {
            var state = GameState.Instance;
            if (!state.HasBook)
            {
                NoiseSystem.Emit(transform.position, rattleNoiseRadius, NoiseType.Interaction, gameObject);
                GameState.ShowToast(StoryText.ExitLocked);
                return;
            }
            GameEvents.RaiseEndingRequested(state.BookUnmade ? Ending.Truth : Ending.Escape);
        }
    }
}
