using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>The flashlight on the Foyer mantel (owner, 2026-10-26): taken into the flashlight slot at 80%.</summary>
    public class FlashlightPickup : MonoBehaviour, IInteractable, ICollectible
    {
        [Range(0f, 1f)] public float startCharge = 0.8f;
        public Texture2D icon;
        [Tooltip("Light cookie for the beam (the store pack's).")]
        public Texture cookie;
        [Tooltip("The model that goes into the hand (its lens toward local +Z).")]
        public Transform model;

        public string Prompt => "Pick up the flashlight";
        public string CollectId => "Flashlight";

        public bool CanInteract(GameObject interactor) => interactor.GetComponent<PlayerController>() != null;

        public void Interact(GameObject interactor)
        {
            Vector3 at = transform.position;
            PlayerFlashlight.Of(interactor).Give(this, startCharge);
            GameState.Instance.Collect(CollectId);
            GameState.ShowToast("Picked up a flashlight. [F] Light   [2] Hold it");
            GameAudio.PlayAt(GameAudio.Bank != null ? GameAudio.Bank.keyPickup : null, at);
            NoiseSystem.Emit(at, 1.2f, NoiseType.Interaction, gameObject);
            gameObject.SetActive(false);
        }

        /// <summary>The model moves into the hand at <paramref name="length"/> metres long; returns it.</summary>
        public GameObject TakeModel(Transform hold, float length)
        {
            if (model == null) return null;
            foreach (var c in model.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            foreach (var l in model.GetComponentsInChildren<Light>(true)) l.enabled = false;
            Vector3 scale = model.localScale;
            model.SetParent(hold, false);
            model.localPosition = Vector3.zero;
            model.localRotation = Quaternion.identity;
            model.localScale = scale;
            var rs = model.GetComponentsInChildren<Renderer>();
            // In the hand it sits in front of the beam: it must not throw its own shadow into the light.
            foreach (var r in rs) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (rs.Length > 0)
            {
                Bounds b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                float size = Mathf.Max(b.size.x, b.size.y, b.size.z);
                if (size > 0.01f) model.localScale = scale * (length / size);
            }
            return model.gameObject;
        }
    }
}
