using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>A flashlight battery (owner, 2026-10-26: two in the house). Goes into the bag; right-click it there to fill the flashlight.</summary>
    public class BatteryItem : MonoBehaviour, IInteractable, ICollectible, IBagItem
    {
        [Tooltip("Unique per battery (checkpoints).")]
        public string batteryId = "Battery1";
        public Texture2D icon;

        public string Prompt => "Pick up a battery";
        public string CollectId => "Battery:" + batteryId;
        public string ItemName => "Battery";
        public string ItemDescription => "Right-click to fill the flashlight.";
        public Texture2D Icon => icon;
        public bool Used { get; private set; }

        public bool CanInteract(GameObject interactor) => interactor.GetComponent<PlayerController>() != null;

        public void Interact(GameObject interactor)
        {
            if (!PlayerInventory.Of(interactor).PutInBag(this)) return; // bag full
            GameState.Instance.Collect(CollectId);
            GameState.ShowToast("Picked up a battery. [R] Inventory, right-click to use.");
            GameAudio.PlayAt(GameAudio.Bank != null ? GameAudio.Bank.keyPickup : null, transform.position);
            NoiseSystem.Emit(transform.position, 1.2f, NoiseType.Interaction, gameObject);
            gameObject.SetActive(false);
        }

        /// <summary>Put into the flashlight: gone.</summary>
        public void Consume() => Used = true;
    }
}
