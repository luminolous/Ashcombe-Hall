using System.Collections;
using System.Linq;
using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ashcombe.UI
{
    /// <summary>
    /// Endings (Story Bible): each = illustration + epilogue + stealth rating (Ghost / Shadow / Noisy from
    /// <see cref="GameState.FullDetections"/> and <see cref="GameState.SharedAlerts"/>). Reached endings are saved in
    /// PlayerPrefs for the main menu gallery. Also shows the Truth card when the Book is unmade, before the house falls.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class EndingScreen : MonoBehaviour
    {
        public float fadeSeconds = 1.5f;

        public static bool IsShowing { get; private set; }
        public static bool TruthCardShowing { get; private set; }

        public static string PrefKey(Ending e) => $"Ashcombe.Ending.{e}";

        /// <summary>The ending reached on this difficulty (gallery: "Truth — Hardcore").</summary>
        public static string PrefKey(Ending e, Difficulty d) => $"Ashcombe.Ending.{e}.{d}";

        /// <summary>Every gallery key (tests put the player's gallery back afterwards).</summary>
        public static string[] AllPrefKeys() => System.Enum.GetValues(typeof(Ending)).Cast<Ending>()
            .SelectMany(e => new[] { PrefKey(e) }.Concat(System.Enum.GetValues(typeof(Difficulty)).Cast<Difficulty>().Select(d => PrefKey(e, d))))
            .ToArray();

        /// <summary>Ending illustration: drop <c>Escape.png</c> / <c>Truth.png</c> / <c>Possessed.png</c> (3:2) into
        /// <c>Assets/_Project/Resources/Endings/</c>. Null while it does not exist yet.</summary>
        public static Texture2D Art(Ending e) => Resources.Load<Texture2D>("Endings/" + e);

        VisualElement m_Ending, m_Truth;
        Label m_Title, m_Subtitle, m_Illustration, m_Text, m_Rating;
        VisualElement m_Art;
        bool m_TruthCardShown;

        void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            m_Ending = root.Q("ending");
            m_Truth = root.Q("truth-card");
            m_Title = root.Q<Label>("ending-title");
            m_Subtitle = root.Q<Label>("ending-subtitle");
            m_Illustration = root.Q<Label>("ending-illustration");
            m_Art = root.Q("ending-art-image");
            m_Text = root.Q<Label>("ending-text");
            m_Rating = root.Q<Label>("ending-rating");
            root.Q<Label>("truth-text").text = StoryText.TruthUnmadeText;
            root.Q<Button>("truth-continue").clicked += CloseTruthCard;
            root.Q<Button>("ending-again").clicked += PlayAgain;
            root.Q<Button>("ending-quit").clicked += Quit;
            m_Ending.style.display = DisplayStyle.None;
            m_Truth.style.display = DisplayStyle.None;
            GameEvents.EndingRequested += Show;
            GameState.Instance.Changed += OnStateChanged;
        }

        void OnDisable()
        {
            GameEvents.EndingRequested -= Show;
            if (GameState.Exists) GameState.Instance.Changed -= OnStateChanged;
            if (IsShowing || TruthCardShowing) Time.timeScale = 1f;
            IsShowing = TruthCardShowing = false;
        }

        // The Book unmade: the Truth card, then the house starts to fall.
        void OnStateChanged()
        {
            if (m_TruthCardShown || !GameState.Instance.BookUnmade || Checkpoint.Restoring) return;
            m_TruthCardShown = true;
            TruthCardShowing = true;
            Freeze(true);
            m_Truth.style.display = DisplayStyle.Flex;
        }

        void CloseTruthCard()
        {
            TruthCardShowing = false;
            m_Truth.style.display = DisplayStyle.None;
            Freeze(false);
        }

        public void Show(Ending ending)
        {
            if (IsShowing) return;
            IsShowing = true;
            var s = GameState.Instance;
            PlayerPrefs.SetInt(PrefKey(ending), 1);
            PlayerPrefs.SetInt(PrefKey(ending, GameDifficulty.Current), 1);
            PlayerPrefs.Save();
            Checkpoint.Clear();

            m_Title.text = StoryText.EndingTitle(ending);
            m_Subtitle.text = "“" + StoryText.EndingSubtitle(ending) + "”";
            // The illustration, once it exists (Resources/Endings/<Ending>.png); until then its description.
            var art = Art(ending);
            m_Art.style.backgroundImage = art != null ? new StyleBackground(art) : new StyleBackground(StyleKeyword.None);
            m_Illustration.text = art != null ? "" : StoryText.EndingIllustration(ending);
            m_Text.text = StoryText.EndingText(ending);
            string rating = StoryText.Rating(s.FullDetections, s.SharedAlerts);
            m_Rating.text = $"{GameDifficulty.Name(GameDifficulty.Current)}   —   stealth rating: {rating.ToUpperInvariant()}   —   full detections {s.FullDetections}, shared alerts {s.SharedAlerts}";

            var player = PlayerController.Instance;
            if (player != null) player.InputLocked = true;
            StartCoroutine(FadeIn());
        }

        IEnumerator FadeIn()
        {
            m_Ending.style.opacity = 0f;
            m_Ending.style.display = DisplayStyle.Flex;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / fadeSeconds)
            {
                m_Ending.style.opacity = t;
                yield return null;
            }
            m_Ending.style.opacity = 1f;
            Freeze(true);
        }

        static void Freeze(bool frozen)
        {
            Time.timeScale = frozen ? 0f : 1f;
            var player = PlayerController.Instance;
            if (player != null) player.InputLocked = frozen;
            PlayerController.LockCursor(!frozen);
        }

        static void PlayAgain()
        {
            Time.timeScale = 1f;
            Checkpoint.Clear();
            PlayerCaughtHandler.ReloadActiveScene();
        }

        /// <summary>Owner: Quit leads back to the main menu (the menu has its own Quit).</summary>
        static void Quit() => SceneFlow.ToMainMenu();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => IsShowing = TruthCardShowing = false;
    }
}
