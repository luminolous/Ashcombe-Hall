using Ashcombe.Core;
using UnityEngine;

namespace Ashcombe.AI
{
    /// <summary>
    /// The house's reaction to the stolen Book (Story Bible "hasBook = true", owner's version): the Effigy wakes,
    /// or grows stronger if it already walks (both are checkpoints); every eye turns uneasy for good (it notices
    /// sight and sound faster) and a Watcher's scream sends the eyes hunting for longer.
    /// </summary>
    public class AIDirector : MonoBehaviour
    {
        [Tooltip("Suspicion gain multiplier for every eye once the Book is taken.")]
        public float uneasyGain = 1.3f;
        [Tooltip("How long the Volac search round a screaming Watcher once the Book is taken.")]
        public float bookCallSearchSeconds = 15f;

        public bool Uneasy { get; private set; }

        void OnEnable() => GameEvents.BookTaken += OnBookTaken;
        void OnDisable() => GameEvents.BookTaken -= OnBookTaken;

        void Start()
        {
            GameState.Instance.Changed += OnStateChanged;
            OnStateChanged();
        }

        void OnDestroy()
        {
            if (GameState.Exists) GameState.Instance.Changed -= OnStateChanged;
        }

        // Also covers a checkpoint restored after the Book was taken.
        void OnStateChanged()
        {
            if (!Uneasy && GameState.Instance.HasBook) MakeUneasy();
        }

        void OnBookTaken()
        {
            MakeUneasy();
            var awakener = FindAnyObjectByType<EffigyAwakener>();
            if (awakener != null && !awakener.IsAwake) awakener.RequestWake();         // checkpoint
            else if (awakener != null && !awakener.IsEmpowered) awakener.EmpowerNow(); // checkpoint
            else Checkpoint.Save("You took the Book");
        }

        void MakeUneasy()
        {
            if (Uneasy) return;
            Uneasy = true;
            foreach (var eye in FindObjectsByType<KamikazeEye>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var s = eye.GetComponent<SuspicionMeter>();
                if (s == null) continue;
                s.sightGainPerSecond *= uneasyGain;
                s.footstepGain *= uneasyGain;
                s.interactionGain *= uneasyGain;
            }
            foreach (var g in FindObjectsByType<Gargoyle>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                g.callSearchSeconds = Mathf.Max(g.callSearchSeconds, bookCallSearchSeconds);
        }
    }
}
