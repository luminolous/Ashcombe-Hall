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

        float m_Music, m_Sfx, m_Mouse, m_Bright, m_MicSens;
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
            m_MicSens = GameSettings.MicSensitivity;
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
            GameSettings.MicSensitivity = m_MicSens;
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

            // Fresh start from the menu plays the 3D Foyer opening cutscene and skips cleanly into FPS control.
            Assert.IsNotNull(CutsceneDirector.Instance, "CutsceneDirector present in Ashcombe");
            Assert.IsTrue(CutsceneDirector.IsPlaying && CutsceneDirector.IsOpening, "opening Foyer cutscene plays on fresh entry");
            Assert.IsTrue(PlayerController.Instance.InputLocked, "player input locked during opening cutscene");
            CutsceneDirector.Instance.SkipCurrent();
            until = Time.realtimeSinceStartup + 5f;
            while (CutsceneDirector.IsPlaying && Time.realtimeSinceStartup < until) yield return null;
            Assert.IsFalse(CutsceneDirector.IsPlaying, "opening cutscene finished smoothly after skip");
            Assert.IsFalse(PlayerController.Instance.InputLocked, "player regains control after cutscene");
            Assert.AreEqual(0f, ScreenFader.Alpha, 0.01f, "screen faded fully clear");
            yield return null;
            var hud = Object.FindAnyObjectByType<GameHUD>();
            Assert.IsNotNull(hud);
            Assert.AreEqual(StoryText.DlgOpening, hud.CurrentDialogue, "Yelena speaks right after the opening cutscene");
            Assert.AreEqual(StoryText.ProtagonistLabel, Root.Q<Label>("dialogue-speaker").text);
        }

        [UnityTest]
        public IEnumerator YelenaDialogueTriggersAndGlancesSafely()
        {
            yield return Load(k_Game);
            foreach (var b in Object.FindObjectsByType<Ashcombe.AI.GhostBrain>(FindObjectsSortMode.None)) b.enabled = false;
            var player = PlayerController.Instance;
            var hud = Object.FindAnyObjectByType<GameHUD>();
            var journal = Object.FindAnyObjectByType<JournalScreen>();
            Assert.IsNotNull(hud.GetComponent<PlayerDialogue>(), "PlayerDialogue auto-attached");

            // 1. Rules dialogue fires right AFTER closing the Rules book for the first time, not while reading.
            var rules = Object.FindObjectsByType<Ashcombe.World.JournalPickup>(FindObjectsSortMode.None)
                .First(j => j.noteIndex == -1);
            rules.Interact(player.gameObject);
            yield return null;
            Assert.IsTrue(JournalScreen.IsOpen, "taking Rules opens the journal");
            Assert.IsFalse(GameState.Instance.HasSeenDialogue(PlayerDialogue.IdRulesClosed), "dialogue waits until closed");
            journal.Close();
            yield return null;
            Assert.IsTrue(GameState.Instance.HasSeenDialogue(PlayerDialogue.IdRulesClosed), "dialogue triggered on close");
            Assert.AreEqual(StoryText.DlgRulesClosed, hud.CurrentDialogue);

            // 2. Approaching the Music Box with clear sight triggers both dialogue and a smooth camera glance.
            var box = Object.FindAnyObjectByType<Ashcombe.Puzzles.MusicBox>();
            Assert.IsNotNull(box);
            Vector3 toBox = Vector3.ProjectOnPlane(box.transform.forward, Vector3.up).normalized;
            Vector3 standPos = box.transform.position + toBox * 2.2f;
            standPos.y = player.transform.position.y;
            // Face 55° off to the side so Yelena has to glance toward the box
            Quaternion offLook = Quaternion.LookRotation(-toBox) * Quaternion.Euler(0f, 55f, 0f);
            player.Teleport(standPos, offLook);
            float angleBefore = Vector3.Angle(player.LookDirection, (box.transform.position + Vector3.up * 0.24f - player.EyePosition).normalized);
            yield return new WaitForSeconds(0.85f);
            Assert.IsTrue(GameState.Instance.HasSeenDialogue(PlayerDialogue.IdNearMusicBox), "Music Box proximity line fired");
            float angleAfter = Vector3.Angle(player.LookDirection, (box.transform.position + Vector3.up * 0.24f - player.EyePosition).normalized);
            Assert.Less(angleAfter, angleBefore - 15f, "camera smoothly glanced toward the Music Box");

            // 3. Dialogue persistence in GameState.Capture() (used by checkpoints).
            var snap = GameState.Instance.Capture();
            CollectionAssert.Contains(snap.dialoguesSeen, PlayerDialogue.IdRulesClosed);
            CollectionAssert.Contains(snap.dialoguesSeen, PlayerDialogue.IdNearMusicBox);

            // 4. Layout check: vertical hotbar on the right-middle, dialogue clean at bottom-centre.
            var hotbar = Root.Q("hotbar");
            var dialogue = Root.Q("dialogue");
            Assert.AreEqual(FlexDirection.Column, hotbar.resolvedStyle.flexDirection, "hotbar is vertical");
            Assert.Greater(hotbar.worldBound.center.x, Root.worldBound.width * 0.8f, "hotbar sits on the right edge");
            Assert.IsFalse(hotbar.worldBound.Overlaps(dialogue.worldBound), "dialogue never overlaps hotbar");
        }

        [UnityTest]
        public IEnumerator FirstTouchWithEleanorPlaysReunionDialogueCutsceneOnce()
        {
            yield return Load(k_Game);
            foreach (var b in Object.FindObjectsByType<Ashcombe.AI.GhostBrain>(FindObjectsSortMode.None)) b.enabled = false;
            var player = PlayerController.Instance;
            var reunion = Object.FindAnyObjectByType<EleanorReunionScreen>();
            var spirit = Object.FindAnyObjectByType<Ashcombe.World.HealingSpirit>(FindObjectsInactive.Include);
            Assert.IsNotNull(reunion, "EleanorReunionScreen auto-attached");
            Assert.IsNotNull(spirit);

            spirit.gameObject.SetActive(true);
            spirit.transform.position = player.transform.position;
            yield return null;
            yield return null;
            Assert.IsTrue(EleanorReunionScreen.IsOpen, "reunion opens on first touch");
            Assert.AreEqual(1f, Time.timeScale, 0.001f, "world stays unpaused (not a pause freeze)");
            Assert.IsTrue(player.InputLocked, "player input locked");
            Assert.IsTrue(reunion.WaitingForFirstClick, "waits silently in the dark for the first click");
            Assert.AreEqual("", reunion.CurrentLine, "no dialogue text before the first click");
            Assert.AreEqual(8, reunion.LineCount, "8-beat reunion dialogue");

            // Wait for fade-to-black, then first click reveals beat 0 (Yelena)
            yield return new WaitForSeconds(0.85f);
            reunion.Advance();
            yield return null;
            Assert.IsFalse(reunion.WaitingForFirstClick);
            Assert.AreEqual(0, reunion.LineIndex);
            Assert.AreEqual(StoryText.ProtagonistLabel, reunion.CurrentSpeaker);

            // Advance through all 8 lines cleanly
            for (int i = 0; i < 8; i++)
            {
                reunion.Advance(); // complete typing if still typing
                yield return null;
                if (reunion.LineIndex == i && EleanorReunionScreen.IsOpen)
                    reunion.Advance(); // advance to next line / close
                yield return null;
            }
            float until = Time.realtimeSinceStartup + 4f;
            while (EleanorReunionScreen.IsOpen && Time.realtimeSinceStartup < until) yield return null;
            Assert.IsFalse(EleanorReunionScreen.IsOpen, "reunion closes after final line");
            Assert.AreEqual(1f, Time.timeScale, 0.001f);
            Assert.IsFalse(player.InputLocked, "player regains control");
        }

        [UnityTest]
        public IEnumerator WardrobeInteriorAndWardrobeOnlyMicWork()
        {
            // Sensitivity cannot be lowered below 1.0x to cheese the mechanic.
            GameSettings.MicSensitivity = 0.2f;
            Assert.AreEqual(1f, GameSettings.MicSensitivity, 0.001f, "mic sensitivity floor is 1.0x");
            GameSettings.MicSensitivity = 1.5f;

            yield return Load(k_Game);
            foreach (var b in Object.FindObjectsByType<Ashcombe.AI.GhostBrain>(FindObjectsSortMode.None)) b.enabled = false;

            var player = PlayerController.Instance;
            var mic = Object.FindAnyObjectByType<PlayerMicrophone>();
            var spot = Object.FindObjectsByType<Ashcombe.World.HidingSpot>(FindObjectsSortMode.None).First();
            Assert.IsNotNull(mic, "PlayerMicrophone auto-attached");

            // Outside the wardrobe: mic is inactive and its vertical meter is hidden.
            yield return null;
            Assert.IsFalse(mic.IsActive, "mic inactive while exploring outside a wardrobe");
            Assert.AreEqual(DisplayStyle.None, Root.Q("mic-meter").resolvedStyle.display, "mic meter hidden outside wardrobe");

            // Enter wardrobe: Outlast slatted interior activates (zero colliders) and left-side mic meter appears.
            player.Teleport(spot.ExitPose.position, Quaternion.LookRotation(spot.InsidePosition - spot.ExitPose.position));
            spot.Interact(player.gameObject);
            mic.InjectTestLevel(0.15f, 1.0f);
            yield return new WaitForSeconds(0.3f);

            Assert.IsTrue(player.IsHidden);
            Assert.IsNotNull(spot.InteriorRoot, "slatted interior built");
            Assert.IsTrue(spot.InteriorRoot.activeSelf, "interior visible while hidden");
            Assert.AreEqual(0, spot.InteriorRoot.GetComponentsInChildren<Collider>(true).Length, "interior has zero colliders");
            Assert.IsTrue(mic.IsActive, "mic active inside the wardrobe");
            var meter = Root.Q("mic-meter");
            Assert.AreEqual(DisplayStyle.Flex, meter.resolvedStyle.display, "mic meter visible while hidden");
            Assert.Less(meter.worldBound.center.x, Root.worldBound.width * 0.15f, "mic meter sits on the left side");

            // Loud mic spike inside the wardrobe emits a player-trace noise event and lights the meter red.
            bool heard = false;
            System.Action<NoiseEvent> onNoise = e => { if (e.PlayerTrace && e.Source == player.gameObject) heard = true; };
            NoiseSystem.OnNoise += onNoise;
            try
            {
                mic.InjectTestLevel(0.85f, 0.5f);
                yield return new WaitForSeconds(0.25f);
                Assert.IsTrue(mic.IsLoud, "loud spike detected");
                Assert.IsTrue(meter.ClassListContains("loud"), "meter switches to loud red styling");
                Assert.IsTrue(heard, "loud voice in wardrobe emits a player-trace noise event");
            }
            finally
            {
                NoiseSystem.OnNoise -= onNoise;
            }

            // Leave wardrobe: interior hides and mic turns off again.
            spot.Interact(player.gameObject);
            yield return null;
            Assert.IsFalse(player.IsHidden);
            Assert.IsFalse(spot.InteriorRoot.activeSelf, "interior hidden after leaving");
            Assert.IsFalse(mic.IsActive, "mic turns off after leaving");
        }

        [UnityTest]
        public IEnumerator MicVoiceInWardrobeMakesVolacAndEffigyOpenIt()
        {
            yield return Load(k_Game);
            var player = PlayerController.Instance;
            var mic = Object.FindAnyObjectByType<PlayerMicrophone>();
            var spot = Object.FindObjectsByType<Ashcombe.World.HidingSpot>(FindObjectsSortMode.None).First();
            var volac = Object.FindObjectsByType<Ashcombe.AI.KamikazeEye>(FindObjectsSortMode.None).First().GetComponent<Ashcombe.AI.GhostBrain>();
            var awakener = Object.FindAnyObjectByType<Ashcombe.AI.EffigyAwakener>();
            awakener.WakeNow();
            var effigy = awakener.effigy;
            effigy.HoldUntil = 0f;

            // Place Volac 4m from the wardrobe (never saw the player!) and Effigy 7m away (> its 5m normal wardrobe range)
            Vector3 front = spot.ExitPose.rotation * Vector3.forward;
            if (UnityEngine.AI.NavMesh.SamplePosition(spot.SearchPosition + front * 3.5f, out var vHit, 4f, UnityEngine.AI.NavMesh.AllAreas))
                volac.Agent.Warp(vHit.position);
            if (UnityEngine.AI.NavMesh.SamplePosition(spot.SearchPosition + front * 7.0f, out var eHit, 5f, UnityEngine.AI.NavMesh.AllAreas))
                effigy.Agent.Warp(eHit.position);

            // Hide inside the wardrobe quietly first
            player.Teleport(spot.ExitPose.position, Quaternion.LookRotation(spot.InsidePosition - spot.ExitPose.position));
            spot.Interact(player.gameObject);
            yield return new WaitForSeconds(0.15f);
            Assert.IsTrue(player.IsHidden);
            Assert.IsFalse(volac.HeardWardrobeVoice);
            Assert.IsFalse(effigy.HeardWardrobeVoice);

            // Speak loudly (> 30% threshold) inside the wardrobe: BOTH Volac and Effigy (> 5m away) now allow opening the wardrobe!
            mic.InjectTestLevel(0.85f, 0.5f);
            yield return new WaitForSeconds(0.25f);
            Assert.IsTrue(volac.HeardWardrobeVoice, "Volac heard wardrobe mic voice");
            Assert.IsTrue(effigy.HeardWardrobeVoice, "Effigy (> 5m) heard wardrobe mic voice");

            volac.BeginSearch(spot.SearchPosition, 8f, 4f, checkHidingSpots: true);
            Assert.IsTrue(volac.SearchHidingSpots, "Volac opens wardrobe after hearing mic voice even without sight");

            effigy.BeginSearch(spot.SearchPosition, 8f, 4f, checkHidingSpots: true);
            Assert.IsTrue(effigy.SearchHidingSpots, "Effigy opens wardrobe after hearing mic voice from > 5m");

            // When Effigy catches a hidden player in a wardrobe, player is cleanly ejected before jumpscare (zero box clipping)
            effigy.ChangeState(Ashcombe.AI.GhostStateId.Caught);
            yield return null;
            Assert.IsFalse(player.IsHidden, "Effigy catch cleanly ejects player from wardrobe interior");
            Assert.IsFalse(spot.InteriorRoot.activeSelf, "wardrobe interior hidden during Effigy jumpscare");
        }

        [UnityTest]
        public IEnumerator VolacThrowsHiddenPlayerOutOfWardrobeBeforeBursting()
        {
            yield return Load(k_Game);
            var player = PlayerController.Instance;
            var health = PlayerHealth.Of(player.gameObject);
            var spot = Object.FindObjectsByType<Ashcombe.World.HidingSpot>(FindObjectsSortMode.None).First();
            var eye = Object.FindObjectsByType<Ashcombe.AI.KamikazeEye>(FindObjectsSortMode.None).First();
            var brain = eye.GetComponent<Ashcombe.AI.GhostBrain>();

            // Hide inside the wardrobe
            player.Teleport(spot.ExitPose.position, Quaternion.LookRotation(spot.InsidePosition - spot.ExitPose.position));
            spot.Interact(player.gameObject);
            yield return new WaitForSeconds(0.25f);
            Assert.IsTrue(player.IsHidden);

            // Volac catches the hidden player -> doors fling open, player thrown to floor, THEN Volac bursts
            brain.ChangeState(Ashcombe.AI.GhostStateId.Caught);
            yield return new WaitForSeconds(0.45f);
            Assert.IsTrue(player.IsThrownFromWardrobe, "throw-out sequence active");
            Assert.IsFalse(player.IsHidden, "ejected out of wardrobe onto room floor");
            Assert.AreEqual(100f, health.Current, 0.01f, "Volac has not burst yet while player is still falling");

            // Wait for floor impact + Volac swell + burst + scramble-back-up
            float until = Time.realtimeSinceStartup + 5f;
            while (player.IsThrownFromWardrobe && Time.realtimeSinceStartup < until) yield return null;
            Assert.IsFalse(player.IsThrownFromWardrobe, "player scrambled back up cleanly");
            Assert.IsFalse(player.InputLocked, "player regains FPS control");
            Assert.Less(health.Current, 99f, "Volac burst dealt damage after player hit the floor");
            Assert.IsFalse(eye.gameObject.activeSelf, "Volac vanished after bursting");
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
