using System;
using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// The Rules for the Keeper (Foyer) or one of Eleanor's five notes. Taking it records it in
    /// <see cref="GameState"/> and opens the journal on that page.
    /// </summary>
    public class JournalPickup : MonoBehaviour, IInteractable, ICollectible
    {
        [Tooltip("-1 = the Rules for the Keeper; 0..4 = Eleanor's notes 1..5.")]
        public int noteIndex = -1;
        public float pickupNoiseRadius = 1f;

        public bool IsRules => noteIndex < 0;
        public string CollectId => IsRules ? StoryText.RulesId : StoryText.NoteId(noteIndex);
        public string Prompt => IsRules ? "Take the Rules for the Keeper" : "Read the note";

        /// <summary>Picked up: the journal opens on this entry (-1 rules, 0..4 notes).</summary>
        public static event Action<int> Taken;

        public bool CanInteract(GameObject interactor) => interactor.GetComponent<PlayerController>() != null;

        public void Interact(GameObject interactor)
        {
            GameState.Instance.Collect(CollectId);
            NoiseSystem.Emit(transform.position, pickupNoiseRadius, NoiseType.Interaction, gameObject);
            GameState.ShowToast(IsRules ? "Rules for the Keeper — [Tab] journal" : $"{StoryText.NoteTitles[noteIndex]} — [Tab] journal");
            gameObject.SetActive(false);
            Taken?.Invoke(noteIndex);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Taken = null;
    }
}
