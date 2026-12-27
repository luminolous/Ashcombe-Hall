using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ashcombe.Core
{
    /// <summary>
    /// The story state every branch reads (Story Bible: notesCollected, sigilOrderSolved, hasBook, bookUnmade,
    /// fullDetections, sharedAlerts), plus what was picked up and which doors were unlocked (for checkpoints).
    /// One per scene, created on first use.
    /// </summary>
    public class GameState : MonoBehaviour
    {
        [Serializable]
        public class Data
        {
            public int notesCollected;
            public bool sigilOrderSolved;
            public bool hasBook;
            public bool bookUnmade;
            public int fullDetections;
            public int sharedAlerts;
            [Tooltip("4-digit Ritual Wing code, rolled once per game (kept by checkpoints).")]
            public string ritualCode = "";
            public List<string> collected = new List<string>();
            public List<string> unlockedDoors = new List<string>();
            public List<string> dialoguesSeen = new List<string>();

            public Data Clone()
            {
                var d = (Data)MemberwiseClone();
                d.collected = new List<string>(collected);
                d.unlockedDoors = new List<string>(unlockedDoors);
                d.dialoguesSeen = new List<string>(dialoguesSeen);
                return d;
            }
        }

        static GameState s_Instance;

        public static GameState Instance
        {
            get
            {
                if (s_Instance == null) s_Instance = FindAnyObjectByType<GameState>();
                if (s_Instance == null) s_Instance = new GameObject("Game State").AddComponent<GameState>();
                return s_Instance;
            }
        }

        public static bool Exists => s_Instance != null;

        [SerializeField] Data m_Data = new Data();

        public int NotesCollected => m_Data.notesCollected;
        public bool SigilOrderSolved => m_Data.sigilOrderSolved;
        public bool HasBook => m_Data.hasBook;
        public bool BookUnmade => m_Data.bookUnmade;
        public int FullDetections => m_Data.fullDetections;
        public int SharedAlerts => m_Data.sharedAlerts;
        public bool HasRules => IsCollected(StoryText.RulesId);
        public bool AllNotes => m_Data.notesCollected >= StoryText.NoteCount;

        public const string MirrorCodeId = "MirrorCode";

        /// <summary>The Ritual Wing door code written on the bedroom mirror. Rolled on first use.</summary>
        public string RitualCode
        {
            get
            {
                if (string.IsNullOrEmpty(m_Data.ritualCode)) m_Data.ritualCode = UnityEngine.Random.Range(1000, 10000).ToString();
                return m_Data.ritualCode;
            }
        }

        public bool MirrorCodeSeen => IsCollected(MirrorCodeId);

        /// <summary>Anything changed (UI refresh).</summary>
        public event Action Changed;

        /// <summary>Short on-screen message (pickups, checkpoints).</summary>
        public static event Action<string> Toast;

        public static void ShowToast(string message) => Toast?.Invoke(message);

        /// <summary>Protagonist inner monologue subtitle (speaker, line, urgent).</summary>
        public static event Action<string, string, bool> Dialogue;

        public static void ShowDialogue(string line, bool urgent = false, string speaker = StoryText.ProtagonistLabel)
        {
            if (!string.IsNullOrEmpty(line)) Dialogue?.Invoke(speaker, line, urgent);
        }

        public bool HasSeenDialogue(string id) => !string.IsNullOrEmpty(id) && m_Data.dialoguesSeen.Contains(id);

        public bool MarkDialogueSeen(string id)
        {
            if (string.IsNullOrEmpty(id) || m_Data.dialoguesSeen.Contains(id)) return false;
            m_Data.dialoguesSeen.Add(id);
            return true;
        }

        void Awake()
        {
            if (s_Instance != null && s_Instance != this)
            {
                Destroy(this);
                return;
            }
            s_Instance = this;
        }

        void OnEnable()
        {
            GameEvents.ChaseStarted += OnChaseStarted;
            GameEvents.SharedAlert += OnSharedAlert;
        }

        void OnDisable()
        {
            GameEvents.ChaseStarted -= OnChaseStarted;
            GameEvents.SharedAlert -= OnSharedAlert;
        }

        void OnDestroy()
        {
            if (s_Instance == this) s_Instance = null;
        }

        void Start() => Checkpoint.ApplyPendingRestore(this);

        // ---------- Pickups ----------

        public bool IsCollected(string id) => m_Data.collected.Contains(id);

        public bool HasNote(int index) => IsCollected(StoryText.NoteId(index));

        /// <summary>Put back in the world (a dropped key): no longer counted, so checkpoints leave it where it was.</summary>
        public void Uncollect(string id)
        {
            if (m_Data.collected.Remove(id)) Changed?.Invoke();
        }

        public void Collect(string id)
        {
            if (string.IsNullOrEmpty(id) || m_Data.collected.Contains(id)) return;
            m_Data.collected.Add(id);

            if (id.StartsWith("Note"))
            {
                int before = m_Data.notesCollected;
                m_Data.notesCollected = 0;
                for (int i = 0; i < StoryText.NoteCount; i++)
                    if (HasNote(i)) m_Data.notesCollected++;
                if (before < StoryText.NoteCount && AllNotes)
                    ShowToast("The true seventh rule is written in your journal.");
            }
            Changed?.Invoke();
        }

        public void RecordDoorUnlocked(string doorName)
        {
            if (string.IsNullOrEmpty(doorName) || m_Data.unlockedDoors.Contains(doorName)) return;
            m_Data.unlockedDoors.Add(doorName);
            Changed?.Invoke();
        }

        public bool IsDoorUnlocked(string doorName) => m_Data.unlockedDoors.Contains(doorName);

        // ---------- Story flags (set by later puzzles) ----------

        public void SetSigilOrderSolved() { m_Data.sigilOrderSolved = true; Changed?.Invoke(); }
        public void SetHasBook() { m_Data.hasBook = true; Changed?.Invoke(); }
        public void SetBookUnmade() { m_Data.bookUnmade = true; Changed?.Invoke(); }

        // ---------- Stealth rating counters ----------

        void OnChaseStarted(Component ghost)
        {
            // A Watcher's scream sends every eye at once: that is one Shared Alert, not several detections.
            if (ghost is Ashcombe.AI.GhostBrain brain && brain.IsHunting) return;
            m_Data.fullDetections++;
            Changed?.Invoke();
        }

        void OnSharedAlert(Component source, Vector3 position)
        {
            m_Data.sharedAlerts++;
            Changed?.Invoke();
        }

        // ---------- Checkpoints ----------

        public Data Capture() => m_Data.Clone();

        public void Apply(Data data)
        {
            m_Data = data.Clone();
            Changed?.Invoke();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Instance = null;
            Toast = null;
            Dialogue = null;
        }
    }
}
