using System;
using Ashcombe.Core;
using Ashcombe.World;
using UnityEngine;

namespace Ashcombe.Puzzles
{
    /// <summary>
    /// Four-digit lock on the Ritual Wing door. Trying the locked door opens the keypad; the right code (the one on
    /// the bedroom mirror, <see cref="GameState.RitualCode"/>) unlocks it for good. A wrong code clunks (noise).
    /// </summary>
    [RequireComponent(typeof(TransitionDoor))]
    public class CodeLock : MonoBehaviour
    {
        public int digits = 4;
        public float wrongNoiseRadius = 4f;
        public AudioSource clunk;

        public TransitionDoor Door { get; private set; }
        public bool IsUnlocked => Door != null && !Door.locked;

        /// <summary>The keypad UI listens to this.</summary>
        public static event Action<CodeLock> KeypadRequested;

        void Awake() => Door = GetComponent<TransitionDoor>();

        void OnEnable() => Door.OnLockedAttempt += OnTried;
        void OnDisable() => Door.OnLockedAttempt -= OnTried;

        void OnTried(TransitionDoor door) => KeypadRequested?.Invoke(this);

        /// <summary>Returns true when the code was right (door unlocked).</summary>
        public bool Submit(string entered)
        {
            if (IsUnlocked) return true;
            if (entered == GameState.Instance.RitualCode)
            {
                Door.Unlock();
                GameAudio.PlayAt(GameAudio.Bank != null ? GameAudio.Bank.codeAccepted : null, transform.position);
                GameState.ShowToast("The lock gives way.");
                return true;
            }
            NoiseSystem.Emit(transform.position, wrongNoiseRadius, NoiseType.Interaction, gameObject);
            if (clunk != null) clunk.Play();
            GameState.ShowToast("Wrong code.");
            return false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => KeypadRequested = null;
    }
}
