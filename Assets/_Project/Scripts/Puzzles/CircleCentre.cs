using Ashcombe.Core;
using UnityEngine;

namespace Ashcombe.Puzzles
{
    /// <summary>The centre of the ritual circle: with the Liber in hand, open it here (the altar choice).</summary>
    public class CircleCentre : MonoBehaviour, IInteractable
    {
        public SigilCircle circle;

        public string Prompt => "Open the Book upon the circle";

        public bool CanInteract(GameObject interactor)
        {
            var s = GameState.Instance;
            return circle != null && s.HasBook && !s.BookUnmade;
        }

        public void Interact(GameObject interactor)
        {
            if (CanInteract(interactor)) circle.RequestChoice();
        }
    }
}
