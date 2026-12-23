using Ashcombe.Core;
using Ashcombe.World;
using UnityEngine;

namespace Ashcombe.Player
{
    /// <summary>
    /// Holds one throwable in view and throws it where the player looks. The landing noise
    /// is the player's main tool for luring ghosts away.
    /// </summary>
    [RequireComponent(typeof(PlayerController), typeof(PlayerInputReader))]
    public class PlayerThrower : MonoBehaviour
    {
        [Tooltip("Where the held item sits, child of the camera pivot. Created automatically if empty.")]
        public Transform holdPoint;

        [Tooltip("Launch speed along the look direction, m/s.")]
        public float throwSpeed = 11f;
        [Tooltip("Extra upward speed so a level throw still arcs, m/s.")]
        public float throwLift = 1.8f;
        [Tooltip("How far in front the item is set down with Drop, metres.")]
        public float dropDistance = 1.05f;

        public Throwable Held { get; private set; }
        public bool IsHolding => Held != null;

        PlayerController m_Player;
        PlayerInputReader m_Input;
        Collider[] m_PlayerColliders;

        void Awake()
        {
            m_Player = GetComponent<PlayerController>();
            m_Input = GetComponent<PlayerInputReader>();
            m_PlayerColliders = GetComponentsInChildren<Collider>(true);

            if (holdPoint == null)
            {
                holdPoint = new GameObject("HoldPoint").transform;
                holdPoint.SetParent(m_Player.cameraPivot != null ? m_Player.cameraPivot : transform, false);
                holdPoint.localPosition = new Vector3(0.42f, -0.38f, 0.75f);
            }
        }

        void Update()
        {
            if (m_Player.InputLocked || m_Player.IsHidden) return;
            var hand = PlayerInventory.Of(gameObject).Active;
            if (IsHolding && hand == Hand.Throw && Cursor.lockState == CursorLockMode.Locked && m_Input.ThrowPressed)
                Throw();
            else if (m_Input.DropPressed)
            {
                // [Q] drops what is in the hand: the bottle or the key (the flashlight stays).
                if (hand == Hand.Throw && IsHolding) Drop();
                else if (hand == Hand.Key) PlayerInventory.Of(gameObject).DropInHand();
            }
        }

        /// <summary>One throwable at a time (owner): a second one is refused with a toast.</summary>
        public void PickUp(Throwable item)
        {
            if (item == null) return;
            if (IsHolding)
            {
                GameState.ShowToast("You can only carry one bottle.");
                return;
            }
            Held = item;
            item.OnPickedUp(holdPoint);
            PlayerInventory.Of(gameObject).HoldIfFree(Hand.Throw);
        }

        public void Throw()
        {
            if (!IsHolding) return;

            Throwable item = Held;
            Held = null;

            item.transform.position = m_Player.EyePosition + m_Player.LookDirection * 0.5f;
            item.OnThrown(LaunchVelocity(), m_PlayerColliders);
        }

        /// <summary>Put the item down on the floor in front of the player, silently.</summary>
        public void Drop()
        {
            if (!IsHolding) return;

            Vector3 forward = Vector3.ProjectOnPlane(m_Player.LookDirection, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.01f) forward = transform.forward;

            // Ground point in front, pulled back if a wall is in the way.
            Vector3 eye = m_Player.EyePosition;
            float dist = dropDistance;
            if (Physics.Raycast(eye, forward, out RaycastHit wall, dropDistance + 0.2f, GameLayers.SightBlockerMask, QueryTriggerInteraction.Ignore))
                dist = Mathf.Max(0.1f, wall.distance - 0.2f);

            Vector3 above = eye + forward * dist;
            Vector3 ground = Physics.Raycast(above, Vector3.down, out RaycastHit floor, 3f, GameLayers.SightBlockerMask, QueryTriggerInteraction.Ignore)
                ? floor.point
                : new Vector3(above.x, transform.position.y, above.z);

            Throwable item = Held;
            Held = null;
            item.OnDropped(ground + Vector3.up * 0.02f, Quaternion.LookRotation(forward));
        }

        Vector3 LaunchVelocity() => m_Player.LookDirection * throwSpeed + Vector3.up * throwLift;

        void OnDrawGizmosSelected()
        {
            if (m_Player == null) return;
            Gizmos.color = Color.yellow;
            Vector3 v = LaunchVelocity();
            Vector3 p = m_Player.EyePosition + m_Player.LookDirection * 0.5f;
            for (int i = 0; i < 40; i++)
            {
                Vector3 next = p + v * 0.05f;
                v += Physics.gravity * 0.05f;
                Gizmos.DrawLine(p, next);
                p = next;
                if (p.y < transform.position.y) break;
            }
        }
    }
}
