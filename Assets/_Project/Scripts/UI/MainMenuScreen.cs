using System.Collections;
using System.Linq;
using Ashcombe.Core;
using Ashcombe.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Ashcombe.UI
{
    /// <summary>
    /// Main menu (<c>_Project/UI/MainMenu.uxml</c>, scene <c>MainMenu</c>): Play, How to Play, Endings (gallery, Story
    /// Bible: three slots that read "? ? ?" until reached), Settings, Quit. Play runs the 3-screen intro while
    /// Ashcombe Hall loads in the background, then goes straight into the Foyer.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class MainMenuScreen : MonoBehaviour
    {
        public enum Page { Title, HowTo, Endings, Settings, Intro, Loading, Difficulty }

        public SoundBank bank;
        [Tooltip("Menu music (looping). Its volume follows Settings > Music.")]
        public AudioSource music;
        [Range(0f, 1f)] public float musicVolume = 0.6f;
        public string gameScene = SceneFlow.GameScene;
        [Tooltip("An intro page stays at least this long before a click moves on.")]
        public float introMinSeconds = 0.7f;
        public float fadeSeconds = 0.8f;
        [Tooltip("Play shows the loading screen at least this long before the intro (owner: no text straight away).")]
        public float loadingMinSeconds = 3f;

        public Page Current { get; private set; }
        public int IntroPage { get; private set; }
        /// <summary>Play was pressed: the loading screen, then the intro.</summary>
        public bool Starting { get; private set; }
        /// <summary>The intro is over and the game scene is being activated.</summary>
        public bool Entering { get; private set; }

        static readonly (string key, string action)[] k_Controls =
        {
            ("W A S D", "Move"),
            ("Mouse", "Look"),
            ("Shift", "Run (loud, uses stamina)"),
            ("C / Ctrl", "Crouch (quiet)"),
            ("Space", "Jump"),
            ("E", "Interact, hide, pick up"),
            ("1  2  3", "Hold the key / flashlight / bottle"),
            ("F", "Flashlight on / off"),
            ("Left click  ·  Q", "Throw  ·  Drop"),
            ("R", "Inventory (right-click to use)"),
            ("Tab  ·  Esc", "Journal  ·  Pause"),
        };

        static readonly string[] k_Tips =
        {
            "Darkness hides you. Candlelight gives you away.",
            "Walk. Running, jumping and slammed doors are heard.",
            "Hide in a wardrobe. A Volac only opens them if it saw you vanish; the Effigy, if it heard you close by.",
            "The Volac notice what you change: an open door, a candle lit or put out.",
            "A Volac bursts when it reaches you. The green spirit heals.",
            "The Effigy is blind and hunts by sound. The Watcher only sees, and screams.",
            "Read every note. Not every rule is true.",
        };

        VisualElement m_Root, m_Fade, m_LoadingFill, m_IntroScreen;
        VisualElement[] m_Pages, m_IntroPages;
        Label m_EndingsCount, m_LoadingText, m_IntroStep;
        SettingsPanel m_Settings;
        AudioSource m_Ui, m_IntroSfx;
        MenuBackdrop m_Backdrop;
        Coroutine m_RevealRoutine;
        AsyncOperation m_Load;
        float m_PageShownAt;
        float m_MusicLevel, m_MusicGoal, m_MusicFadeSeconds = 2.5f;

        static readonly string[] k_IntroSteps = { "I  ·  III", "II  ·  III", "III  ·  III" };

        void OnEnable()
        {
            m_Root = GetComponent<UIDocument>().rootVisualElement;
            m_Pages = new[]
            {
                m_Root.Q("title-screen"), m_Root.Q("howto-screen"), m_Root.Q("endings-screen"),
                m_Root.Q("settings-screen"), m_Root.Q("intro-screen"), m_Root.Q("loading-screen"),
                m_Root.Q("difficulty-screen")
            };
            m_IntroScreen = m_Root.Q("intro-screen");
            m_IntroPages = new[] { m_Root.Q("intro-1"), m_Root.Q("intro-2"), m_Root.Q("intro-3") };
            m_IntroStep = m_Root.Q<Label>("intro-step");
            m_Fade = m_Root.Q("menu-fade");
            m_LoadingFill = m_Root.Q("loading-fill");
            m_LoadingText = m_Root.Q<Label>("loading-text");
            m_EndingsCount = m_Root.Q<Label>("endings-count");
            m_Backdrop = FindAnyObjectByType<MenuBackdrop>();

            m_Root.Q<Button>("menu-play").clicked += () => Show(Page.Difficulty);
            m_Root.Q<Button>("difficulty-back").clicked += () => Show(Page.Title);
            m_Root.Q<Button>("menu-howto").clicked += () => Show(Page.HowTo);
            m_Root.Q<Button>("menu-endings").clicked += () => Show(Page.Endings);
            m_Root.Q<Button>("menu-settings").clicked += () => Show(Page.Settings);
            m_Root.Q<Button>("menu-quit").clicked += SceneFlow.QuitGame;
            m_Root.Q<Button>("howto-back").clicked += () => Show(Page.Title);
            m_Root.Q<Button>("endings-back").clicked += () => Show(Page.Title);
            m_Settings = new SettingsPanel(m_Root.Q("settings-panel"), () => Show(Page.Title));

            BuildHowTo();
            BuildDifficulty();
            m_Root.Q<Label>("intro-place").text = StoryText.IntroLetterPlace;
            m_Root.Q<Label>("intro-letter").text = StoryText.IntroLetter;
            m_Root.Q<Label>("intro-sign").text = StoryText.IntroLetterSign;
            m_Root.Q<Label>("intro-narration").text = StoryText.IntroNarration;
            string objectiveLines = StoryText.IntroObjective.Replace(". ", ".\n");
            m_Root.Q<Label>("intro-objective").text = objectiveLines;
            var objParts = objectiveLines.Split('\n');
            for (int i = 0; i < 3; i++)
            {
                var lbl = m_Root.Q<Label>($"intro-obj-{i + 1}");
                if (lbl != null) lbl.text = i < objParts.Length ? objParts[i] : "";
            }

            m_Ui = gameObject.AddComponent<AudioSource>();
            m_Ui.playOnAwake = false;
            m_Ui.spatialBlend = 0f;
            m_IntroSfx = gameObject.AddComponent<AudioSource>();
            m_IntroSfx.playOnAwake = false;
            m_IntroSfx.spatialBlend = 0f;
            m_Root.Query<Button>().ForEach(b =>
            {
                b.RegisterCallback<ClickEvent>(_ => PlayUi(bank != null ? bank.uiClick : null));
                b.RegisterCallback<PointerEnterEvent>(_ => PlayUi(bank != null ? bank.uiHover : null));
            });

            GameSettings.Changed += ApplyMusicVolume;
            Show(Page.Title);
        }

        void OnDisable() => GameSettings.Changed -= ApplyMusicVolume;

        void Start()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            if (music != null)
            {
                music.loop = true;
                music.volume = 0f;
                music.Play();
                FadeMusicTo(1f, 2.5f);
            }
            StartCoroutine(FadeIn());
        }

        float MusicTarget => musicVolume * GameSettings.MusicVolume;

        void ApplyMusicVolume()
        {
            if (music != null) music.volume = m_MusicLevel * MusicTarget;
        }

        void FadeMusicTo(float level, float seconds)
        {
            m_MusicGoal = level;
            m_MusicFadeSeconds = Mathf.Max(0.01f, seconds);
        }

        // ---------- Pages ----------

        public void Show(Page page)
        {
            Current = page;
            for (int i = 0; i < m_Pages.Length; i++) m_Pages[i].EnableInClassList("shown", i == (int)page);
            if (page == Page.Endings) BuildEndings();
            if (page == Page.Settings) m_Settings.Refresh();
            if (page != Page.Intro && m_Backdrop != null) m_Backdrop.SetIntroStage(-1);
            m_PageShownAt = Time.unscaledTime;
        }

        void Update()
        {
            m_MusicLevel = Mathf.MoveTowards(m_MusicLevel, m_MusicGoal, Time.unscaledDeltaTime / m_MusicFadeSeconds);
            ApplyMusicVolume();

            var kb = Keyboard.current;
            bool esc = kb != null && kb.escapeKey.wasPressedThisFrame;
            switch (Current)
            {
                case Page.HowTo:
                case Page.Difficulty:
                case Page.Endings:
                case Page.Settings:
                    if (esc) Show(Page.Title);
                    break;
                case Page.Intro:
                    if (esc) FinishIntro();
                    else if (AdvancePressed(kb) && Time.unscaledTime - m_PageShownAt >= introMinSeconds) NextIntroPage();
                    break;
            }
        }

        static bool AdvancePressed(Keyboard kb)
        {
            var mouse = Mouse.current;
            return (mouse != null && mouse.leftButton.wasPressedThisFrame)
                   || (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame));
        }

        // ---------- Play: intro while the house loads ----------

        public void Play()
        {
            if (m_Load != null) return;
            Checkpoint.Clear();
            if (SceneFlow.CanLoad(gameScene))
            {
                m_Load = SceneManager.LoadSceneAsync(gameScene);
                m_Load.allowSceneActivation = false;
            }
            else Debug.LogError($"[Ashcombe] Scene '{gameScene}' is not in the build list (menu: Ashcombe > Build Main Menu).");
            Starting = true;
            StartCoroutine(LoadingThenIntro());
        }

        /// <summary>Fade to the loading screen (logo, bar, a tip) while the house loads, then into the intro.</summary>
        IEnumerator LoadingThenIntro()
        {
            yield return Fade(0f, 1f);
            Show(Page.Loading);
            m_LoadingFill.style.width = Length.Percent(0f);
            m_LoadingText.text = k_Tips[Random.Range(0, k_Tips.Length)];
            FadeMusicTo(0.45f, 2f);
            yield return Fade(1f, 0f);

            float start = Time.unscaledTime;
            while (true)
            {
                float byTime = Mathf.Clamp01((Time.unscaledTime - start) / loadingMinSeconds);
                float byLoad = m_Load != null ? Mathf.Clamp01(m_Load.progress / 0.9f) : 1f;
                m_LoadingFill.style.width = Length.Percent(Mathf.Min(byTime, byLoad) * 100f);
                if (byTime >= 1f && byLoad >= 1f) break;
                yield return null;
            }
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Fade(0f, 1f);
            Show(Page.Intro);
            ShowIntroPage(0);
            yield return Fade(1f, 0f);
            m_PageShownAt = Time.unscaledTime;
        }

        void ShowIntroPage(int index)
        {
            IntroPage = index;
            for (int i = 0; i < m_IntroPages.Length; i++)
            {
                m_IntroPages[i].EnableInClassList("shown", i == index);
                if (m_IntroScreen != null) m_IntroScreen.EnableInClassList($"intro-stage-{i}", i == index);
            }
            if (m_IntroStep != null && index >= 0 && index < k_IntroSteps.Length)
                m_IntroStep.text = k_IntroSteps[index];
            if (m_Backdrop != null) m_Backdrop.SetIntroStage(index);

            if (m_RevealRoutine != null) StopCoroutine(m_RevealRoutine);
            m_RevealRoutine = StartCoroutine(RevealIntroPage(index));
            PlayIntroCue(index);
            m_PageShownAt = Time.unscaledTime;
        }

        IEnumerator RevealIntroPage(int index)
        {
            if (index < 0 || index >= m_IntroPages.Length) yield break;
            var items = m_IntroPages[index].Query(className: "intro-reveal").ToList();
            foreach (var el in items) el.RemoveFromClassList("visible");

            // Wait one frame so UI Toolkit registers the initial hidden transform/opacity before transitioning.
            yield return null;

            float stepDelay = index == 2 ? 0.28f : (index == 0 ? 0.16f : 0.12f);
            for (int i = 0; i < items.Count; i++)
            {
                items[i].AddToClassList("visible");
                if (i + 1 < items.Count)
                    yield return new WaitForSecondsRealtime(stepDelay);
            }
            m_RevealRoutine = null;
        }

        void PlayIntroCue(int index)
        {
            if (bank == null || m_IntroSfx == null) return;
            float vol = GameSettings.SfxVolume;
            if (vol <= 0.001f) return;

            if (index == 0 && bank.pagePickup != null)
            {
                m_IntroSfx.pitch = 0.94f;
                m_IntroSfx.PlayOneShot(bank.pagePickup, 0.7f * vol);
            }
            else if (index == 1 && bank.introSting != null)
            {
                m_IntroSfx.pitch = 1.0f;
                m_IntroSfx.PlayOneShot(bank.introSting, 0.62f * vol);
            }
            else if (index == 2 && bank.introSting != null)
            {
                m_IntroSfx.pitch = 0.86f;
                m_IntroSfx.PlayOneShot(bank.introSting, 0.50f * vol);
            }
        }

        public void NextIntroPage()
        {
            if (IntroPage + 1 < m_IntroPages.Length) ShowIntroPage(IntroPage + 1);
            else FinishIntro();
        }

        public void FinishIntro()
        {
            if (Entering) return;
            Entering = true;
            StartCoroutine(EnterHouse());
        }

        IEnumerator EnterHouse()
        {
            FadeMusicTo(0f, fadeSeconds * 2f);
            if (m_Load != null && m_Load.progress < 0.9f)
            {
                Show(Page.Loading);
                while (m_Load.progress < 0.9f)
                {
                    m_LoadingFill.style.width = Length.Percent(Mathf.Clamp01(m_Load.progress / 0.9f) * 100f);
                    yield return null;
                }
                m_LoadingFill.style.width = Length.Percent(100f);
                m_LoadingText.text = "";
            }
            yield return Fade(0f, 1f);
            if (m_Load != null)
            {
                SceneFlow.PendingOpeningCutscene = true;
                m_Load.allowSceneActivation = true;
            }
        }

        IEnumerator FadeIn()
        {
            m_Fade.style.opacity = 1f;
            yield return Fade(1f, 0f);
        }

        IEnumerator Fade(float from, float to)
        {
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / fadeSeconds)
            {
                m_Fade.style.opacity = Mathf.Lerp(from, to, t);
                yield return null;
            }
            m_Fade.style.opacity = to;
        }

        // ---------- Content ----------

        void BuildHowTo()
        {
            var keys = m_Root.Q("howto-keys");
            keys.Clear();
            foreach (var (key, action) in k_Controls)
            {
                var row = new VisualElement();
                row.AddToClassList("howto-key-row");
                var k = new Label(key);
                k.AddToClassList("howto-key");
                var a = new Label(action);
                a.AddToClassList("howto-action");
                row.Add(k);
                row.Add(a);
                keys.Add(row);
            }
            var tips = m_Root.Q("howto-tips");
            tips.Clear();
            foreach (var tip in k_Tips)
            {
                var l = new Label("<color=#DA0000>•</color>  " + tip) { enableRichText = true };
                l.AddToClassList("howto-tip");
                tips.Add(l);
            }
        }

        /// <summary>Normal / Hard / Hardcore after Play; the last choice is marked. Picking one starts the game.</summary>
        void BuildDifficulty()
        {
            var box = m_Root.Q("difficulty-options");
            box.Clear();
            foreach (Difficulty d in System.Enum.GetValues(typeof(Difficulty)))
            {
                var card = new VisualElement { name = "difficulty-card-" + d };
                card.AddToClassList("difficulty-card");
                card.EnableInClassList("difficulty-last", d == GameDifficulty.Current);
                var choose = new Button(() => StartGame(d)) { name = "difficulty-" + d, text = GameDifficulty.Name(d) };
                choose.AddToClassList("ah-button");
                choose.AddToClassList("menu-button");
                choose.AddToClassList("difficulty-button");
                card.Add(choose);
                var desc = new Label(GameDifficulty.Description(d));
                desc.AddToClassList("difficulty-desc");
                card.Add(desc);
                box.Add(card);
            }
        }

        public void StartGame(Difficulty difficulty)
        {
            GameDifficulty.Current = difficulty;
            Play();
        }

        void BuildEndings()
        {
            var cards = m_Root.Q("endings-cards");
            cards.Clear();
            int found = 0;
            foreach (Ending e in System.Enum.GetValues(typeof(Ending)))
            {
                bool seen = PlayerPrefs.GetInt(EndingScreen.PrefKey(e), 0) == 1;
                if (seen) found++;
                var card = new VisualElement { name = "ending-card-" + e };
                card.AddToClassList("ah-panel");
                card.AddToClassList("ending-card");
                card.EnableInClassList("ah-panel-red", seen);
                card.EnableInClassList("locked", !seen);
                var art = seen ? EndingScreen.Art(e) : null;
                if (art != null)
                {
                    var image = new VisualElement { name = "ending-card-art" };
                    image.AddToClassList("ending-card-art");
                    image.style.backgroundImage = new StyleBackground(art);
                    card.Add(image);
                }
                var title = new Label(seen ? StoryText.EndingTitle(e) : "? ? ?");
                title.AddToClassList("ah-title");
                title.AddToClassList("ending-card-title");
                card.Add(title);
                var sub = new Label(seen ? StoryText.EndingSubtitle(e) : "Not yet found");
                sub.AddToClassList("ah-subtitle");
                sub.AddToClassList("ending-card-subtitle");
                card.Add(sub);
                if (seen)
                {
                    // Which difficulties it was reached on: found ones bright, the rest dim.
                    var on = string.Join("   ", System.Enum.GetValues(typeof(Difficulty)).Cast<Difficulty>().Select(d =>
                        PlayerPrefs.GetInt(EndingScreen.PrefKey(e, d), 0) == 1
                            ? $"<color=#E8DCC8>{GameDifficulty.Name(d)}</color>"
                            : $"<color=#5A5550>{GameDifficulty.Name(d)}</color>"));
                    var diff = new Label(on) { name = "ending-card-difficulty", enableRichText = true };
                    diff.AddToClassList("ending-card-difficulty");
                    card.Add(diff);
                }
                if (seen && art == null)
                {
                    var caption = new Label(StoryText.EndingIllustration(e));
                    caption.AddToClassList("ending-card-caption");
                    card.Add(caption);
                }
                cards.Add(card);
            }
            m_EndingsCount.text = $"{found} / 3 found";
        }

        void PlayUi(AudioClip clip)
        {
            if (clip != null && m_Ui != null) m_Ui.PlayOneShot(clip, (bank != null ? bank.uiVolume : 0.5f) * GameSettings.SfxVolume);
        }
    }
}
