using System;
using System.Collections.Generic;
using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;

namespace Ashcombe.Puzzles
{
    /// <summary>
    /// The ritual circle (Ritual Wing). Seven plaques, one per bound servant: pressing the four true ones in the
    /// order they were bound (Candle → Bell → Ladle → Key, Note 3) solves it (<see cref="GameState.SigilOrderSolved"/>);
    /// a wrong plaque strikes the gong (loud noise) and resets the circle. The clue is Note 3 (the ledger: who was
    /// bound, with which mark, in what order); a first step into the circle hints at it.
    /// With the Liber, the centre of the circle offers the altar choice (<see cref="CircleCentre"/>, on purpose:
    /// no popup just for walking over the plaques).
    /// </summary>
    public class SigilCircle : MonoBehaviour
    {
        public List<SigilPlaque> plaques = new List<SigilPlaque>();
        [Tooltip("Horizontal radius (m) of the circle the player must stand in for the altar choice.")]
        public float radius = 4f;
        public float gongNoiseRadius = 30f;
        [Tooltip("Size of the centre spot where the Book can be opened.")]
        public float centreSize = 2.6f;
        public AudioSource gong;

        public bool Solved => GameState.Instance.SigilOrderSolved;
        public int Progress { get; private set; }

        /// <summary>The player stands in the circle holding the Book: offer the choice.</summary>
        public static event Action<SigilCircle> ChoiceRequested;
        /// <summary>Raised when a correct sigil is pressed (VFX).</summary>
        public event Action<SigilPlaque, int> PlaqueActivated;
        /// <summary>Raised when a wrong sigil strikes the gong and resets the circle (VFX).</summary>
        public event Action<SigilPlaque> WrongPlaquePressed;
        /// <summary>Raised when all four sigils are solved (VFX).</summary>
        public event Action CircleSolved;

        static bool s_Hinted;

        void Start()
        {
            foreach (var p in plaques)
                if (p != null) p.Circle = this;
            EnsureCentre();
            GameState.Instance.Changed += OnStateChanged;
            OnStateChanged();
        }

        void OnDestroy()
        {
            if (GameState.Exists) GameState.Instance.Changed -= OnStateChanged;
        }

        // Checkpoint restore: a solved circle comes back lit.
        void OnStateChanged()
        {
            if (!Solved) return;
            Progress = StoryText.BindingOrder.Length;
            foreach (var p in plaques)
                if (p != null) p.SetPressed(Array.IndexOf(StoryText.BindingOrder, p.sigil) >= 0);
        }

        public void Press(SigilPlaque plaque)
        {
            if (Solved) return;
            if (plaque.sigil == StoryText.BindingOrder[Progress])
            {
                plaque.SetPressed(true);
                Progress++;
                float pitch = 0.95f + (Progress - 1) * 0.12f; // ascending ritual chime 0.95 -> 1.07 -> 1.19 -> 1.31
                GameAudio.PlayAtPitched(GameAudio.Bank != null ? GameAudio.Bank.sigilPress : null, plaque.transform.position, 0.9f, pitch);
                PlaqueActivated?.Invoke(plaque, Progress);
                if (Progress == StoryText.BindingOrder.Length)
                {
                    GameState.Instance.SetSigilOrderSolved();
                    GameAudio.PlayAtPitched(GameAudio.Bank != null ? GameAudio.Bank.sigilSolved : null, transform.position, 0.95f, 1f);
                    CircleSolved?.Invoke();
                    GameState.ShowToast("The four sigils burn with a low light. The circle remembers its order.");
                }
                return;
            }

            // Wrong: the gong sounds through the wing and the circle forgets.
            Progress = 0;
            foreach (var p in plaques)
                if (p != null) p.SetPressed(false);
            WrongPlaquePressed?.Invoke(plaque);
            if (gong != null) gong.Play();
            NoiseSystem.Emit(plaque.transform.position, gongNoiseRadius, NoiseType.Puzzle, gameObject);
            GameState.ShowToast("A gong sounds somewhere below. The sigils go dark.");
        }

        public bool PlayerInside
        {
            get
            {
                var player = PlayerController.Instance;
                if (player == null) return false;
                Vector3 d = player.transform.position - transform.position;
                return Mathf.Abs(d.y) < 2.5f && new Vector2(d.x, d.z).magnitude <= radius;
            }
        }

        void Update()
        {
            // First step into the circle: what the plaques are about (the order is in Note 3).
            if (!s_Hinted && !Solved && PlayerInside)
            {
                s_Hinted = true;
                GameState.ShowToast(GameState.Instance.HasNote(2)
                    ? "Seven sigils, one for each servant bound here. The ledger in your journal gives their order."
                    : "Seven sigils, one for each servant bound here. Someone must have written down the order.");
            }
        }

        /// <summary>Centre of the circle: where the Book is opened (the altar choice). Built at runtime if missing.</summary>
        void EnsureCentre()
        {
            if (GetComponentInChildren<CircleCentre>(true) != null) return;
            var go = new GameObject("Centre");
            go.layer = GameLayers.Interactable;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.up * 0.3f;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(centreSize, 0.6f, centreSize);
            go.AddComponent<CircleCentre>().circle = this;
        }

        /// <summary>The player opens the Book at the centre of the circle.</summary>
        public void RequestChoice()
        {
            var s = GameState.Instance;
            if (s.HasBook && !s.BookUnmade) ChoiceRequested?.Invoke(this);
        }

        /// <summary>Unmake is offered only to a reader of all five notes who has set the sigils in order.</summary>
        public static bool CanUnmake(GameState s) => s.AllNotes && s.SigilOrderSolved && s.HasBook && !s.BookUnmade;

        public void ChooseRead()
        {
            GameState.ShowToast("You read the final page aloud.");
            GameEvents.RaiseEndingRequested(Ending.Possessed);
        }

        public void ChooseUnmake()
        {
            var s = GameState.Instance;
            if (!CanUnmake(s)) return;
            s.SetBookUnmade();
            GameState.ShowToast("The last sigil sinks into the floor and the Book burns without fire.");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            ChoiceRequested = null;
            s_Hinted = false;
        }
    }
}
