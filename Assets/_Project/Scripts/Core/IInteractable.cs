using UnityEngine;

namespace Ashcombe.Core
{
    /// <summary>
    /// Anything the player can use with the Interact key. Implementors need a collider
    /// on the Interactable layer so <c>PlayerInteractor</c> can find them.
    /// </summary>
    public interface IInteractable
    {
        /// <summary>Short verb phrase shown in the prompt, e.g. "Hide", "Pick up bottle".</summary>
        string Prompt { get; }

        Transform transform { get; }

        bool CanInteract(GameObject interactor);

        void Interact(GameObject interactor);
    }
}
