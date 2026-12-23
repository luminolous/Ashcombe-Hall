using System;
using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// Eleanor's card (owner, 2026-10-26): lore only. Taken into the bag and written into the journal; right-click it
    /// in the bag to read it again.
    /// </summary>
    public class LoreItem : MonoBehaviour, IInteractable, ICollectible, IBagItem
    {
        public Texture2D icon;

        /// <summary>The journal opens on the card's page.</summary>
        public static event Action Opened;

        public string Prompt => "Pick up the card";
        public string CollectId => StoryText.CardId;
        public string ItemName => StoryText.CardTitle;
        public string ItemDescription => "A member's card. Right-click to read it.";
        public Texture2D Icon => icon;

        public bool CanInteract(GameObject interactor) => interactor.GetComponent<PlayerController>() != null;

        public void Interact(GameObject interactor)
        {
            if (!PlayerInventory.Of(interactor).PutInBag(this)) return; // bag full
            GameState.Instance.Collect(CollectId);
            GameAudio.PlayAt(GameAudio.Bank != null ? GameAudio.Bank.pagePickup : null, transform.position);
            gameObject.SetActive(false);
            Read();
        }

        public void Read() => Opened?.Invoke();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Opened = null;
    }
}
