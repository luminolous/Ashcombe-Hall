using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// A key lying in the house. Taking it puts it in the player's hand (<see cref="PlayerInventory"/>); it can be
    /// dropped and taken again; the door it opens keeps it.
    /// </summary>
    public class KeyItem : MonoBehaviour, IInteractable, ICollectible, IBagItem
    {
        public string keyId = "BedroomKey";
        public string displayName = "old key";
        [Tooltip("HUD icon (inventory panel). Optional.")]
        public Texture2D icon;
        public float pickupNoiseRadius = 1.2f;

        public string Prompt => $"Pick up {displayName}";
        public string ItemName => char.ToUpperInvariant(displayName[0]) + displayName.Substring(1);
        public string ItemDescription => "Opens one door. Put it in the key slot (right-click) and hold it [1] at the lock.";
        public Texture2D Icon => icon;
        public string CollectId => "Key:" + keyId;
        public bool IsHeld { get; private set; }

        Transform m_HomeParent;
        Vector3 m_WorldScale;
        Light[] m_Lights;
        Collider[] m_Colliders;
        Renderer[] m_Renderers;

        void Awake()
        {
            m_HomeParent = transform.parent;
            m_WorldScale = transform.localScale;
            m_Lights = GetComponentsInChildren<Light>(true);
            m_Colliders = GetComponentsInChildren<Collider>(true);
            m_Renderers = GetComponentsInChildren<Renderer>(true);
        }

        public bool CanInteract(GameObject interactor) => !IsHeld && interactor.GetComponent<PlayerController>() != null;

        public void Interact(GameObject interactor)
        {
            Vector3 at = transform.position;
            if (!PlayerInventory.Of(interactor).Take(this)) return; // bag full
            GameState.Instance.Collect(CollectId);
            GameState.ShowToast($"Picked up the {displayName}.");
            GameAudio.PlayAt(GameAudio.Bank != null ? GameAudio.Bank.keyPickup : null, at);
            NoiseSystem.Emit(at, pickupNoiseRadius, NoiseType.Interaction, gameObject);
        }

        /// <summary>Into the hand: no glint, no interact zone, drawn in front of the camera.</summary>
        public void OnTaken(Transform hold)
        {
            if (m_Renderers == null) Awake();
            IsHeld = true;
            foreach (var l in m_Lights) l.enabled = false;
            foreach (var c in m_Colliders) c.enabled = false;
            transform.SetParent(hold, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            // Lying keys are drawn large enough to spot on the floor; in the hand it is hand-sized (about 18 cm).
            transform.localScale = m_WorldScale;
            float size = VisualSize();
            if (size > 0.01f) transform.localScale = m_WorldScale * (inHandSize / size);
        }

        [Tooltip("Longest side of the key when held, metres.")]
        public float inHandSize = 0.18f;

        float VisualSize()
        {
            bool any = false;
            Bounds b = default;
            foreach (var r in m_Renderers)
            {
                if (r is ParticleSystemRenderer) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return any ? Mathf.Max(b.size.x, b.size.y, b.size.z) : 0f;
        }

        /// <summary>Back on the floor, takeable again (and no longer counted as taken).</summary>
        public void OnDropped(Vector3 position, Quaternion rotation)
        {
            IsHeld = false;
            transform.SetParent(null, true);
            transform.localScale = m_WorldScale;
            transform.SetPositionAndRotation(position + Vector3.up * 0.01f, rotation);
            foreach (var l in m_Lights) l.enabled = true;
            foreach (var c in m_Colliders) c.enabled = true;
            SetVisible(true);
            GameState.Instance.Uncollect(CollectId);
            NoiseSystem.Emit(transform.position, pickupNoiseRadius, NoiseType.Interaction, gameObject);
        }

        /// <summary>The lock took it.</summary>
        public void OnUsed()
        {
            IsHeld = false;
            transform.SetParent(m_HomeParent, false);
            transform.localScale = m_WorldScale;
            gameObject.SetActive(false);
        }

        public void SetVisible(bool visible)
        {
            if (m_Renderers == null) return;
            foreach (var r in m_Renderers) r.enabled = visible;
        }
    }
}
