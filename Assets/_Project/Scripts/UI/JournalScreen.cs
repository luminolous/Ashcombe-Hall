using System.Text;
using Ashcombe.Core;
using Ashcombe.Player;
using Ashcombe.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ashcombe.UI
{
    /// <summary>
    /// The journal ([Tab]): the Rules for the Keeper and Eleanor's notes found so far. The torn seventh rule is
    /// shown with the Order's handwritten replacement until all five notes restore the true one. Opening it pauses
    /// the game. Taking a page opens the journal on it.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class JournalScreen : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }

        /// <summary>Raised right after the journal closes, carrying the last open page (-1 = Rules, 0..4 = notes, -3 = Eleanor's card).</summary>
        public static event System.Action<int> Closed;

        VisualElement m_Root;
        Label m_Title, m_Body, m_Count;
        Button m_Rules, m_Mirror, m_Card;
        const int k_MirrorPage = -2;
        const int k_CardPage = -3;
        readonly Button[] m_Notes = new Button[StoryText.NoteCount];
        int m_Page = -1;
        float m_TimeScale = 1f;

        void OnEnable()
        {
            var doc = GetComponent<UIDocument>().rootVisualElement;
            m_Root = doc.Q("journal");
            m_Title = doc.Q<Label>("journal-title");
            m_Body = doc.Q<Label>("journal-body");
            m_Count = doc.Q<Label>("journal-count");
            m_Rules = doc.Q<Button>("entry-rules");
            m_Rules.clicked += () => Show(-1);
            m_Mirror = doc.Q<Button>("entry-mirror");
            m_Mirror.clicked += () => Show(k_MirrorPage);
            m_Card = doc.Q<Button>("entry-card");
            m_Card.clicked += () => Show(k_CardPage);
            for (int i = 0; i < m_Notes.Length; i++)
            {
                int index = i;
                m_Notes[i] = doc.Q<Button>($"entry-note-{i}");
                m_Notes[i].clicked += () => Show(index);
            }
            m_Root.style.display = DisplayStyle.None;
            JournalPickup.Taken += OnTaken;
            LoreItem.Opened += OnCard;
        }

        void OnCard()
        {
            var player = PlayerController.Instance;
            if (player != null && CanOpen(player)) Open(k_CardPage);
        }

        void OnDisable()
        {
            JournalPickup.Taken -= OnTaken;
            LoreItem.Opened -= OnCard;
            if (IsOpen) Close();
        }

        void Update()
        {
            var player = PlayerController.Instance;
            if (player == null) return;
            var input = player.GetComponent<PlayerInputReader>();
            if (input == null) return;

            if (IsOpen)
            {
                if (input.JournalPressed || input.PausePressed) Close();
                return;
            }

            if (input.JournalPressed && CanOpen(player)) Open(m_Page);
        }

        static bool CanOpen(PlayerController player)
        {
            if (player.InputLocked) return false; // transitions, death
            var health = player.GetComponent<PlayerHealth>();
            return health == null || !health.IsDead;
        }

        void OnTaken(int page)
        {
            var player = PlayerController.Instance;
            if (player != null && CanOpen(player)) Open(page);
        }

        public void Open(int page)
        {
            var player = PlayerController.Instance;
            if (player == null) return;
            IsOpen = true;
            m_TimeScale = Time.timeScale;
            Time.timeScale = 0f;
            player.InputLocked = true;
            PlayerController.LockCursor(false);
            m_Root.style.display = DisplayStyle.Flex;
            GameAudio.Play2D(GameAudio.Bank != null ? GameAudio.Bank.pagePickup : null, 0.6f);
            Show(page);
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            Time.timeScale = m_TimeScale > 0f ? m_TimeScale : 1f;
            m_Root.style.display = DisplayStyle.None;
            var player = PlayerController.Instance;
            if (player != null)
            {
                player.InputLocked = false;
                PlayerController.LockCursor(true);
            }
            Closed?.Invoke(m_Page);
        }

        void Show(int page)
        {
            var state = GameState.Instance;
            m_Rules.SetEnabled(state.HasRules);
            m_Rules.text = state.HasRules ? StoryText.RulesTitle : "— missing —";
            for (int i = 0; i < m_Notes.Length; i++)
            {
                bool has = state.HasNote(i);
                m_Notes[i].SetEnabled(has);
                m_Notes[i].text = has ? StoryText.NoteTitles[i] : "— missing —";
            }
            m_Count.text = $"Eleanor's notes {state.NotesCollected} / {StoryText.NoteCount}";
            m_Mirror.style.display = state.MirrorCodeSeen ? DisplayStyle.Flex : DisplayStyle.None;
            bool card = state.IsCollected(StoryText.CardId);
            m_Card.style.display = card ? DisplayStyle.Flex : DisplayStyle.None;
            m_Card.EnableInClassList("selected", page == k_CardPage && card);
            if (page == k_CardPage && card)
            {
                m_Page = page;
                m_Rules.EnableInClassList("selected", false);
                m_Mirror.EnableInClassList("selected", false);
                for (int i = 0; i < m_Notes.Length; i++) m_Notes[i].EnableInClassList("selected", false);
                m_Title.text = StoryText.CardTitle;
                m_Body.text = StoryText.CardText;
                return;
            }
            if (page == k_CardPage) page = -1;

            if (page == k_MirrorPage && state.MirrorCodeSeen)
            {
                m_Page = page;
                m_Rules.EnableInClassList("selected", false);
                for (int i = 0; i < m_Notes.Length; i++) m_Notes[i].EnableInClassList("selected", false);
                m_Mirror.EnableInClassList("selected", true);
                m_Title.text = "The mirror";
                m_Body.text = "Written in soot on the bedroom mirror, readable only by the light of all three candles:\n\n" +
                              $"<size=200%><b>{state.RitualCode}</b></size>\n\nFour digits. The Ritual Wing door has a lock with four dials.";
                return;
            }
            m_Mirror.EnableInClassList("selected", false);
            if (page == k_MirrorPage) page = -1;

            // Fall back to something readable.
            if (page < 0 && !state.HasRules) page = FirstNote(state);
            if (page >= 0 && !state.HasNote(page)) page = state.HasRules ? -1 : FirstNote(state);
            m_Page = page;

            m_Rules.EnableInClassList("selected", page == -1 && state.HasRules);
            for (int i = 0; i < m_Notes.Length; i++) m_Notes[i].EnableInClassList("selected", page == i);

            if (page == -1 && state.HasRules)
            {
                m_Title.text = StoryText.RulesTitle;
                m_Body.text = RulesText(state.AllNotes);
            }
            else if (page >= 0)
            {
                m_Title.text = StoryText.NoteTitles[page];
                m_Body.text = StoryText.Notes[page];
            }
            else
            {
                m_Title.text = "";
                m_Body.text = "<i>Nothing written here yet.</i>";
            }
        }

        static int FirstNote(GameState state)
        {
            for (int i = 0; i < StoryText.NoteCount; i++)
                if (state.HasNote(i)) return i;
            return -1;
        }

        static string RulesText(bool trueSeventh)
        {
            var sb = new StringBuilder();
            sb.Append("<i>").Append(StoryText.RulesCover).Append("</i>\n\n");
            for (int i = 0; i < StoryText.Rules.Length; i++)
                sb.Append("<b>").Append(i + 1).Append(".</b> ").Append(StoryText.Rules[i]).Append("\n\n");
            sb.Append("<b>7.</b> ").Append(StoryText.Rule7Torn).Append("\n\n");
            // The Order's replacement, handwritten (italics) on the back page: no label, it should pass for the rule.
            // Once Eleanor's notes restore the true one, the fake is struck through.
            string fake = "<i>" + StoryText.Rule7Fake + "</i>";
            if (!trueSeventh) sb.Append(fake);
            else sb.Append("<s>").Append(fake).Append("</s>\n\n<b>7.</b> ").Append(StoryText.Rule7True);
            return sb.ToString();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            IsOpen = false;
            Closed = null;
        }
    }
}
