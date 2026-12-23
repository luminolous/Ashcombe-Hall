using System.Collections;
using System.Linq;
using Ashcombe.Core;
using Ashcombe.Player;
using Ashcombe.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Ashcombe.Tests
{
    /// <summary>Main menu, intro, settings and pause (Tahap 7).</summary>
    public class MenuTests
    {
        const string k_Menu = "Assets/_Project/Scenes/MainMenu.unity";
        const string k_Game = "Assets/_3DStealthGame/Scenes/Ashcombe.unity";

        float m_Music, m_Sfx, m_Mouse, m_Bright;
        bool m_Full;
        Difficulty m_Difficulty;

        [SetUp]
        public void KeepPlayerSettings()
        {
            m_Music = GameSettings.MusicVolume;
            m_Sfx = GameSettings.SfxVolume;
            m_Mouse = GameSettings.MouseSensitivity;
            m_Bright = GameSettings.Brightness;
            m_Full = GameSettings.Fullscreen;
            m_Difficulty = GameDifficulty.Current;
        }

        [TearDown]
        public void RestorePlayerSettings()
        {
            GameSettings.MusicVolume = m_Music;
            GameSettings.SfxVolume = m_Sfx;
            GameSettings.MouseSensitivity = m_Mouse;
            GameSettings.Brightness = m_Bright;
            GameSettings.Fullscreen = m_Full;
            GameDifficulty.Current = m_Difficulty;
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }

        static IEnumerator Load(string path)
        {
            Checkpoint.Clear();
            Time.timeScale = 1f;
#if UNITY_EDITOR
            var op = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            while (!op.isDone) yield return null;
#endif
            yield return null;
            yield return null;
        }

        static VisualElement Root => Object.FindAnyObjectByType<UIDocument>().rootVisualElement;

        [UnityTest]
        public IEnumerator BuildListStartsWithTheMenu()
        {
            yield return null;
            Assert.IsTrue(SceneFlow.CanLoad(SceneFlow.MenuScene), "MainMenu in the build list");
            Assert.IsTrue(SceneFlow.CanLoad(SceneFlow.GameScene), "Ashcombe in the build list");
            Assert.AreEqual(0, SceneUtility.GetBuildIndexByScenePath(k_Menu), "the game starts on the menu");
        }

        [UnityTest]
        public IEnumerator EndingsGalleryShowsOnlyReachedEndings()
        {
            string key = EndingScreen.PrefKey(Ending.Truth);
            int before = PlayerPrefs.GetInt(key, 0);
            PlayerPrefs.SetInt(key, 1);
            yield return Load(k_Menu);
            var menu = Object.FindAnyObjectByType<MainMenuScreen>();
            Assert.AreEqual(MainMenuScreen.Page.Title, menu.Current);
            menu.Show(MainMenuScreen.Page.Endings);
            yield return null;
            var truth = Root.Q("ending-card-Truth");
            Assert.AreEqual(StoryText.EndingTitle(Ending.Truth), truth.Q<Label>(className: "ending-card-title").text);
            foreach (Ending e in System.Enum.GetValues(typeof(Ending)))
            {
                bool seen = PlayerPrefs.GetInt(EndingScreen.PrefKey(e), 0) == 1;
                var title = Root.Q("ending-card-" + e).Q<Label>(className: "ending-card-title").text;
                Assert.AreEqual(seen ? StoryText.EndingTitle(e) : "? ? ?", title, e + " card");
            }
            if (before == 0) PlayerPrefs.DeleteKey(key);
        }

        [UnityTest]
        public IEnumerator SettingsApplyAtOnceAndPersist()
        {
            yield return Load(k_Menu);
            var menu = Object.FindAnyObjectByType<MainMenuScreen>();
            menu.Show(MainMenuScreen.Page.Settings);
            yield return null;
            Root.Q<Slider>("settings-sfx").value = 0.4f;
            Root.Q<Slider>("settings-brightness").value = 0.5f;
            Root.Q<Slider>("settings-music").value = 0.25f;
            yield return null;
            Assert.AreEqual(0.4f, GameSettings.SfxVolume, 0.001f);
            Assert.AreEqual(0.4f, PlayerPrefs.GetFloat("Ashcombe.Settings.Sfx"), 0.001f, "saved");
            Assert.AreEqual(GameSettings.PostExposure, DisplaySettings.AppliedExposure, 0.001f, "brightness applied");
            Assert.Greater(DisplaySettings.AppliedExposure, 0f);
            yield return new WaitForSecondsRealtime(3f); // music fade-in
            Assert.AreEqual(menu.musicVolume * 0.25f, menu.music.volume, 0.01f, "menu music follows the slider");
            Assert.AreEqual("40%", Root.Q<Label>("settings-sfx-value").text);
        }

        [UnityTest]
        public IEnumerator PlayAsksForADifficultyFirst()
        {
            GameDifficulty.Current = Difficulty.Hard;
            yield return Load(k_Menu);
            var menu = Object.FindAnyObjectByType<MainMenuScreen>();
            using (var click = NavigationSubmitEvent.GetPooled())
            {
                click.target = Root.Q<Button>("menu-play");
                Root.Q<Button>("menu-play").SendEvent(click);
            }
            yield return null;
            Assert.AreEqual(MainMenuScreen.Page.Difficulty, menu.Current, "Play opens the difficulty choice");
            Assert.IsFalse(menu.Starting, "nothing loads before a choice");
            foreach (Difficulty d in System.Enum.GetValues(typeof(Difficulty)))
                Assert.IsNotNull(Root.Q<Button>("difficulty-" + d), d + " button");
            Assert.IsTrue(Root.Q("difficulty-card-Hard").ClassListContains("difficulty-last"), "the last choice is marked");

            LogAssert.ignoreFailingMessages = true; // no scene to load: Play logs that and carries on
            menu.gameScene = "None";
            menu.StartGame(Difficulty.Hardcore);
            Assert.AreEqual(Difficulty.Hardcore, GameDifficulty.Current);
            Assert.AreEqual(2, PlayerPrefs.GetInt("Ashcombe.Difficulty"), "remembered");
            Assert.IsTrue(menu.Starting);
        }

        [UnityTest]
        public IEnumerator PlayRunsTheIntroThenEntersTheFoyer()
        {
            yield return Load(k_Menu);
            var menu = Object.FindAnyObjectByType<MainMenuScreen>();
            menu.Play();
            Assert.IsTrue(menu.Starting);
            Assert.AreNotEqual(MainMenuScreen.Page.Intro, menu.Current, "no text straight away");
            yield return new WaitForSecondsRealtime(1.2f);
            Assert.AreEqual(MainMenuScreen.Page.Loading, menu.Current, "a loading screen first (owner)");
            float until = Time.realtimeSinceStartup + 20f;
            while (menu.Current != MainMenuScreen.Page.Intro && Time.realtimeSinceStartup < until) yield return null;
            Assert.AreEqual(MainMenuScreen.Page.Intro, menu.Current);
            Assert.AreEqual(0, menu.IntroPage);
            StringAssert.Contains("Follow the rules. Not all of them.", Root.Q<Label>("intro-letter").text);
            menu.NextIntroPage();
            Assert.AreEqual(1, menu.IntroPage);
            menu.NextIntroPage();
            Assert.AreEqual(2, menu.IntroPage);
            StringAssert.Contains("Find Eleanor.", Root.Q<Label>("intro-objective").text);
            menu.NextIntroPage();
            Assert.IsTrue(menu.Entering);

            until = Time.realtimeSinceStartup + 60f;
            while (SceneManager.GetActiveScene().name != SceneFlow.GameScene && Time.realtimeSinceStartup < until) yield return null;
            Assert.AreEqual(SceneFlow.GameScene, SceneManager.GetActiveScene().name, "into the house");
            yield return null;
            yield return null;
            Assert.IsNotNull(PlayerController.Instance);
            Assert.Less(Vector3.Distance(PlayerController.Instance.transform.position, new Vector3(-34.5f, 0f, -30.6f)), 3f, "in the Foyer");
            Assert.IsFalse(Checkpoint.Has, "a fresh night");
        }

        [UnityTest]
        public IEnumerator PauseStopsTheHouseAndLeadsToTheMenu()
        {
            yield return Load(k_Game);
            var pause = Object.FindAnyObjectByType<PauseMenu>();
            Assert.IsNotNull(pause, "pause menu on the HUD");
            Assert.IsTrue(PlayerController.PauseMenuPresent);
            pause.Open();
            Assert.IsTrue(PauseMenu.IsOpen);
            Assert.AreEqual(0f, Time.timeScale);
            Assert.IsTrue(AudioListener.pause, "the house goes quiet");
            Assert.IsTrue(PlayerController.Instance.InputLocked);
            Assert.AreEqual(DisplayStyle.Flex, Root.Q("pause").style.display.value);
            pause.Resume();
            Assert.AreEqual(1f, Time.timeScale);
            Assert.IsFalse(AudioListener.pause);
            Assert.IsFalse(PlayerController.Instance.InputLocked);

            // SFX volume reaches the house's sounds.
            var door = Object.FindObjectsByType<Ashcombe.World.Door>(FindObjectsSortMode.None).First(d => d.audioSource != null);
            GameSettings.SfxVolume = 1f;
            float full = door.audioSource.volume;
            GameSettings.SfxVolume = 0.5f;
            Assert.AreEqual(full * 0.5f, door.audioSource.volume, 0.001f);

            pause.Open();
            using (var click = NavigationSubmitEvent.GetPooled())
            {
                var button = Root.Q<Button>("pause-menu");
                click.target = button;
                button.SendEvent(click);
            }
            float until = Time.realtimeSinceStartup + 20f;
            while (SceneManager.GetActiveScene().name != SceneFlow.MenuScene && Time.realtimeSinceStartup < until) yield return null;
            Assert.AreEqual(SceneFlow.MenuScene, SceneManager.GetActiveScene().name);
            Assert.AreEqual(1f, Time.timeScale);
            Assert.IsFalse(PauseMenu.IsOpen);
        }
    }
}
