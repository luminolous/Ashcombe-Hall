using System;
using System.Collections;
using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// Door that leads somewhere physically separate in the same scene (e.g. the Ritual Wing):
    /// fade to black, move the player to <see cref="destination"/>, fade back in.
    /// Keeping it one scene means GameState, ghosts and the AI Director keep running.
    /// </summary>
    public class TransitionDoor : MonoBehaviour, IInteractable
    {
        [Tooltip("Where the player appears. Its forward is the facing on arrival.")]
        public Transform destination;
        public string prompt = "Enter";

        [Header("Lock")]
        public bool locked;
        public string lockedPrompt = "Locked";
        public float rattleNoiseRadius = 2.25f;

        [Header("Timing")]
        public float fadeOutTime = 0.6f;
        public float holdTime = 0.5f;
        public float fadeInTime = 0.8f;
        [Tooltip("Noise made at this door when used.")]
        public float noiseRadius = 3.75f;

        public AudioSource audioSource;

        public string Prompt => locked ? lockedPrompt : prompt;

        /// <summary>Raised after the player has been moved, before fading back in.</summary>
        public event Action<TransitionDoor, PlayerController> OnTransitioned;
        public event Action<TransitionDoor> OnLockedAttempt;

        bool m_Busy;

        public bool CanInteract(GameObject interactor) => !m_Busy && destination != null;

        public void Interact(GameObject interactor)
        {
            if (locked)
            {
                NoiseSystem.Emit(transform.position, rattleNoiseRadius, NoiseType.Interaction, gameObject);
                OnLockedAttempt?.Invoke(this);
                return;
            }

            var player = interactor.GetComponent<PlayerController>();
            if (player != null && !m_Busy) StartCoroutine(Transition(player));
        }

        public void Unlock()
        {
            if (!locked) return;
            locked = false;
            GameState.Instance.RecordDoorUnlocked(name);
        }

        /// <summary>Teleports the player to <see cref="destination"/> and notifies arrival listeners (used by CutsceneDirector).</summary>
        public void CompleteArrival(PlayerController player)
        {
            if (player == null || destination == null) return;
            player.Teleport(destination.position, destination.rotation);
            OnTransitioned?.Invoke(this, player);
            NoiseSystem.Emit(transform.position, noiseRadius, NoiseType.Interaction, gameObject);
        }

        IEnumerator Transition(PlayerController player)
        {
            m_Busy = true;
            player.InputLocked = true;
            if (audioSource != null) audioSource.Play();
            NoiseSystem.Emit(transform.position, noiseRadius, NoiseType.Interaction, gameObject);

            yield return ScreenFader.FadeTo(1f, fadeOutTime);

            player.Teleport(destination.position, destination.rotation);
            OnTransitioned?.Invoke(this, player);

            yield return new WaitForSeconds(holdTime);
            player.InputLocked = false;
            yield return ScreenFader.FadeTo(0f, fadeInTime);
            m_Busy = false;
        }

        void OnDrawGizmos()
        {
            if (destination == null) return;
            Gizmos.color = new Color(0.7f, 0.4f, 1f);
            Gizmos.DrawLine(transform.position + Vector3.up, destination.position + Vector3.up);
            Gizmos.DrawWireSphere(destination.position + Vector3.up * 0.1f, 0.3f);
            Gizmos.DrawRay(destination.position + Vector3.up * 0.1f, destination.forward * 0.8f);
        }
    }
}
