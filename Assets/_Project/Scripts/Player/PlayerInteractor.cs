using System;
using Ashcombe.Core;
using UnityEngine;

namespace Ashcombe.Player
{
    /// <summary>
    /// Targets the interactable under the crosshair and uses it on Interact.
    /// While hidden, Interact always targets the current hiding spot (to leave it).
    /// </summary>
    [RequireComponent(typeof(PlayerController), typeof(PlayerInputReader))]
    public class PlayerInteractor : MonoBehaviour
    {
        [Tooltip("Max reach from the eyes, metres.")]
        public float reach = 3.3f;
        [Tooltip("Thickness of the aim ray, makes small objects easier to target.")]
        public float aimRadius = 0.12f;

        /// <summary>Current target, null if nothing in reach.</summary>
        public IInteractable Current { get; private set; }

        /// <summary>Fires when <see cref="Current"/> changes. UI uses this for the prompt.</summary>
        public event Action<IInteractable> OnTargetChanged;

        PlayerController m_Player;
        PlayerInputReader m_Input;

        void Awake()
        {
            m_Player = GetComponent<PlayerController>();
            m_Input = GetComponent<PlayerInputReader>();
        }

        void Update()
        {
            if (m_Player.InputLocked)
            {
                SetCurrent(null);
                return;
            }

            SetCurrent(FindTarget());

            if (m_Input.InteractPressed && Current != null)
                Current.Interact(gameObject);
        }

        IInteractable FindTarget()
        {
            if (m_Player.IsHidden)
                return m_Player.CurrentHideSpot as IInteractable;

            // Walls are in the mask too, so the first hit decides: nothing through walls.
            Vector3 origin = m_Player.EyePosition;
            if (!Physics.SphereCast(origin, aimRadius, m_Player.LookDirection, out RaycastHit hit, reach,
                    GameLayers.SightBlockerMask, QueryTriggerInteraction.Collide))
                return null;

            var interactable = hit.collider.GetComponentInParent<IInteractable>();
            if (interactable == null || !interactable.CanInteract(gameObject)) return null;

            // A trigger zone can poke through a thin wall: require a clear line (solid, non-interactable geometry) to the hit.
            Vector3 to = hit.point - origin;
            int solid = GameLayers.SightBlockerMask & ~GameLayers.InteractableMask;
            if (to.sqrMagnitude > 0.0001f &&
                Physics.Raycast(origin, to.normalized, out RaycastHit block, Mathf.Max(0f, to.magnitude - 0.05f), solid, QueryTriggerInteraction.Ignore) &&
                block.collider.GetComponentInParent<IInteractable>() != interactable)
                return null;

            return interactable;
        }

        void SetCurrent(IInteractable target)
        {
            if (ReferenceEquals(target, Current)) return;
            Current = target;
            OnTargetChanged?.Invoke(target);
        }

        void OnDrawGizmosSelected()
        {
            if (m_Player == null) return;
            Gizmos.color = Color.cyan;
            Gizmos.DrawRay(m_Player.EyePosition, m_Player.LookDirection * reach);
        }
    }
}
