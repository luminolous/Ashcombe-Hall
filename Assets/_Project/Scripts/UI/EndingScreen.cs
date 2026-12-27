using System.Collections;
using System.Linq;
using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Ashcombe.UI
{
    /// <summary>
    /// Endings (Story Bible): plays the matching first-person 3D ending cutscene via <see cref="CutsceneDirector"/>,
    /// then reveals the upgraded Ending screen (slow Ken Burns zoom on the illustration, ending-specific mood palette,
    /// staggered reveal, stealth rating & run summary, and a "New Ending Unlocked" badge).
    /// Also smoothly fades the Truth card when the Book is unmade before the house begins to fall.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class EndingScreen : MonoBehaviour
    {
        public float fadeSeconds = 1.4f;

        public static bool IsShowing { get; private set; }
        public static bool TruthCardShowing { get; private set; }

        public static string PrefKey(Ending e) => $"Ashcombe.Ending.{e}";

        /// <summary>The ending reached on this difficulty (gallery: "Truth — Hardcore").</summary>
        public static string PrefKey(Ending e, Difficulty d) => $"Ashcombe.Ending.{e}.{d}";

        /// <summary>Every gallery key (tests put the player's gallery back afterwards).</summary>
        public static string[] AllPrefKeys() => System.Enum.GetValues(typeof(Ending)).Cast<Ending>()
            .SelectMany(e => new[] { PrefKey(e) }.Concat(System.Enum.GetValues(typeof(Difficulty)).Cast<Difficulty>().Select(d => PrefKey(e, d))))
            .ToArray();

        /// <summary>Ending illustration: <c>Escape.png</c> / <c>Truth.png</c> / <c>Possessed.png</c> (3:2) in
        /// <c>Assets/_Project/Resources/Endings/</c>.</summary>
        public static Texture2D Art(Ending e) => Resources.Load<Texture2D>("Endings/" + e);

        VisualElement m_Ending, m_Truth, m_Art, m_Divider, m_Buttons;
        Label m_Title, m_Subtitle, m_Illustration, m_Text, m_Rating, m_Stats, m_Badge, m_GameTitle;
        bool m_TruthCardShown;
        bool m_ScreenActive;
        bool m_RevealDone;
        float m_KenBurnsTime;
        Coroutine m_TruthFadeRoutine;

        void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            m_Ending = root.Q("ending");
            m_Truth = root.Q("truth-card");
            m_Title = root.Q<Label>("ending-title");
            m_Subtitle = root.Q<Label>("ending-subtitle");
            m_GameTitle = root.Q<Label>("ending-game-title");
            m_Illustration = root.Q<Label>("ending-illustration");
            m_Art = root.Q("ending-art-image");
            m_Text = root.Q<Label>("ending-text");
            m_Rating = root.Q<Label>("ending-rating");
            m_Stats = root.Q<Label>("ending-stats");
            m_Badge = root.Q<Label>("ending-badge");
            m_Divider = root.Q("ending-divider");
            m_Buttons = root.Q("ending-buttons");
            root.Q<Label>("truth-text").text = StoryText.TruthUnmadeText;
            root.Q<Button>("truth-continue").clicked += CloseTruthCard;
            root.Q<Button>("ending-again").clicked += PlayAgain;
            root.Q<Button>("ending-quit").clicked += Quit;
            m_Ending.style.display = DisplayStyle.None;
            m_Truth.style.display = DisplayStyle.None;
            GameEvents.EndingRequested += Show;
            GameState.Instance.Changed += OnStateChanged;
        }

        static float UiDeltaTime => Time.captureFramerate > 0 ? (1f / Time.captureFramerate) : Time.unscaledDeltaTime;

        void OnDisable()
        {
            GameEvents.EndingRequested -= Show;
            if (GameState.Exists) GameState.Instance.Changed -= OnStateChanged;
            if (CutsceneDirector.Instance != null) CutsceneDirector.Instance.DismissEndingOverlay();
            if (IsShowing || TruthCardShowing) Time.timeScale = 1f;
            IsShowing = TruthCardShowing = false;
            m_ScreenActive = false;
        }

        void Update()
        {
            if (!m_ScreenActive || m_Art == null) return;
            // Subtle slow Ken Burns zoom on the ending illustration
            m_KenBurnsTime += UiDeltaTime;
            float u = Mathf.Clamp01(m_KenBurnsTime / 22f);
            float ease = 1f - (1f - u) * (1f - u);
            float s = Mathf.Lerp(1.0f, 1.075f, ease);
            m_Art.style.scale = new Scale(new Vector3(s, s, 1f));

            // Clicking anywhere while staggered reveal is running finishes the reveal immediately
            if (!m_RevealDone)
            {
                var mouse = Mouse.current;
                var kb = Keyboard.current;
                if ((mouse != null && mouse.leftButton.wasPressedThisFrame)
                    || (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)))
                {
                    m_RevealDone = true;
                }
            }
        }

        // The Book unmade: smooth fade-in of the Truth card, then the house starts to fall.
        void OnStateChanged()
        {
            if (m_TruthCardShown || !GameState.Instance.BookUnmade || Checkpoint.Restoring) return;
            m_TruthCardShown = true;
            TruthCardShowing = true;
            Freeze(true);
            m_Truth.pickingMode = PickingMode.Position;
            m_Truth.style.display = DisplayStyle.Flex;
            if (m_TruthFadeRoutine != null) StopCoroutine(m_TruthFadeRoutine);
            m_TruthFadeRoutine = StartCoroutine(FadeElement(m_Truth, 0f, 1f, 0.55f, hideAtEnd: false));
        }

        void CloseTruthCard()
        {
            TruthCardShowing = false;
            Freeze(false);
            m_Truth.pickingMode = PickingMode.Ignore;
            if (m_TruthFadeRoutine != null) StopCoroutine(m_TruthFadeRoutine);
            m_TruthFadeRoutine = StartCoroutine(FadeElement(m_Truth, m_Truth.resolvedStyle.opacity, 0f, 0.42f, hideAtEnd: true));
        }

        static IEnumerator FadeElement(VisualElement el, float from, float to, float dur, bool hideAtEnd)
        {
            if (el == null) yield break;
            el.style.opacity = from;
            for (float t = 0f; t < dur; t += UiDeltaTime)
            {
                float u = Mathf.Clamp01(t / Mathf.Max(0.01f, dur));
                float ease = u * u * (3f - 2f * u);
                el.style.opacity = Mathf.Lerp(from, to, ease);
                yield return null;
            }
            el.style.opacity = to;
            if (hideAtEnd) el.style.display = DisplayStyle.None;
        }

        public void Show(Ending ending)
        {
            if (IsShowing) return;
            IsShowing = true;
            var s = GameState.Instance;
            bool newlyUnlocked = PlayerPrefs.GetInt(PrefKey(ending), 0) == 0;
            PlayerPrefs.SetInt(PrefKey(ending), 1);
            PlayerPrefs.SetInt(PrefKey(ending, GameDifficulty.Current), 1);
            PlayerPrefs.Save();
            Checkpoint.Clear();

            m_Ending.EnableInClassList("mood-truth", ending == Ending.Truth);
            m_Ending.EnableInClassList("mood-escape", ending == Ending.Escape);
            m_Ending.EnableInClassList("mood-possessed", ending == Ending.Possessed);

            if (m_Badge != null) m_Badge.style.display = newlyUnlocked ? DisplayStyle.Flex : DisplayStyle.None;
            m_Title.text = StoryText.EndingTitle(ending);
            m_Subtitle.text = "“" + StoryText.EndingSubtitle(ending) + "”";
            var art = Art(ending);
            m_Art.style.backgroundImage = art != null ? new StyleBackground(art) : new StyleBackground(StyleKeyword.None);
            m_Illustration.text = art != null ? "" : StoryText.EndingIllustration(ending);
            m_Text.text = StoryText.EndingText(ending);

            string rating = StoryText.Rating(s.FullDetections, s.SharedAlerts);
            m_Rating.text = $"{GameDifficulty.Name(GameDifficulty.Current)}   ·   Stealth Rating: {rating.ToUpperInvariant()}";
            if (m_Stats != null)
                m_Stats.text = $"Notes {s.NotesCollected} / {StoryText.NoteCount}   ·   Full detections {s.FullDetections}   ·   Shared alerts {s.SharedAlerts}";

            var player = PlayerController.Instance;
            if (player != null) player.InputLocked = true;

            StartCoroutine(RunEndingFlow(ending));
        }

        IEnumerator RunEndingFlow(Ending ending)
        {
            // Play the first-person 3D ending cutscene first (skippable via [Space / Esc])
            if (CutsceneDirector.Instance != null)
            {
                bool done = false;
                CutsceneDirector.Instance.PlayEndingCutscene(ending, () => done = true);
                while (!done) yield return null;
            }

            yield return StartCoroutine(RevealEndingScreen());
        }

        IEnumerator RevealEndingScreen()
        {
            m_ScreenActive = true;
            m_RevealDone = false;
            m_KenBurnsTime = 0f;
            if (m_Art != null) m_Art.style.scale = new Scale(Vector3.one);

            // Hide right-hand blocks initially for staggered cinematic reveal
            VisualElement[] stages = { m_Badge, m_GameTitle, m_Title, m_Subtitle, m_Divider, m_Text, m_Rating, m_Stats, m_Buttons };
            foreach (var el in stages)
                if (el != null) el.style.opacity = 0f;

            m_Ending.style.opacity = 0f;
            m_Ending.style.display = DisplayStyle.Flex;

            // Fade backdrop & illustration in over the cutscene veil (zero flash of the 3D scene!)
            float fadeDur = Mathf.Max(0.4f, fadeSeconds * 0.7f);
            for (float t = 0f; t < fadeDur && !m_RevealDone; t += UiDeltaTime)
            {
                float u = Mathf.Clamp01(t / fadeDur);
                m_Ending.style.opacity = u * u * (3f - 2f * u);
                yield return null;
            }
            m_Ending.style.opacity = 1f;
            if (CutsceneDirector.Instance != null) CutsceneDirector.Instance.DismissEndingOverlay();
            Freeze(true);

            // Staggered reveal: Badge/Title -> Divider/Epilogue -> Rating/Stats -> Buttons
            yield return RevealGroup(new[] { m_Badge, m_GameTitle, m_Title, m_Subtitle }, 0.45f);
            yield return RevealGroup(new[] { m_Divider, m_Text }, 0.55f);
            yield return RevealGroup(new[] { m_Rating, m_Stats }, 0.40f);
            yield return RevealGroup(new[] { m_Buttons }, 0.35f);

            foreach (var el in stages)
                if (el != null) el.style.opacity = 1f;
            m_RevealDone = true;
        }

        IEnumerator RevealGroup(VisualElement[] group, float dur)
        {
            if (m_RevealDone) yield break;
            for (float t = 0f; t < dur && !m_RevealDone; t += UiDeltaTime)
            {
                float u = Mathf.Clamp01(t / dur);
                float ease = u * u * (3f - 2f * u);
                foreach (var el in group)
                    if (el != null) el.style.opacity = ease;
                yield return null;
            }
            foreach (var el in group)
                if (el != null) el.style.opacity = 1f;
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
