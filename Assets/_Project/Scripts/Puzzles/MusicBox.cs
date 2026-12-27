using Ashcombe.Core;
using Ashcombe.World;
using UnityEngine;

namespace Ashcombe.Puzzles
{
    /// <summary>
    /// Ada Finch's music box (Kitchen). Opening it plays its tune for <see cref="playSeconds"/>: a loud, repeated
    /// noise that draws every enemy in earshot (lure them away first). When the tune ends the bedroom key lies in
    /// the box and stays there until taken: the player may flee and come back for it.
    /// </summary>
    public class MusicBox : MonoBehaviour, IInteractable
    {
        public enum State
        {
            Closed,
            Playing,
            Open
        }

        public const string PlayedId = "MusicBoxPlayed";

        [Tooltip("The key inside (inactive until the tune ends).")]
        public KeyItem key;
        [Tooltip("Hinged lid (pivot on its back edge).")]
        public Transform lid;
        [Tooltip("Spins while the tune plays.")]
        public Transform dancer;
        [Tooltip("Optional winding crank that turns while the tune plays.")]
        public Transform crank;
        [Tooltip("The box's own interact trigger; switched off once opened so the key inside can be aimed at.")]
        public Collider interactZone;
        public float playSeconds = 8f;
        public float noiseRadius = 35f; // walking distance: the kitchen + the whole corridor toward the Watcher (31 m), not the bedroom (39 m)
        [Tooltip("Seconds between noise pulses while playing.")]
        public float noiseInterval = 1f;
        public float lidOpenAngle = -105f;
        public AudioSource tune;

        public State Current { get; private set; } = State.Closed;
        public float PlayProgress => Current == State.Playing ? Mathf.Clamp01((Time.time - m_Started) / playSeconds) : Current == State.Open ? 1f : 0f;

        /// <summary>Raised when the player opens the music box and its tune begins.</summary>
        public static event System.Action<MusicBox> Started;

        public string Prompt => "Open the music box";

        float m_Started;
        float m_NextNoise;
        float m_LidAngle;

        void Start()
        {
            if (key != null) key.gameObject.SetActive(false);
            GameState.Instance.Changed += OnStateChanged;
            OnStateChanged();
        }

        void OnDestroy()
        {
            if (GameState.Exists) GameState.Instance.Changed -= OnStateChanged;
        }

        // Checkpoint restore: a box already played comes back open (with its key if it was not taken).
        void OnStateChanged()
        {
            if (Current != State.Closed || !GameState.Instance.IsCollected(PlayedId)) return;
            Current = State.Open;
            m_LidAngle = lidOpenAngle;
            if (interactZone != null) interactZone.enabled = false;
            ApplyLid();
            ShowKey();
        }

        public bool CanInteract(GameObject interactor) => Current == State.Closed;

        public void Interact(GameObject interactor)
        {
            if (Current != State.Closed) return;
            Current = State.Playing;
            m_Started = Time.time;
            if (interactZone != null) interactZone.enabled = false;
            m_NextNoise = 0f;
            if (tune != null) tune.Play();
            GameState.ShowToast("The music box begins to play...");
            Started?.Invoke(this);
            CutsceneDirector.Instance?.PlayMusicBox(this);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Started = null;

        void Update()
        {
            if (Current == State.Closed) return;

            m_LidAngle = Mathf.MoveTowards(m_LidAngle, lidOpenAngle, 160f * Time.deltaTime);
            ApplyLid();
            if (Current != State.Playing) return;

            if (dancer != null) dancer.Rotate(0f, 90f * Time.deltaTime, 0f, Space.World);
            if (crank != null) crank.Rotate(-90f * Time.deltaTime, 0f, 0f, Space.Self);
            if (Time.time >= m_NextNoise)
            {
                m_NextNoise = Time.time + noiseInterval;
                NoiseSystem.Emit(transform.position, noiseRadius, NoiseType.Puzzle, gameObject);
            }

            if (Time.time - m_Started >= playSeconds) Finish();
        }

        /// <summary>Tune over: the key is there to take.</summary>
        public void Finish()
        {
            Current = State.Open;
            if (tune != null) tune.Stop();
            GameState.Instance.Collect(PlayedId);
            ShowKey();
            GameState.ShowToast("The tune ends. Something glints inside the box.");
        }

        void ShowKey()
        {
            if (key != null && !GameState.Instance.IsCollected(key.CollectId)) key.gameObject.SetActive(true);
        }

        void ApplyLid()
        {
            if (lid != null) lid.localRotation = Quaternion.Euler(m_LidAngle, 0f, 0f);
        }
    }
}
