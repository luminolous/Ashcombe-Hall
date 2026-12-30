using System.Collections;
using System.Linq;
using System.Reflection;
using Ashcombe.AI;
using Ashcombe.Core;
using Ashcombe.Player;
using Ashcombe.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Ashcombe.Tests
{
    /// <summary>Main-scene checks for the health / eye / healer / stamina / Effigy mechanics.</summary>
    public class MechanicsTests
    {
        const string k_Scene = "Assets/_3DStealthGame/Scenes/Ashcombe.unity";

        // Tests reach endings and pick difficulties: the player's real gallery and choice are put back afterwards.
        int[] m_Gallery;
        Difficulty m_Difficulty;

        [SetUp]
        public void KeepGallery()
        {
            m_Gallery = Ashcombe.UI.EndingScreen.AllPrefKeys().Select(k => PlayerPrefs.GetInt(k, 0)).ToArray();
            m_Difficulty = GameDifficulty.Current;
            GameDifficulty.Current = Difficulty.Normal;
        }

        [TearDown]
        public void RestoreGallery()
        {
            var keys = Ashcombe.UI.EndingScreen.AllPrefKeys();
            for (int i = 0; i < keys.Length; i++)
            {
                if (m_Gallery[i] == 1) PlayerPrefs.SetInt(keys[i], 1);
                else PlayerPrefs.DeleteKey(keys[i]);
            }
            GameDifficulty.Current = m_Difficulty;
            Time.timeScale = 1f;
        }

        IEnumerator LoadMain()
        {
            Checkpoint.Clear();
            Time.timeScale = 1f;
#if UNITY_EDITOR
            var op = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(k_Scene, new LoadSceneParameters(LoadSceneMode.Single));
            while (!op.isDone) yield return null;
#endif
            yield return null;
            yield return null;
        }

        static PlayerController Player => PlayerController.Instance;
        static PlayerHealth Health => PlayerHealth.Of(Player.gameObject);

        static void Place(Vector3 pos, Vector3 lookAt)
        {
            Vector3 f = lookAt - pos;
            f.y = 0f;
            Player.Teleport(pos, Quaternion.LookRotation(f));
            Physics.SyncTransforms();
        }

        [UnityTest]
        public IEnumerator SceneHasThreeEyesHealerHud()
        {
            yield return LoadMain();
            Assert.IsNotNull(Player, "player");
            Assert.AreEqual(100f, Health.Current);
            Assert.AreEqual(Player.maxStamina, Player.Stamina);
            var eyes = Object.FindObjectsByType<KamikazeEye>(FindObjectsSortMode.None);
            Assert.AreEqual(3, eyes.Length, "eyes");
            Assert.IsNotNull(Object.FindAnyObjectByType<HealingSpiritSpawner>(), "healer spawner");
            var awakener = Object.FindAnyObjectByType<EffigyAwakener>();
            Assert.AreEqual(180f, awakener.wakeAfterSeconds, "Effigy wakes at minute 3");
            Assert.AreEqual(600f, awakener.empowerAfterSeconds, "Effigy grows stronger at minute 10");
            Assert.IsNotNull(Object.FindAnyObjectByType<Ashcombe.UI.GameHUD>(), "hud");
            Assert.IsTrue(eyes.All(e => Mathf.Approximately(e.respawnSeconds, 40f)), "eyes respawn after 40 s");
            var bedroomEye = eyes.First(e => e.name == "Eye_Bedroom").GetComponent<GhostBrain>();
            Assert.IsTrue(bedroomEye.confineArea.HasValue, "bedroom eye confined while locked");
        }

        [UnityTest]
        public IEnumerator EyeBurstsFor30PercentAndRespawns()
        {
            yield return LoadMain();
            var eye = Object.FindObjectsByType<KamikazeEye>(FindObjectsSortMode.None).First(e => e.name == "Eye_Kitchen");
            var brain = eye.GetComponent<GhostBrain>();
            eye.respawnSeconds = 1.5f;
            Place(eye.transform.position + eye.transform.forward * 1.2f, eye.transform.position);
            brain.ChangeState(GhostStateId.Caught);
            yield return new WaitForSeconds(eye.windUp + 0.2f);
            Assert.AreEqual(70f, Health.Current, 0.01f, "30% damage");
            Assert.IsFalse(eye.gameObject.activeSelf, "eye gone after the burst");
            Assert.IsFalse(Health.IsDead);

            Place(new Vector3(-34.5f, 0.05f, -30.6f), new Vector3(-30f, 0f, -30.6f)); // back to the foyer, far away
            yield return new WaitForSeconds(2f);
            Assert.IsTrue(eye.gameObject.activeSelf, "eye respawned");
            Assert.AreEqual(GhostStateId.Patrol, brain.CurrentStateId);
            Assert.Greater(Vector3.Distance(eye.transform.position, Player.transform.position), 8f, "respawned away from the player");
        }

        [UnityTest]
        public IEnumerator FourBurstsKillAndShowGameOver()
        {
            yield return LoadMain();
            for (int i = 0; i < 4; i++) Health.DamageFraction(0.3f, null, "The eye burst in your face.");
            Assert.IsTrue(Health.IsDead);
            yield return new WaitForSeconds(2.5f);
            var root = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
            Assert.AreEqual(DisplayStyle.Flex, root.Q("game-over").resolvedStyle.display, "game over visible");
            Assert.AreEqual("The eye burst in your face.", root.Q<Label>("game-over-reason").text);
        }

        [UnityTest]
        public IEnumerator HealerHeals50PercentNeverInLockedBedroom()
        {
            yield return LoadMain();
            var spawner = Object.FindAnyObjectByType<HealingSpiritSpawner>(FindObjectsInactive.Include);
            yield return new WaitForSeconds(spawner.firstSpawnDelay + 0.5f);
            Assert.IsTrue(spawner.spirit.gameObject.activeSelf, "spirit spawned");

            // Many picks: none inside the locked bedroom / bath (x -31..-8.4, z -5.6..6.4).
            var pick = typeof(HealingSpiritSpawner).GetMethod("TryPickSpot", BindingFlags.NonPublic | BindingFlags.Instance);
            int inside = 0, ok = 0;
            for (int i = 0; i < 200; i++)
            {
                var args = new object[] { Vector3.zero };
                if (!(bool)pick.Invoke(spawner, args)) continue;
                ok++;
                var p = (Vector3)args[0];
                if (p.x > -31f && p.x < -8.4f && p.z > -5.6f && p.z < 6.4f) inside++;
            }
            Assert.Greater(ok, 150, "spots found");
            Assert.AreEqual(0, inside, "spots inside the locked bedroom");

            Health.DamageFraction(0.6f, null);
            var spirit = spawner.spirit;
            Place(spirit.transform.position + Vector3.right * 1f, spirit.transform.position);
            yield return null;
            yield return null;
            Assert.AreEqual(90f, Health.Current, 0.01f, "+50%");
            Assert.IsFalse(spirit.gameObject.activeSelf, "spirit used up");
            Assert.IsTrue(Ashcombe.UI.EleanorReunionScreen.IsOpen, "first touch opens the Eleanor reunion dialogue");
            Object.FindAnyObjectByType<Ashcombe.UI.EleanorReunionScreen>().Skip();
            yield return new WaitForSecondsRealtime(0.45f);
            Assert.IsFalse(Ashcombe.UI.EleanorReunionScreen.IsOpen, "reunion closes cleanly");
        }

        [UnityTest]
        public IEnumerator SprintDrainsJumpCostsStaminaRegens()
        {
            yield return LoadMain();
#if UNITY_EDITOR
            // Batch mode has no focused Game View: let keyboard input through anyway.
            var focus = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            var background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            InputSystem.EnableDevice(keyboard);
            try
            {
                Place(new Vector3(-24f, 0.05f, -30.8f), new Vector3(-16f, 0f, -30.8f)); // foyer corridor, facing east
                yield return new WaitForSeconds(0.3f);
                float y0 = Player.transform.position.y;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                yield return new WaitForSeconds(0.15f); // held like a real key press
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return new WaitForSeconds(0.1f);
                Assert.Greater(Player.transform.position.y, y0 + 0.4f, "jumped");
                Assert.AreEqual(Player.maxStamina - Player.jumpStaminaCost, Player.Stamina, 1f, "jump cost");
                yield return new WaitForSeconds(1.2f);

                float before = Player.Stamina;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftShift));
                yield return new WaitForSeconds(1f);
                Assert.AreEqual(Gait.Run, Player.CurrentGait);
                Assert.Less(Player.Stamina, before - 10f, "sprint drains");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                float low = Player.Stamina;
                yield return new WaitForSeconds(2.5f);
                Assert.Greater(Player.Stamina, low + 20f, "regens when resting");
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode = focus;
#endif
            }
        }

        [UnityTest]
        public IEnumerator WatcherScreamCallsTheVolacToItThenTheyGoBack()
        {
            yield return LoadMain();
            var watcher = Object.FindAnyObjectByType<Gargoyle>();
            Assert.IsNotNull(watcher.gazeLight, "gaze light");
            Place(new Vector3(-24f, 0.05f, -30.8f), new Vector3(-16f, 0f, -30.8f));
            yield return null;
            var scream = typeof(Gargoyle).GetMethod("Scream", BindingFlags.NonPublic | BindingFlags.Instance);
            scream.Invoke(watcher, new object[] { Player.transform.position });
            yield return null;

            var eyes = Object.FindObjectsByType<KamikazeEye>(FindObjectsSortMode.None).ToDictionary(e => e.name, e => e.GetComponent<GhostBrain>());
            Vector3 call = watcher.CallPoint();
            foreach (var name in new[] { "Eye_Kitchen", "Eye_Foyer" })
            {
                Assert.AreNotEqual(GhostStateId.Chase, eyes[name].CurrentStateId, name + " does not chase straight away (owner)");
                Assert.AreEqual(GhostStateId.Investigate, eyes[name].CurrentStateId, name + " comes to look");
                Assert.Less(Vector3.Distance(eyes[name].LastKnownPosition, call), 1f, name + " heads for the Watcher, not the player");
            }

            // At the Watcher: a search of callSearchSeconds, no wardrobes (it never saw the player), then back to the round.
            Player.Teleport(new Vector3(-34.5f, 0.05f, -30.6f), Quaternion.identity); // out of everyone's sight
            var kitchen = eyes["Eye_Kitchen"];
            kitchen.Agent.Warp(call);
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(GhostStateId.Search, kitchen.CurrentStateId);
            Assert.AreEqual(watcher.callSearchSeconds, kitchen.SearchTime, 0.01f, "looks round the Watcher for its call time");
            Assert.IsFalse(kitchen.SearchHidingSpots, "no wardrobes for a scream");
            yield return new WaitForSeconds(watcher.callSearchSeconds + 0.5f);
            Assert.AreNotEqual(GhostStateId.Search, kitchen.CurrentStateId, "gives up and goes back");
        }

        [UnityTest]
        public IEnumerator VolacOpenWardrobesOnlyWhenTheySawThePlayerVanish()
        {
            yield return LoadMain();
            var eye = Object.FindObjectsByType<KamikazeEye>(FindObjectsSortMode.None).First(e => e.name == "Eye_Kitchen").GetComponent<GhostBrain>();
            Assert.IsTrue(eye.wardrobesNeedSight);
            var spot = Object.FindObjectsByType<HidingSpot>(FindObjectsSortMode.None).First();

            // Heard a footstep by a wardrobe: comes to look, opens nothing.
            eye.Suspicion.AddExternal(60f, 90f, spot.SearchPosition, playerTrace: true);
            eye.BeginSearch(spot.SearchPosition, 6f, 4f, true);
            Assert.IsFalse(eye.SearchHidingSpots, "a sound alone never opens wardrobes");

            // Saw the player there a moment ago, and they are gone: every wardrobe near is opened.
            typeof(GhostPerception).GetProperty("LastSeenTime").SetValue(eye.Perception, Time.time);
            eye.BeginSearch(spot.SearchPosition, 6f, 4f, true);
            Assert.IsTrue(eye.SearchHidingSpots, "saw them vanish: wardrobes");
            Assert.AreEqual(int.MaxValue, eye.WardrobesToCheck, "all of them near, not just the nearest two");
            yield return null;
        }

        [UnityTest]
        public IEnumerator TheEffigyOpensWardrobesOnlyWhenItHeardThePlayerUpClose()
        {
            yield return LoadMain();
            var awakener = Object.FindAnyObjectByType<EffigyAwakener>();
            awakener.WakeNow();
            var effigy = awakener.effigy;
            yield return null;
            Assert.AreEqual(5f, effigy.wardrobeHearingRange, 0.01f);
            Vector3 at = effigy.transform.position;
            effigy.Suspicion.AddExternal(60f, 90f, at + effigy.transform.forward * 12f, playerTrace: true);
            effigy.BeginSearch(at, 6f, 4f, true);
            Assert.IsFalse(effigy.SearchHidingSpots, "heard far off: sniffs round, opens nothing");
            effigy.Suspicion.AddExternal(60f, 90f, at + effigy.transform.forward * 3f, playerTrace: true);
            effigy.BeginSearch(at, 6f, 4f, true);
            Assert.IsTrue(effigy.SearchHidingSpots, "heard right beside it, then gone: it opens the wardrobes");
        }

        [UnityTest]
        public IEnumerator AVolacBurstCallsTheEffigy()
        {
            yield return LoadMain();
            var awakener = Object.FindAnyObjectByType<EffigyAwakener>();
            awakener.WakeNow();
            awakener.effigy.HoldUntil = 0f;
            yield return null;
            var eye = Object.FindObjectsByType<KamikazeEye>(FindObjectsSortMode.None).First(e => e.name == "Eye_Foyer");
            Vector3 where = eye.transform.position;
            eye.Detonate();
            yield return new WaitForSeconds(eye.windUp + 0.2f);
            Assert.AreEqual(GhostStateId.Investigate, awakener.effigy.CurrentStateId, "the Effigy comes to the burst");
            Assert.Less(Vector3.Distance(awakener.effigy.LastKnownPosition, where), 1.5f);
        }

        static JournalPickup Pickup(int note) =>
            Object.FindObjectsByType<JournalPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(p => p.noteIndex == note);

        static void Take(int note)
        {
            Pickup(note).Interact(Player.gameObject);
            if (Ashcombe.UI.JournalScreen.IsOpen) Object.FindAnyObjectByType<Ashcombe.UI.JournalScreen>().Close();
        }

        [UnityTest]
        public IEnumerator RulesNotesAndJournal()
        {
            yield return LoadMain();
            var state = GameState.Instance;
            Assert.IsFalse(state.HasRules);
            Pickup(-1).Interact(Player.gameObject);
            Assert.IsTrue(state.HasRules, "rules taken");
            Assert.IsTrue(Ashcombe.UI.JournalScreen.IsOpen, "journal opens on the page");
            StringAssert.DoesNotContain("back page", Ui("journal-body").text, "the fake seventh rule has no label");
            Assert.AreEqual(0f, Time.timeScale, "paused while reading");
            Assert.IsTrue(Player.InputLocked);
            Object.FindAnyObjectByType<Ashcombe.UI.JournalScreen>().Close();
            Assert.AreEqual(1f, Time.timeScale);
            Assert.IsFalse(Player.InputLocked);

            for (int i = 0; i < 5; i++) Take(i);
            Assert.AreEqual(5, state.NotesCollected);
            Assert.IsTrue(state.AllNotes, "true seventh rule unlocked");
            var journal = Object.FindAnyObjectByType<Ashcombe.UI.JournalScreen>();
            journal.Open(1);
            StringAssert.Contains("master's hearth", Ui("journal-body").text, "Note 2 carries the candle / mirror riddle");
            journal.Open(-1);
            StringAssert.Contains("<s>", Ui("journal-body").text, "the fake seventh rule is struck through");
            StringAssert.Contains(StoryText.Rule7True, Ui("journal-body").text);
            journal.Close();
            Assert.IsFalse(Pickup(2).gameObject.activeSelf, "note picked up");
            yield return null;
        }

        [UnityTest]
        public IEnumerator DetectionAndAlertCounters()
        {
            yield return LoadMain();
            var state = GameState.Instance;
            var eye = Object.FindObjectsByType<KamikazeEye>(FindObjectsSortMode.None).First(e => e.name == "Eye_Kitchen").GetComponent<GhostBrain>();
            eye.ChangeState(GhostStateId.Chase);
            Assert.AreEqual(1, state.FullDetections);
            yield return null;

            var scream = typeof(Gargoyle).GetMethod("Scream", BindingFlags.NonPublic | BindingFlags.Instance);
            scream.Invoke(Object.FindAnyObjectByType<Gargoyle>(), new object[] { Player.transform.position });
            Assert.AreEqual(1, state.SharedAlerts, "scream = one shared alert");
            Assert.AreEqual(1, state.FullDetections, "eyes sent by the scream don't add detections");
        }

        [UnityTest]
        public IEnumerator DeathBeforeEffigyRestartsFromScratch()
        {
            yield return LoadMain();
            Take(0);
            Assert.IsFalse(Checkpoint.Has, "no checkpoint before the Effigy wakes");
            Checkpoint.Retry();
            yield return new WaitForSeconds(1f);
            Assert.AreEqual(0, GameState.Instance.NotesCollected, "fresh start");
            Assert.IsTrue(Pickup(0).gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator CheckpointAtEffigyWakeKeepsProgress()
        {
            yield return LoadMain();
            Take(1);
            var box = Object.FindAnyObjectByType<Ashcombe.Puzzles.MusicBox>();
            box.Interact(Player.gameObject);
            box.Finish();
            box.key.Interact(Player.gameObject);
            var door = Object.FindObjectsByType<DoorwayMarker>(FindObjectsSortMode.None).First(m => m.keyId == "BedroomKey").GetComponentInChildren<Door>();
            door.Interact(Player.gameObject); // unlock (vanishes)
            Assert.IsFalse(door.gameObject.activeSelf);

            string code = GameState.Instance.RitualCode;
            Object.FindAnyObjectByType<Ashcombe.Puzzles.CodeLock>().Submit(code);
            var cipher = Object.FindAnyObjectByType<Ashcombe.Puzzles.CandleCipher>();
            var houseCandle = cipher.Required.First(c => !cipher.candles.Contains(c));
            houseCandle.Interact(Player.gameObject); // lit before the checkpoint
            string litId = houseCandle.SaveId;

            Object.FindAnyObjectByType<EffigyAwakener>().WakeNow();
            Assert.IsTrue(Checkpoint.Has, "checkpoint when the Effigy wakes");
            Take(2); // after the checkpoint: lost on death
            Health.DamageFraction(0.5f, null);
            Player.Teleport(new Vector3(10f, 0.05f, -6f), Quaternion.identity);

            Checkpoint.Retry();
            yield return new WaitForSeconds(1f);
            var state = GameState.Instance;
            Assert.IsTrue(state.HasNote(1), "note 2 kept");
            Assert.IsFalse(state.HasNote(2), "note 3 (after the checkpoint) lost");
            Assert.IsFalse(Pickup(1).gameObject.activeSelf, "taken note stays gone");
            Assert.IsTrue(Pickup(2).gameObject.activeSelf, "note 3 back in place");
            Assert.IsFalse(PlayerInventory.Of(Player.gameObject).HasKey("BedroomKey"), "the key stayed in the bedroom lock");
            var restoredBox = Object.FindAnyObjectByType<Ashcombe.Puzzles.MusicBox>();
            Assert.AreEqual(Ashcombe.Puzzles.MusicBox.State.Open, restoredBox.Current, "music box stays open");
            Assert.IsFalse(restoredBox.key.gameObject.activeSelf, "the used key is not lying in the box again");
            var restoredDoor = Object.FindObjectsByType<DoorwayMarker>(FindObjectsSortMode.None).First(m => m.keyId == "BedroomKey").GetComponentInChildren<Door>(true);
            Assert.IsFalse(restoredDoor.gameObject.activeSelf, "bedroom door stays open");
            Assert.IsFalse(Object.FindObjectsByType<KamikazeEye>(FindObjectsSortMode.None).First(e => e.name == "Eye_Bedroom").GetComponent<GhostBrain>().confineArea.HasValue, "bedroom eye released");
            Assert.IsTrue(Object.FindAnyObjectByType<EffigyAwakener>().IsAwake, "Effigy awake again");
            Assert.AreEqual(100f, Health.Current, "full health");
            Assert.AreEqual(code, GameState.Instance.RitualCode, "same Ritual Wing code");
            var restoredCipher = Object.FindAnyObjectByType<Ashcombe.Puzzles.CandleCipher>();
            Assert.IsTrue(restoredCipher.Required.First(c => c.SaveId == litId).IsLit, "candle lit before the checkpoint still burns");
            Assert.AreEqual(1, restoredCipher.Required.Count(c => c.IsLit), "the others are dark again");
            Assert.IsFalse(Object.FindAnyObjectByType<Ashcombe.Puzzles.CodeLock>().Door.locked, "Ritual Wing door stays unlocked");
            Assert.Less(Vector3.Distance(Player.transform.position, new Vector3(-34.5f, 0f, -30.6f)), 2f, "back in the Foyer");
        }

        [UnityTest]
        public IEnumerator MusicBoxPlaysLoudThenGivesTheKey()
        {
            yield return LoadMain();
            Assert.AreEqual(0, Object.FindObjectsByType<KeyItem>(FindObjectsSortMode.None).Count(k => k.GetComponentInParent<Drawer>() == null), "no loose key lying around (the storage key waits in the sideboard)");
            var box = Object.FindAnyObjectByType<Ashcombe.Puzzles.MusicBox>();
            Assert.IsFalse(box.key.gameObject.activeSelf, "key hidden in the closed box");
            int loud = 0;
            System.Action<NoiseEvent> count = e => { if (e.Source == box.gameObject && e.Radius >= 15f) loud++; };
            NoiseSystem.OnNoise += count;
            Place(box.transform.position + box.transform.forward * 1.5f, box.transform.position);
            box.Interact(Player.gameObject);
            Assert.AreEqual(Ashcombe.Puzzles.MusicBox.State.Playing, box.Current);
            Assert.IsFalse(box.CanInteract(Player.gameObject), "can't stop it");
            yield return new WaitForSeconds(box.playSeconds - 1f);
            Assert.IsFalse(box.key.gameObject.activeSelf, "no key while it plays");
            Assert.GreaterOrEqual(loud, 6, "loud noise pulses while playing");
            yield return new WaitForSeconds(1.5f);
            NoiseSystem.OnNoise -= count;
            Assert.AreEqual(Ashcombe.Puzzles.MusicBox.State.Open, box.Current);
            Assert.IsTrue(box.key.gameObject.activeSelf, "key waits in the box");
            box.key.Interact(Player.gameObject);
            Assert.IsTrue(PlayerInventory.Of(Player.gameObject).HasKey("BedroomKey"));
        }

        [UnityTest]
        public IEnumerator CandleCipherNeedsEveryCandleInTheHouse()
        {
            yield return LoadMain();
            var cipher = Object.FindAnyObjectByType<Ashcombe.Puzzles.CandleCipher>();
            Assert.AreEqual(3, cipher.candles.Length, "three on the mirror mantel");
            Assert.GreaterOrEqual(cipher.Required.Count, 11, "mirror candles + every house candle");
            Assert.IsFalse(cipher.Required.Any(c => c.transform.root.name.StartsWith("Ritual Wing")), "Ritual Wing candles don't count");
            foreach (var c in cipher.Required) Assert.IsFalse(c.IsLit, "the house starts dark: " + c.name);

            foreach (var c in cipher.candles) c.Interact(Player.gameObject);
            yield return null;
            Assert.IsFalse(cipher.CodeVisible, "the mirror candles alone are not enough");
            Assert.IsTrue(cipher.candles[0].IsDisturbed, "servants snuff the mirror candles (Rule 4)");

            // Look at the mirror too early: told how many burn.
            string toast = null;
            System.Action<string> grab = m => toast = m;
            GameState.Toast += grab;
            Vector3 n = cipher.code.transform.forward;
            Vector3 stand = cipher.mirror.position - n * 3f;
            stand.y = 0.05f;
            Player.Teleport(stand, Quaternion.LookRotation(new Vector3(n.x, 0f, n.z)));
            yield return new WaitForSeconds(0.3f);
            StringAssert.Contains($"3 / {cipher.Required.Count} candles", toast ?? "", "progress hint");

            var house = cipher.Required.Where(c => !cipher.candles.Contains(c)).ToList();
            foreach (var c in house) c.Interact(Player.gameObject);
            Assert.IsFalse(house[0].IsDisturbed, "house candles are the player's: nobody snuffs them");
            yield return new WaitForSeconds(1.2f);
            Assert.IsTrue(cipher.CodeVisible);
            Assert.AreEqual(GameState.Instance.RitualCode, cipher.code.text);
            Assert.IsTrue(GameState.Instance.MirrorCodeSeen, "code read into the journal");
            GameState.Toast -= grab;

            cipher.candles[1].Restore(); // a servant snuffs one
            yield return new WaitForSeconds(1f);
            Assert.IsFalse(cipher.CodeVisible);
            Assert.Less(cipher.code.alpha, 0.05f, "code fades with the light");
        }

        [UnityTest]
        public IEnumerator RitualDoorNeedsTheCode()
        {
            yield return LoadMain();
            var codeLock = Object.FindAnyObjectByType<Ashcombe.Puzzles.CodeLock>();
            Assert.IsTrue(codeLock.Door.locked, "Ritual Wing door starts locked");
            codeLock.Door.Interact(Player.gameObject);
            Assert.IsTrue(Ashcombe.UI.KeypadScreen.IsOpen, "keypad opens");
            Assert.IsTrue(Player.InputLocked);
            string code = GameState.Instance.RitualCode;
            string wrong = code == "1234" ? "4321" : "1234";
            Assert.IsFalse(codeLock.Submit(wrong));
            Assert.IsTrue(codeLock.Door.locked, "wrong code keeps it locked");
            Assert.IsTrue(codeLock.Submit(code));
            Assert.IsFalse(codeLock.Door.locked, "right code opens it");
            Assert.IsTrue(GameState.Instance.IsDoorUnlocked(codeLock.Door.name));
            yield return null;
        }

        [UnityTest]
        public IEnumerator KeypadReadsTheTopRowDigits()
        {
            yield return LoadMain();
#if UNITY_EDITOR
            var focus = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            var background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            InputSystem.EnableDevice(keyboard);
            keyboard.MakeCurrent();
            try
            {
                Key[] row = { Key.Digit0, Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };
                var codeLock = Object.FindAnyObjectByType<Ashcombe.Puzzles.CodeLock>();
                codeLock.Door.Interact(Player.gameObject);
                Assert.IsTrue(Ashcombe.UI.KeypadScreen.IsOpen, "keypad opens");
                var display = Object.FindAnyObjectByType<Ashcombe.UI.KeypadScreen>().GetComponent<UIDocument>()
                    .rootVisualElement.Q<Label>("keypad-display");

                yield return Press(keyboard, Key.LeftShift);
                Assert.AreEqual("_ _ _ _", display.text, "Shift is not a digit");
                foreach (var digits in new[] { "1234", "5678", "90" })
                {
                    foreach (char c in digits) yield return Press(keyboard, row[c - '0']);
                    Assert.AreEqual(string.Join(" ", digits.PadRight(4, '_').ToCharArray()), display.text);
                    yield return Press(keyboard, Key.Backspace);
                }

                foreach (char c in GameState.Instance.RitualCode) yield return Press(keyboard, row[c - '0']);
                yield return Press(keyboard, Key.Enter);
                Assert.IsFalse(codeLock.Door.locked, "the code typed on the top row opens the door");
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode = focus;
#endif
            }
        }

        static IEnumerator Press(Keyboard keyboard, Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator ACutsceneDoesNotLetAVolacOpenAWardrobeFromAfar()
        {
            yield return LoadMain();
            var mic = Object.FindAnyObjectByType<PlayerMicrophone>();
            if (mic != null) mic.enabled = false;
            var eye = Object.FindObjectsByType<KamikazeEye>(FindObjectsSortMode.None).First(e => e.name == "Eye_Kitchen").GetComponent<GhostBrain>();
            foreach (var other in Object.FindObjectsByType<GhostBrain>(FindObjectsSortMode.None))
                if (other != eye) other.gameObject.SetActive(false);

            // A wardrobe it can walk to, and a starting point 7-11 m of walking away from it.
            var path = new UnityEngine.AI.NavMeshPath();
            HidingSpot spot = null;
            Vector3 start = default;
            foreach (var s in HidingSpot.All)
            {
                if (!eye.Agent.CalculatePath(s.SearchPosition, path) || path.status != UnityEngine.AI.NavMeshPathStatus.PathComplete) continue;
                for (int i = 0; i < 48 && spot == null; i++)
                {
                    Vector3 p = s.SearchPosition + Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward * (6f + i / 12);
                    if (!UnityEngine.AI.NavMesh.SamplePosition(p, out var hit, 0.5f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                    if (!UnityEngine.AI.NavMesh.CalculatePath(hit.position, s.SearchPosition, UnityEngine.AI.NavMesh.AllAreas, path)
                        || path.status != UnityEngine.AI.NavMeshPathStatus.PathComplete) continue;
                    float walk = 0f;
                    for (int c = 1; c < path.corners.Length; c++) walk += Vector3.Distance(path.corners[c - 1], path.corners[c]);
                    if (walk < 7f || walk > 11f) continue;
                    spot = s;
                    start = hit.position;
                }
                if (spot != null) break;
            }
            Assert.IsNotNull(spot, "a reachable wardrobe with room to walk to it");

            Place(spot.ExitPose.position, spot.transform.position);
            spot.Interact(Player.gameObject);
            Assert.IsTrue(Player.IsHidden);
            eye.Agent.Warp(start);
            typeof(GhostPerception).GetProperty("LastSeenTime").SetValue(eye.Perception, Time.time); // saw them vanish
            eye.LastKnownPosition = spot.SearchPosition;
            eye.BeginSearch(spot.SearchPosition, 20f, 4f, true);
            var search = (Ashcombe.AI.States.SearchState)eye.CurrentState;
            Assert.AreSame(spot, search.CurrentSpot, "on its way to the wardrobe");
            yield return new WaitForSeconds(0.3f);

            CutsceneDirector.Instance.PlayMusicBox(Object.FindAnyObjectByType<Ashcombe.Puzzles.MusicBox>());
            Assert.IsTrue(CutsceneDirector.IsPlaying);
            yield return null;
            yield return null;
            Vector3 held = eye.transform.position;
            yield return new WaitForSeconds(0.5f);
            Assert.Less(Vector3.Distance(held, eye.transform.position), 0.1f, "frozen during the cutscene");
            CutsceneDirector.Instance.SkipCurrent();
            while (CutsceneDirector.IsPlaying) yield return null;

            // It walks the rest of the way, and only then opens the doors (the burst moves it, so measure the frame before).
            float distance = Vector3.Distance(eye.transform.position, spot.SearchPosition);
            Assert.Greater(distance, 3f, "still far off when the cutscene ends");
            for (float t = 0f; t < 12f && eye.CurrentStateId != GhostStateId.Caught; t += Time.deltaTime)
            {
                distance = Vector3.Distance(eye.transform.position, spot.SearchPosition);
                yield return null;
            }
            Assert.AreEqual(GhostStateId.Caught, eye.CurrentStateId, "it goes on to the wardrobe and finds the player");
            Assert.Less(distance, 1.5f, "it stood at the wardrobe when it opened it");
        }

        [UnityTest]
        public IEnumerator EffigyWakingDoesNotGiveAwayAHiddenPlayer()
        {
            yield return LoadMain();
            var awakener = Object.FindAnyObjectByType<EffigyAwakener>();
            // The wardrobe closest to any statue, and that statue as the one that wakes.
            var spots = Object.FindObjectsByType<Ashcombe.World.HidingSpot>(FindObjectsSortMode.None);
            HidingSpot spot = null; GameObject statue = null; float best = float.MaxValue;
            foreach (var st in awakener.statues)
                foreach (var hs in spots)
                {
                    float d = Vector3.Distance(st.transform.position, hs.transform.position);
                    if (d < best) { best = d; spot = hs; statue = st; }
                }
            awakener.statues.Clear();
            awakener.statues.Add(statue);

            // Mute live host microphone during headless stealth test so ambient room noise cannot trigger wardrobe detection.
            var mic = Object.FindAnyObjectByType<PlayerMicrophone>();
            if (mic != null) mic.enabled = false;

            // Hide (the wardrobe's own noise) long before it wakes, as in the playtest.
            Place(spot.ExitPose.position, spot.transform.position);
            spot.Interact(Player.gameObject);
            Assert.IsTrue(Player.IsHidden);
            yield return new WaitForSeconds(0.5f);

            awakener.WakeNow();
            yield return null;
            var effigy = awakener.effigy;
            Assert.IsFalse(effigy.Suspicion.LastStimulusIsPlayerTrace, "its own waking is not a player trace");
            foreach (var eye in Object.FindObjectsByType<KamikazeEye>(FindObjectsSortMode.None))
            {
                var b2 = eye.GetComponent<GhostBrain>();
                if (Time.time - b2.Suspicion.LastStimulusTime < 0.5f)
                    Assert.IsFalse(b2.Suspicion.LastStimulusIsPlayerTrace, eye.name + ": the waking noise is not a player trace");
            }

            yield return new WaitForSeconds(20f);
            Assert.IsFalse(Health.IsDead, $"hidden player (wardrobe {best:0.0} m from the statue) not found");
            Assert.IsTrue(Player.IsHidden, "still hidden");
        }

        static Ashcombe.Puzzles.SigilPlaque Plaque(Ashcombe.Puzzles.SigilCircle c, string sigil) => c.plaques.First(p => p.sigil == sigil);

        [UnityTest]
        public IEnumerator SigilCircleWantsTheBindingOrder()
        {
            yield return LoadMain();
            var circle = Object.FindAnyObjectByType<Ashcombe.Puzzles.SigilCircle>();
            Assert.AreEqual(7, circle.plaques.Count, "seven plaques");
            CollectionAssert.IsSubsetOf(new[] { "Candle", "Bell", "Ladle", "Key" }, circle.plaques.Select(p => p.sigil).ToList());

            int gongs = 0;
            System.Action<NoiseEvent> count = e => { if (e.Source == circle.gameObject && e.Radius >= 15f) gongs++; };
            NoiseSystem.OnNoise += count;

            Plaque(circle, "Candle").Interact(Player.gameObject);
            Plaque(circle, "Bell").Interact(Player.gameObject);
            Assert.AreEqual(2, circle.Progress);
            Plaque(circle, "Key").Interact(Player.gameObject); // Ladle comes before the Key
            Assert.AreEqual(0, circle.Progress, "wrong sigil resets");
            Assert.IsFalse(Plaque(circle, "Candle").Pressed, "all plaques rise again");
            Assert.AreEqual(1, gongs, "the gong sounds");

            Plaque(circle, "Needle").Interact(Player.gameObject); // a decoy
            Assert.AreEqual(2, gongs);

            foreach (var s in new[] { "Candle", "Bell", "Ladle", "Key" }) Plaque(circle, s).Interact(Player.gameObject);
            NoiseSystem.OnNoise -= count;
            Assert.IsTrue(GameState.Instance.SigilOrderSolved, "solved");
            Assert.IsTrue(circle.Solved);
            Assert.IsFalse(Plaque(circle, "Broom").CanInteract(Player.gameObject), "a solved circle takes no more presses");
            yield return null;
        }

        [UnityTest]
        public IEnumerator TakingTheBookWakesTheHouse()
        {
            yield return LoadMain();
            var awakener = Object.FindAnyObjectByType<EffigyAwakener>();
            var book = Object.FindAnyObjectByType<Ashcombe.Puzzles.LiberPickup>();
            var eye = Object.FindObjectsByType<KamikazeEye>(FindObjectsSortMode.None).First().GetComponent<SuspicionMeter>();
            float sight = eye.sightGainPerSecond;
            var objective = Object.FindAnyObjectByType<UIDocument>().rootVisualElement.Q<Label>("objective");
            yield return null;
            StringAssert.StartsWith(StoryText.ObjectiveFindBook, objective.text);

            book.Interact(Player.gameObject);
            // Taking the Book triggers the Effigy Awakening cutscene (~3.2s); skip it cleanly to assert post-wake state.
            if (CutsceneDirector.IsPlaying && CutsceneDirector.Instance != null)
            {
                CutsceneDirector.Instance.SkipCurrent();
                for (int i = 0; i < 40 && CutsceneDirector.IsPlaying; i++) yield return null;
            }
            yield return null;
            Assert.IsTrue(GameState.Instance.HasBook);
            Assert.IsFalse(book.gameObject.activeSelf);
            Assert.IsTrue(awakener.IsAwake, "the Effigy wakes");
            Assert.IsTrue(Checkpoint.Has, "checkpoint after the Book");
            Assert.Greater(eye.sightGainPerSecond, sight, "eyes turn uneasy");
            Assert.AreEqual(15f, Object.FindAnyObjectByType<Gargoyle>().callSearchSeconds, "screams keep the Volac searching longer");
            StringAssert.StartsWith(StoryText.ObjectiveEscape, objective.text);
        }

        [UnityTest]
        public IEnumerator BookWhenTheEffigyAlreadyWalksMakesItStronger()
        {
            yield return LoadMain();
            var awakener = Object.FindAnyObjectByType<EffigyAwakener>();
            awakener.WakeNow();
            Object.FindAnyObjectByType<Ashcombe.Puzzles.LiberPickup>().Interact(Player.gameObject);
            yield return null;
            Assert.IsTrue(awakener.IsEmpowered);
        }

        [UnityTest]
        public IEnumerator AltarChoiceInTheCircle()
        {
            yield return LoadMain();
            var circle = Object.FindAnyObjectByType<Ashcombe.Puzzles.SigilCircle>();
            Ending? ending = null;
            System.Action<Ending> got = e => ending = e;
            GameEvents.EndingRequested += got;

            // Without the notes and the order: only reading is offered.
            Object.FindAnyObjectByType<Ashcombe.Puzzles.LiberPickup>().Interact(Player.gameObject);
            if (CutsceneDirector.IsPlaying && CutsceneDirector.Instance != null)
            {
                CutsceneDirector.Instance.SkipCurrent();
                for (int i = 0; i < 40 && CutsceneDirector.IsPlaying; i++) yield return null;
            }
            Place(circle.transform.position + Vector3.right * 1f + Vector3.up * 0.05f, circle.transform.position);
            yield return null;
            yield return null;
            Assert.IsFalse(Ashcombe.UI.AltarChoiceScreen.IsOpen, "no popup just for walking into the circle");
            var centre = circle.GetComponentInChildren<Ashcombe.Puzzles.CircleCentre>();
            Assert.IsNotNull(centre, "centre spot built at runtime");
            Assert.IsTrue(centre.CanInteract(Player.gameObject));
            centre.Interact(Player.gameObject);
            Assert.IsTrue(Ashcombe.UI.AltarChoiceScreen.IsOpen, "opening the Book at the centre offers the choice");
            var root = Object.FindAnyObjectByType<UIDocument>().rootVisualElement;
            Assert.AreEqual(DisplayStyle.None, root.Q("choice-unmake").resolvedStyle.display, "Unmake hidden without notes + order");
            Object.FindAnyObjectByType<Ashcombe.UI.AltarChoiceScreen>().Close();
            Place(circle.transform.position + Vector3.right * 6f + Vector3.up * 0.05f, circle.transform.position);
            yield return null;
            Place(circle.transform.position + Vector3.right * 1f + Vector3.up * 0.05f, circle.transform.position);
            yield return null;
            yield return null;
            Assert.IsFalse(Ashcombe.UI.AltarChoiceScreen.IsOpen, "stepping out and back in does not pop it up again");

            // All five notes and the order: Unmake.
            for (int i = 0; i < 5; i++) Take(i);
            foreach (var s2 in new[] { "Candle", "Bell", "Ladle", "Key" }) Plaque(circle, s2).Interact(Player.gameObject);
            Assert.IsTrue(Ashcombe.Puzzles.SigilCircle.CanUnmake(GameState.Instance));
            circle.ChooseUnmake();
            Assert.IsTrue(GameState.Instance.BookUnmade);
            yield return null;
            Assert.AreEqual(StoryText.ObjectiveCollapse, root.Q<Label>("objective").text);

            circle.ChooseRead();
            Assert.AreEqual(Ending.Possessed, ending, "reading aloud = Possessed");
            GameEvents.EndingRequested -= got;
        }

        static Label Ui(string name) => Object.FindAnyObjectByType<UIDocument>().rootVisualElement.Q<Label>(name);
        static VisualElement UiEl(string name) => Object.FindAnyObjectByType<UIDocument>().rootVisualElement.Q(name);
        static string DebugHit()
        {
            var it = Player.GetComponent<PlayerInteractor>();
            var hits = Physics.SphereCastAll(Player.EyePosition, it.aimRadius, Player.LookDirection, it.reach, GameLayers.SightBlockerMask, QueryTriggerInteraction.Collide);
            return $"r {it.aimRadius} reach {it.reach}: " + string.Join(" | ", hits.OrderBy(h => h.distance).Select(h => $"{h.distance:0.00} {h.collider.name}<{h.collider.transform.parent?.name} trig {h.collider.isTrigger} size {h.collider.bounds.size}"));
        }

        static void TakeBook() => Object.FindAnyObjectByType<Ashcombe.Puzzles.LiberPickup>().Interact(Player.gameObject);

        [Test]
        public void StealthRatingThresholds()
        {
            Assert.AreEqual("Ghost", StoryText.Rating(0, 0));
            Assert.AreEqual("Shadow", StoryText.Rating(2, 1));
            Assert.AreEqual("Shadow", StoryText.Rating(1, 0));
            Assert.AreEqual("Noisy", StoryText.Rating(3, 0));
            Assert.AreEqual("Noisy", StoryText.Rating(0, 2));
        }

        [UnityTest]
        public IEnumerator FrontDoorStaysShutWithoutTheBook()
        {
            yield return LoadMain();
            var exit = Object.FindAnyObjectByType<ExitDoor>();
            Assert.IsNotNull(exit, "front door in the Foyer");
            Assert.Less(Vector3.Distance(exit.transform.position, Player.transform.position), 8f, "near the start");
            string toast = null;
            System.Action<string> grab = m => toast = m;
            GameState.Toast += grab;
            exit.Interact(Player.gameObject);
            GameState.Toast -= grab;
            Assert.AreEqual(StoryText.ExitLocked, toast);
            Assert.IsFalse(Ashcombe.UI.EndingScreen.IsShowing);
            yield return null;
        }

        static IEnumerator WaitForEndingFreeze(float timeoutSeconds = 18f)
        {
            float until = Time.realtimeSinceStartup + timeoutSeconds;
            while (Time.timeScale > 0.01f && Time.realtimeSinceStartup < until)
                yield return null;
        }

        [UnityTest]
        public IEnumerator EscapeEndingWithRating()
        {
            yield return LoadMain();
            PlayerPrefs.DeleteKey(Ashcombe.UI.EndingScreen.PrefKey(Ending.Escape));
            TakeBook();
            Object.FindAnyObjectByType<ExitDoor>().Interact(Player.gameObject);
            Assert.IsTrue(Ashcombe.UI.EndingScreen.IsShowing);
            Assert.IsTrue(CutsceneDirector.IsPlaying, "3D Escape ending cutscene plays first");
            yield return WaitForEndingFreeze();
            Assert.AreEqual(0f, Time.timeScale, "world stops on the ending");
            Assert.AreEqual("Escape", Ui("ending-title").text);
            StringAssert.Contains("Walking, never running", Ui("ending-text").text);
            StringAssert.Contains("GHOST", Ui("ending-rating").text, "nobody saw us");
            StringAssert.Contains("Notes 0 / 5", Ui("ending-stats").text, "run summary stats shown");
            Assert.AreEqual(DisplayStyle.Flex, UiEl("ending-badge").resolvedStyle.display, "new ending badge shown on first unlock");
            Assert.AreEqual(1, PlayerPrefs.GetInt(Ashcombe.UI.EndingScreen.PrefKey(Ending.Escape)), "remembered for the gallery");
            Assert.IsFalse(Checkpoint.Has, "a finished game leaves no checkpoint");
            Time.timeScale = 1f;
        }

        [UnityTest]
        public IEnumerator ReadingAloudIsPossessed()
        {
            yield return LoadMain();
            TakeBook();
            Object.FindAnyObjectByType<Ashcombe.Puzzles.SigilCircle>().ChooseRead();
            Assert.IsTrue(CutsceneDirector.IsPlaying, "3D Possessed ending cutscene plays first");
            yield return WaitForEndingFreeze();
            Assert.AreEqual(0f, Time.timeScale, "world stops on the ending");
            Assert.AreEqual("Possessed", Ui("ending-title").text);
            StringAssert.Contains("Rule 8. Do not read the final page.", Ui("ending-text").text);
            Time.timeScale = 1f;
        }

        [UnityTest]
        public IEnumerator TruthCollapseThenOutTheDoor()
        {
            yield return LoadMain();
            var circle = Object.FindAnyObjectByType<Ashcombe.Puzzles.SigilCircle>();
            for (int i = 0; i < 5; i++) Take(i);
            foreach (var s2 in new[] { "Candle", "Bell", "Ladle", "Key" }) Plaque(circle, s2).Interact(Player.gameObject);
            TakeBook();
            int lightsBefore = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Count(l => l.enabled && l.type != LightType.Directional);
            circle.ChooseUnmake();
            Assert.IsTrue(Ashcombe.UI.EndingScreen.TruthCardShowing, "the Truth card first");
            Assert.AreEqual(0f, Time.timeScale);
            typeof(Ashcombe.UI.EndingScreen).GetMethod("CloseTruthCard", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(Object.FindAnyObjectByType<Ashcombe.UI.EndingScreen>(), null);
            Assert.AreEqual(1f, Time.timeScale);

            var collapse = Object.FindAnyObjectByType<CollapsePhase>();
            Assert.IsTrue(collapse.Active, "the house is falling");
            Assert.AreEqual(0, Object.FindObjectsByType<GhostBrain>(FindObjectsSortMode.None).Length, "every servant faded");
            yield return new WaitForSeconds(20f);
            int lightsNow = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Count(l => l.enabled && l.type != LightType.Directional);
            Assert.Less(lightsNow, lightsBefore, "lights going out");
            StringAssert.StartsWith("The house falls in", Ui("effigy-timer").text);
            Assert.IsFalse(Health.IsDead);

            Object.FindAnyObjectByType<ExitDoor>().Interact(Player.gameObject);
            Assert.IsTrue(CutsceneDirector.IsPlaying, "3D Truth ending cutscene plays first");
            yield return WaitForEndingFreeze();
            Assert.AreEqual(0f, Time.timeScale, "world stops on the ending");
            Assert.AreEqual("Truth", Ui("ending-title").text);
            StringAssert.Contains("We are going home", Ui("ending-text").text);
            StringAssert.Contains("Notes 5 / 5", Ui("ending-stats").text);
            Time.timeScale = 1f;
        }

        [UnityTest]
        public IEnumerator CollapseOutOfTimeKills()
        {
            yield return LoadMain();
            var circle = Object.FindAnyObjectByType<Ashcombe.Puzzles.SigilCircle>();
            for (int i = 0; i < 5; i++) Take(i);
            foreach (var s2 in new[] { "Candle", "Bell", "Ladle", "Key" }) Plaque(circle, s2).Interact(Player.gameObject);
            TakeBook();
            Object.FindAnyObjectByType<CollapsePhase>().timeLimit = 2f;
            circle.ChooseUnmake();
            typeof(Ashcombe.UI.EndingScreen).GetMethod("CloseTruthCard", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(Object.FindAnyObjectByType<Ashcombe.UI.EndingScreen>(), null);
            yield return new WaitForSeconds(5f);
            Assert.IsTrue(Health.IsDead, "out of time");
            Assert.AreEqual(StoryText.CollapseDeath, Ui("game-over-reason").text);
        }

        [UnityTest]
        public IEnumerator HudShowsEffigyCountdown()
        {
            yield return LoadMain();
            yield return new WaitForSeconds(0.2f);
            var timer = Object.FindAnyObjectByType<UIDocument>().rootVisualElement.Q<Label>("effigy-timer");
            StringAssert.IsMatch(@"^The Effigy wakes in (3:00|2:5\d)$", timer.text);
            var awakener = Object.FindAnyObjectByType<EffigyAwakener>();
            awakener.WakeNow();
            yield return null;
            StringAssert.StartsWith("The Effigy grows stronger in", timer.text);
            awakener.EmpowerNow();
            yield return null;
            Assert.AreEqual("The Effigy is at full strength", timer.text);
        }

        [UnityTest]
        public IEnumerator EffigyEmpowersAndKillsOnCatch()
        {
            yield return LoadMain();
            var awakener = Object.FindAnyObjectByType<EffigyAwakener>();
            float chase = awakener.effigy.chaseSpeed;
            float hearing = awakener.effigy.GetComponent<GhostPerception>().hearingMultiplier;
            awakener.empowerAfterSeconds = 0f;
            yield return null;
            yield return null;
            Assert.IsTrue(awakener.IsAwake && awakener.IsEmpowered);
            Assert.AreEqual(chase * awakener.empowerSpeedMultiplier, awakener.effigy.chaseSpeed, 0.01f);
            Assert.AreEqual(hearing * awakener.empowerHearingMultiplier, awakener.effigy.GetComponent<GhostPerception>().hearingMultiplier, 0.01f);

            GameEvents.RaisePlayerCaught(awakener.effigy);
            Assert.IsTrue(Health.IsDead, "a catch kills outright");
        }
        [UnityTest]
        public IEnumerator SoundIsWiredAndFollowsTheGame()
        {
            yield return LoadMain();
            var audio = Object.FindAnyObjectByType<GameAudio>();
            Assert.IsNotNull(audio, "_Ashcombe Story/Audio");
            var bank = audio.bank;
            Assert.IsNotNull(bank);
            Assert.IsNotNull(bank.footsteps);
            bool live = audio.AmbiencePlaying; // false when the machine has no audio device (CI)
            Assert.IsNotNull(Player.footstepAudio != null ? Player.footstepAudio.clip : null, "footsteps");
            foreach (var d in Object.FindObjectsByType<Door>(FindObjectsSortMode.None))
                Assert.IsNotNull(d.audioSource != null ? d.audioSource.clip : null, d.name + " has a door sound");

            // Every slot of the bank has a clip (team, 2026-10-20), and each one reached its source.
            foreach (var f in typeof(SoundBank).GetFields().Where(f => f.FieldType == typeof(AudioClip)))
                Assert.IsTrue((AudioClip)f.GetValue(bank) != null, "SoundBank." + f.Name + " (missing or renamed file?)");
            AudioClip ClipOf(AudioSource s) => s != null ? s.clip : null;
            Assert.AreEqual(bank.eyeBurst, ClipOf(Object.FindAnyObjectByType<Ashcombe.AI.KamikazeEye>().burstAudio));
            Assert.AreEqual(bank.gargoyleScream, ClipOf(Object.FindAnyObjectByType<Ashcombe.AI.Gargoyle>().screamAudio));
            Assert.AreEqual(bank.effigyWake, ClipOf(Object.FindAnyObjectByType<EffigyAwakener>().wakeAudio));
            Assert.AreEqual(bank.musicBoxTune, ClipOf(Object.FindAnyObjectByType<Ashcombe.Puzzles.MusicBox>().tune));
            Assert.AreEqual(bank.gong, ClipOf(Object.FindAnyObjectByType<Ashcombe.Puzzles.SigilCircle>().gong));
            Assert.AreEqual(bank.wrongCode, ClipOf(Object.FindAnyObjectByType<Ashcombe.Puzzles.CodeLock>().clunk));
            Assert.AreEqual(bank.wardrobe, ClipOf(Object.FindAnyObjectByType<HidingSpot>().doorAudio));
            Assert.AreEqual(bank.bottleShatter, ClipOf(Object.FindAnyObjectByType<Throwable>().impactAudio));
            Assert.AreEqual(bank.collapseRumble, ClipOf(Object.FindAnyObjectByType<CollapsePhase>().rumble));
            Assert.AreEqual(bank.heal, ClipOf(Object.FindAnyObjectByType<HealingSpiritSpawner>().spirit.healAudio));

            // Candles burn audibly only while lit.
            var candle = Object.FindObjectsByType<CandleLight>(FindObjectsSortMode.None).First(c => !c.IsLit);
            Assert.AreEqual(bank.candleBurn, candle.burnAudio.clip);
            candle.Interact(Player.gameObject);
            if (live) Assert.IsTrue(candle.burnAudio.isPlaying, "lit candle crackles");
            candle.Interact(Player.gameObject);
            Assert.IsFalse(candle.burnAudio.isPlaying, "snuffed candle is quiet");

            // Lamp buzz: short range only (owner).
            Assert.Greater(audio.LampCount, 0, "lamps hum");
            foreach (var hum in Object.FindObjectsByType<LightHum>(FindObjectsSortMode.None))
                Assert.LessOrEqual(hum.source.maxDistance, 3f, hum.name + " buzz is short-range");

            // Voices follow the state machine.
            yield return null;
            foreach (var eye in Object.FindObjectsByType<KamikazeEye>(FindObjectsSortMode.None))
                Assert.AreEqual(bank.eyeHover, eye.GetComponent<EnemyVoice>().Current, eye.name);
            var awakener = Object.FindAnyObjectByType<EffigyAwakener>();
            var voice = awakener.effigy.GetComponent<EnemyVoice>();
            Assert.IsNotNull(voice);
            awakener.WakeNow();
            yield return null;
            awakener.effigy.ChangeState(GhostStateId.Patrol);
            yield return null;
            Assert.AreEqual(bank.effigyIdle, voice.Current);
            awakener.effigy.ChangeState(GhostStateId.Search);
            yield return null;
            Assert.AreEqual(bank.effigySearch, voice.Current);
            awakener.effigy.ChangeState(GhostStateId.Chase);
            yield return null;
            Assert.AreEqual(bank.effigyChase, voice.Current);

            // Ending: the house goes quiet, the music comes in (owner: music on the ending screen only).
            Assert.IsFalse(audio.MusicPlaying, "no music in the house");
            GameEvents.RaiseEndingRequested(Ending.Escape);
            yield return new WaitForSecondsRealtime(3f);
            if (live) Assert.IsTrue(audio.MusicPlaying, "ending music");
            Assert.IsFalse(audio.AmbiencePlaying, "ambience faded out");
            Assert.IsFalse(voice.enabled, "enemy voices stop on the ending");
            Time.timeScale = 1f;
        }

        // ---------- The house holds the player in (2026-10-20 audit: kitchen walls/drawers, wardrobe exit) ----------

        static readonly string[] k_WallWords = { "Wall", "Post", "EndPost", "Corner", "Window", "Gap Wall" };

        [UnityTest]
        public IEnumerator EveryWallYouSeeIsSolid()
        {
            yield return LoadMain();
            var holes = new System.Collections.Generic.List<string>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !k_WallWords.Any(w => r.name.Contains(w)) || r.bounds.size.y < 1.5f) continue;
                if (r.GetComponentInParent<Door>() != null || r.GetComponentInParent<TransitionDoor>() != null || r.GetComponentInParent<ExitDoor>() != null) continue;
                if (r.bounds.size.x < 0.05f && r.bounds.size.z < 0.05f) continue;
                if (!Solidity.IsSolid(r)) holes.Add(r.name);
            }
            CollectionAssert.IsEmpty(holes, "wall pieces without a collider");

            var loose = new System.Collections.Generic.List<string>();
            foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects().Where(g => g.name.EndsWith("Props")))
                foreach (Transform t in root.transform)
                {
                    var rs = t.GetComponentsInChildren<MeshRenderer>().Where(x => x.enabled).ToArray();
                    if (rs.Length == 0) continue;
                    var b = rs.Aggregate(rs[0].bounds, (acc, x) => { acc.Encapsulate(x.bounds); return acc; });
                    if (b.size.y < 0.6f || b.min.y > 0.5f) continue;
                    if (Physics.OverlapBox(b.center, b.extents * 0.5f, Quaternion.identity, GameLayers.SolidMask, QueryTriggerInteraction.Ignore).Length == 0)
                        loose.Add(root.name + "/" + t.name);
                }
            CollectionAssert.IsEmpty(loose, "furniture you can walk through");
        }

        [UnityTest]
        public IEnumerator NoOpeningOntoTheVoid()
        {
            yield return LoadMain();
            var tri = UnityEngine.AI.NavMesh.CalculateTriangulation();
            var open = new System.Collections.Generic.List<Vector3>();
            for (int t = 0; t < tri.indices.Length; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    Vector3 a = tri.vertices[tri.indices[t + e]], b = tri.vertices[tri.indices[t + (e + 1) % 3]];
                    if (a.y > 1f || b.y > 1f) continue; // only the floors the player walks on
                    Vector3 mid = (a + b) * 0.5f, n = Vector3.Cross(Vector3.up, (b - a).normalized);
                    foreach (var dir in new[] { n, -n })
                    {
                        if (UnityEngine.AI.NavMesh.SamplePosition(mid + dir * 0.3f, out _, 0.1f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                        bool blocked = new[] { 0.6f, 1.6f, 2.8f }.All(h => Physics.Raycast(mid + Vector3.up * h, dir, 1.6f, GameLayers.SolidMask, QueryTriggerInteraction.Ignore));
                        if (blocked) continue;
                        if (!Physics.Raycast(mid + dir * 1.6f + Vector3.up * 1.5f, Vector3.down, 8f, GameLayers.SolidMask, QueryTriggerInteraction.Ignore))
                            open.Add(mid);
                    }
                }
            Assert.IsEmpty(open, "the floor ends behind an open wall at: " + string.Join(" ", open.Take(5)));
        }

        [UnityTest]
        public IEnumerator WardrobesLetYouOutInsideTheRoom()
        {
            yield return LoadMain();
            foreach (var spot in Object.FindObjectsByType<HidingSpot>(FindObjectsSortMode.None))
            {
                var authored = spot.ExitPose.position;
                Assert.Less(Vector3.Distance(authored, spot.SafeExit().position), 0.01f, spot.name + ": authored exit is free");
                Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(authored, out _, 0.6f, UnityEngine.AI.NavMesh.AllAreas), spot.name + " exit on the NavMesh");

                spot.Interact(Player.gameObject);
                Assert.IsTrue(Player.IsHidden);
                yield return null;
                spot.Interact(Player.gameObject);
                yield return null;
                yield return null;
                Assert.IsFalse(Player.IsHidden);
                Assert.IsTrue(Physics.Raycast(Player.transform.position + Vector3.up, Vector3.down, 2f, GameLayers.SolidMask, QueryTriggerInteraction.Ignore),
                    spot.name + ": floor under the player after leaving");
            }
        }

        [UnityTest]
        public IEnumerator FallingIntoTheVoidPutsYouBack()
        {
            yield return LoadMain();
            yield return new WaitForSeconds(1.2f); // stood on the floor long enough to be remembered
            Vector3 safe = Player.transform.position;
            Player.Teleport(safe + new Vector3(0f, -30f, 0f), Player.transform.rotation);
            yield return null;
            yield return null;
            Assert.Greater(Player.transform.position.y, -1f, "back in the house");
            Assert.Less(Vector3.Distance(Player.transform.position, safe), 3f);
        }

        [UnityTest]
        public IEnumerator PickedUpBottleIsInTheHandNotOnTheTable()
        {
            yield return LoadMain();
            var bottle = Object.FindObjectsByType<Throwable>(FindObjectsSortMode.None).First();
            foreach (var r in bottle.GetComponentsInChildren<Renderer>())
                Assert.IsFalse(r.isPartOfStaticBatch, r.name + " is static-batched: it would stay drawn on the table");
            Vector3 table = bottle.transform.position;
            var thrower = Player.GetComponent<PlayerThrower>();
            thrower.PickUp(bottle);
            yield return null;
            Assert.IsTrue(thrower.IsHolding);
            Assert.AreEqual(thrower.holdPoint, bottle.transform.parent);
            Assert.Greater(Vector3.Distance(bottle.transform.position, table), 0.5f);
            var hint = Object.FindAnyObjectByType<UIDocument>().rootVisualElement.Q("hold-hint");
            yield return null;
            Assert.AreEqual(DisplayStyle.Flex, hint.style.display.value, "throw / drop hint shown");
        }

        [UnityTest]
        public IEnumerator DebugLabelsOnlyWithGizmos()
        {
            yield return LoadMain();
            Assert.IsFalse(Ashcombe.AI.GhostDebugView.ShowLabels, "no ghost labels in normal play");
            Assert.IsFalse(DevView.GizmosOn);
        }

        [UnityTest]
        public IEnumerator EveryPlaceTheStoryNeedsIsReachable()
        {
            yield return LoadMain();
            // Open the bedroom (its locked door carves the NavMesh) so the notes inside count.
            foreach (var d in Object.FindObjectsByType<Door>(FindObjectsSortMode.None).Where(d => d.locked)) d.Unlock();
            yield return null;
            yield return null;
            Vector3 from = Player.transform.position;
            var targets = new System.Collections.Generic.List<(string name, Vector3 at)>();
            targets.AddRange(Object.FindObjectsByType<JournalPickup>(FindObjectsSortMode.None).Select(p => (p.name, p.transform.position)));
            targets.AddRange(Object.FindObjectsByType<HidingSpot>(FindObjectsSortMode.None).Select(h => (h.name, h.ExitPose.position)));
            targets.Add(("Music Box", Object.FindAnyObjectByType<Ashcombe.Puzzles.MusicBox>().transform.position));
            targets.Add(("Ritual Wing door", Object.FindAnyObjectByType<Ashcombe.Puzzles.CodeLock>().transform.position));
            targets.Add(("Front Door", Object.FindAnyObjectByType<ExitDoor>().transform.position));
            var unreachable = new System.Collections.Generic.List<string>();
            foreach (var (name, at) in targets)
            {
                if (!UnityEngine.AI.NavMesh.SamplePosition(at, out var hit, 2.5f, UnityEngine.AI.NavMesh.AllAreas)) { unreachable.Add(name + " (off the NavMesh)"); continue; }
                var path = new UnityEngine.AI.NavMeshPath();
                UnityEngine.AI.NavMesh.CalculatePath(from, hit.position, UnityEngine.AI.NavMesh.AllAreas, path);
                if (path.status != UnityEngine.AI.NavMeshPathStatus.PathComplete) unreachable.Add(name);
            }
            CollectionAssert.IsEmpty(unreachable, "cannot be reached from the Foyer");
        }

        [UnityTest]
        public IEnumerator MusicBoxReachesTheCorridorButNotTheFarSideOfTheHouse()
        {
            yield return LoadMain();
            var brains = Object.FindObjectsByType<GhostBrain>(FindObjectsSortMode.None);
            var kitchen = brains.First(b => b.name == "Eye_Kitchen");
            var foyer = brains.First(b => b.name == "Eye_Foyer");
            // The kitchen eye on its round in the corridor toward the Watcher (route stops 2 and 3, behind walls).
            kitchen.Agent.Warp(kitchen.route.GetPosition(3));
            kitchen.Stop();
            yield return null;
            Assert.AreEqual(0f, kitchen.Suspicion.Value, 0.01f);

            Object.FindAnyObjectByType<Ashcombe.Puzzles.MusicBox>().Interact(Player.gameObject);
            yield return new WaitForSeconds(3.2f);
            Assert.GreaterOrEqual(kitchen.Suspicion.Value, kitchen.suspiciousThreshold, "the tune carries down the corridor (around the walls)");
            Assert.AreNotEqual(GhostStateId.Patrol, kitchen.CurrentStateId, "the kitchen eye comes to look");
            Assert.Less(foyer.Suspicion.Value, foyer.suspiciousThreshold, "the far side of the house stays quiet");
        }

        [UnityTest]
        public IEnumerator EffigyHearsTwiceAsFarAndRunsToWhatItHears()
        {
            yield return LoadMain();
            var awakener = Object.FindAnyObjectByType<EffigyAwakener>();
            var effigy = awakener.effigy;
            Assert.AreEqual(2f, effigy.GetComponent<GhostPerception>().hearingMultiplier, 0.01f, "owner: hearing x2");
            Assert.AreEqual(effigy.alertRunSpeed, effigy.investigateSpeed, 0.01f, "it runs to a sound");
            Assert.Less(effigy.investigateSpeed, Player.run.speed, "a running player still gets away");
            awakener.WakeNow();
            Assert.Greater(effigy.HoldUntil, Time.time, "it roars a moment before it hunts");
            yield return new WaitForSeconds(awakener.roarSeconds + 0.1f);
            NoiseSystem.Emit(effigy.transform.position + effigy.transform.right * 12f, 18f, NoiseType.Impact);
            yield return new WaitForSeconds(1.5f);
            Assert.AreEqual(GhostStateId.Investigate, effigy.CurrentStateId);
            Assert.AreEqual(effigy.investigateSpeed, effigy.Agent.speed, 0.05f, "running, not walking");
        }

        [UnityTest]
        public IEnumerator EnemyVoicesFadeFastAndAreMuffledBehindWalls()
        {
            yield return LoadMain();
            yield return null;
            var eyes = Object.FindObjectsByType<KamikazeEye>(FindObjectsSortMode.None).Select(e => e.GetComponent<EnemyVoice>()).ToArray();
            Assert.IsTrue(eyes.All(v => v != null));
            var voice = eyes[0];
            // Steep fall-off: loud close by, faint by the middle, silent at the edge (linear kept ~50% at half range).
            Assert.AreEqual(1f, voice.RolloffAt(1f), 0.01f);
            Assert.Less(voice.RolloffAt(voice.maxDistance * 0.5f), 0.3f);
            Assert.AreEqual(0f, voice.RolloffAt(voice.maxDistance), 0.01f);
            Assert.AreEqual(AudioRolloffMode.Custom, voice.Source.rolloffMode);
            Assert.AreEqual(0f, voice.Source.spread, 0.01f, "point source: sharp left / right in a headset");

            // The bedroom eye behind the locked door and walls: muffled. Then in plain view: clear.
            var bedroom = eyes.First(v => v.name == "Eye_Bedroom");
            yield return new WaitForSeconds(0.4f);
            Assert.IsTrue(bedroom.Occluded, "behind walls");
            var brain = bedroom.GetComponent<GhostBrain>();
            brain.enabled = false; // hold it still for the check
            brain.Stop();
            Vector3 eyePos = brain.Perception.EyePosition;
            Vector3 spot = Vector3.zero;
            for (int i = 0; i < 16 && spot == Vector3.zero; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                if (!UnityEngine.AI.NavMesh.SamplePosition(brain.transform.position + dir * 3f, out var hit, 0.6f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                if (!Physics.Linecast(hit.position + Vector3.up * 2.3f, eyePos, GameLayers.SightBlockerMask, QueryTriggerInteraction.Ignore)) spot = hit.position;
            }
            Assert.AreNotEqual(Vector3.zero, spot, "an open spot next to the eye");
            Place(spot, brain.transform.position);
            yield return new WaitForSeconds(0.4f);
            Assert.IsFalse(bedroom.Occluded, "in plain view");
        }

        [UnityTest]
        public IEnumerator TheCeilingStopsYourHead()
        {
            yield return LoadMain();
            var ceilings = Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).Where(m => m.name == "Ceiling").ToArray();
            Assert.GreaterOrEqual(ceilings.Length, 2, "main map + Ritual Wing");
            Assert.IsTrue(ceilings.All(m => m.GetComponent<MeshCollider>() != null), "every ceiling is solid");

            // A jump from a table: the controller pushed straight up stops under the ceiling.
            var cc = Player.GetComponent<CharacterController>();
            Assert.IsTrue(Physics.Raycast(Player.transform.position + Vector3.up, Vector3.up, out var hit, 10f), "a ceiling above the Foyer");
            Assert.AreEqual("Ceiling", hit.collider.name);
            cc.Move(Vector3.up * 6f);
            Assert.LessOrEqual(cc.bounds.max.y, hit.point.y + 0.05f, "the head stays under the ceiling");
        }

        [UnityTest]
        public IEnumerator WatcherSensorSitsOnItsStatue()
        {
            yield return LoadMain();
            var g = Object.FindAnyObjectByType<Gargoyle>();
            var model = g.transform.Cast<Transform>().First(t => t.GetComponentInChildren<Renderer>() != null && t.GetComponent<Light>() == null);
            var rs = model.GetComponentsInChildren<Renderer>().Where(r => !(r is ParticleSystemRenderer)).ToArray();
            Bounds b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

            Assert.Less(Vector3.Angle(Flat(g.transform.forward), Flat(model.forward)), 2f, "it looks where the statue faces");
            var cap = g.GetComponent<CapsuleCollider>();
            Assert.Less(Flat(cap.bounds.center - b.center).magnitude, 0.2f, "the collider wraps the statue, not the floor beside it");
            Assert.Less(Flat(g.transform.position - b.center).magnitude, 0.2f, "the sweep turns the statue on the spot");
        }

        [UnityTest]
        public IEnumerator DifficultySharpensTheHouseAndHardcoreHasNoCheckpoints()
        {
            yield return LoadMain();
            var eye = Object.FindObjectsByType<KamikazeEye>(FindObjectsSortMode.None).First(e => e.name == "Eye_Kitchen");
            float lit = eye.GetComponent<GhostPerception>().litViewDistance;
            float steps = eye.GetComponent<SuspicionMeter>().footstepGain;
            Assert.AreEqual(180f, Object.FindAnyObjectByType<EffigyAwakener>(FindObjectsInactive.Include).wakeAfterSeconds, 0.01f, "Normal: minute 3");

            GameDifficulty.Current = Difficulty.Hardcore;
            yield return LoadMain();
            eye = Object.FindObjectsByType<KamikazeEye>(FindObjectsSortMode.None).First(e => e.name == "Eye_Kitchen");
            var p = GameDifficulty.For(Difficulty.Hardcore);
            Assert.AreEqual(lit * p.senseRange, eye.GetComponent<GhostPerception>().litViewDistance, 0.01f, "sees further");
            Assert.AreEqual(steps * p.suspicionGain, eye.GetComponent<SuspicionMeter>().footstepGain, 0.01f, "hears steps sooner");
            Assert.AreEqual(p.eyeDamage, eye.damageFraction, 0.001f);
            var awakener = Object.FindAnyObjectByType<EffigyAwakener>(FindObjectsInactive.Include);
            Assert.AreEqual(60f, awakener.wakeAfterSeconds, 0.01f, "Hardcore: minute 1");
            Assert.AreEqual(p.collapseSeconds, Object.FindAnyObjectByType<CollapsePhase>(FindObjectsInactive.Include).timeLimit, 0.01f);

            Checkpoint.Clear();
            awakener.WakeNow();
            yield return null;
            Assert.IsFalse(Checkpoint.Has, "no checkpoint when the Effigy wakes on Hardcore");
        }

        [UnityTest]
        public IEnumerator TheCollapseCanBeOutrunOnEveryDifficulty()
        {
            yield return LoadMain();
            var circle = Object.FindAnyObjectByType<Ashcombe.Puzzles.SigilCircle>(FindObjectsInactive.Include).transform.position;
            var doors = Object.FindObjectsByType<TransitionDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var wingDoor = doors.OrderBy(d => Vector3.Distance(d.transform.position, circle)).First();
            var front = Object.FindAnyObjectByType<ExitDoor>(FindObjectsInactive.Include).transform.position;
            float total = PathLength(circle, wingDoor.transform.position) + PathLength(wingDoor.destination.position, front);
            Debug.Log($"[Ashcombe] Collapse run: {total:0} m");
            foreach (Difficulty d in System.Enum.GetValues(typeof(Difficulty)))
            {
                float needed = total / GameDifficulty.For(d).collapseSeconds;
                Assert.Less(needed, Player.walk.speed * 0.9f, $"{d}: {total:0} m in {GameDifficulty.For(d).collapseSeconds:0} s needs {needed:0.0} m/s (walking is {Player.walk.speed})");
            }
        }

        static float PathLength(Vector3 from, Vector3 to)
        {
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(from, out var a, 3f, UnityEngine.AI.NavMesh.AllAreas), $"NavMesh near {from}");
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(to, out var b, 3f, UnityEngine.AI.NavMesh.AllAreas), $"NavMesh near {to}");
            var path = new UnityEngine.AI.NavMeshPath();
            UnityEngine.AI.NavMesh.CalculatePath(a.position, b.position, UnityEngine.AI.NavMesh.AllAreas, path);
            Assert.AreEqual(UnityEngine.AI.NavMeshPathStatus.PathComplete, path.status, $"path {from} -> {to}");
            float len = 0f;
            for (int i = 1; i < path.corners.Length; i++) len += Vector3.Distance(path.corners[i - 1], path.corners[i]);
            return len;
        }

        [UnityTest]
        public IEnumerator KeyIsHeldDroppedTakenAgainAndUsedUp()
        {
            yield return LoadMain();
            var inventory = PlayerInventory.Of(Player.gameObject);
            var key = Object.FindAnyObjectByType<Ashcombe.Puzzles.MusicBox>().key;
            key.gameObject.SetActive(true);
            key.Interact(Player.gameObject);
            yield return null;
            Assert.AreSame(key, inventory.InHand, "in the hand");
            Assert.IsTrue(key.transform.IsChildOf(Player.transform), "carried by the player");
            Assert.IsTrue(key.GetComponentsInChildren<Renderer>().Any(r => r.enabled), "drawn in the hand");
            Assert.IsTrue(key.GetComponentsInChildren<Collider>(true).All(c => !c.enabled), "can't be aimed at while held");
            Assert.IsTrue(UiEl("hot-Key").ClassListContains("held"), "the hotbar shows it in hand [1]");
            Assert.IsFalse(UiEl("hot-Key").ClassListContains("empty"));
            StringAssert.Contains(key.displayName, Ui("hold-drop").text, "[Q] drop hint");

            // [Q] with an empty hand drops the key; it can be taken again.
            Assert.IsTrue(inventory.DropInHand());
            yield return null;
            Assert.IsNull(inventory.InHand);
            Assert.IsFalse(inventory.HasKey(key.keyId));
            Assert.IsFalse(key.transform.IsChildOf(Player.transform), "on the floor");
            Assert.Less(Vector3.Distance(key.transform.position, Player.transform.position), 2.5f, "in front of the player");
            Assert.IsFalse(GameState.Instance.IsCollected(key.CollectId), "not counted as taken any more");
            Assert.IsTrue(UiEl("hot-Key").ClassListContains("empty"), "key slot empty");
            Assert.IsTrue(key.CanInteract(Player.gameObject));
            key.Interact(Player.gameObject);
            Assert.IsTrue(inventory.HasKey(key.keyId), "taken again");

            // The bedroom door takes it.
            var door = Object.FindObjectsByType<DoorwayMarker>(FindObjectsSortMode.None).First(m => m.keyId == "BedroomKey").GetComponentInChildren<Door>(true);
            Assert.AreEqual("Unlock", door.Prompt);
            door.Interact(Player.gameObject);
            yield return null;
            Assert.IsFalse(door.locked);
            Assert.IsFalse(key.gameObject.activeSelf, "the key is gone");
            Assert.IsFalse(inventory.HasKey(key.keyId));
            Assert.AreEqual(0, inventory.HeldKeys.Count);
            Assert.IsTrue(UiEl("hot-Key").ClassListContains("empty"));
        }

        [UnityTest]
        public IEnumerator HeldKeyComesBackInTheHandAfterACheckpoint()
        {
            yield return LoadMain();
            var key = Object.FindAnyObjectByType<Ashcombe.Puzzles.MusicBox>().key;
            key.gameObject.SetActive(true);
            key.Interact(Player.gameObject);
            Object.FindAnyObjectByType<EffigyAwakener>().WakeNow();
            Assert.IsTrue(Checkpoint.Has);
            Checkpoint.Retry();
            yield return new WaitForSeconds(1f);
            var inventory = PlayerInventory.Of(Player.gameObject);
            Assert.IsTrue(inventory.HasKey("BedroomKey"));
            Assert.IsNotNull(inventory.InHand, "in the hand again");
            Assert.IsTrue(inventory.InHand.transform.IsChildOf(Player.transform));
            Assert.IsFalse(UiEl("hot-Key").ClassListContains("empty"), "and on the HUD");
        }

        [UnityTest]
        public IEnumerator SideboardDrawersHideTheirContentsUntilOpened()
        {
            yield return LoadMain();
            var drawers = Object.FindObjectsByType<Drawer>(FindObjectsSortMode.None).OrderByDescending(d => d.transform.GetChild(0).position.y).ToArray();
            Assert.AreEqual(3, drawers.Length, "three drawers");
            var sideboard = drawers[0].transform.parent;
            var interactor = Player.GetComponent<PlayerInteractor>();
            var note = drawers[0].GetComponentInChildren<JournalPickup>(true);
            var key = drawers[1].GetComponentInChildren<KeyItem>(true);
            Assert.AreEqual(2, note.noteIndex, "Note 3 (the servants' ledger) is in the top drawer");
            Assert.AreEqual("StorageKey", key.keyId, "the storage key in the middle one");
            Assert.IsNotNull(drawers[2].GetComponentInChildren<Throwable>(true), "a bottle in the bottom one");

            IEnumerator Aim(Vector3 at)
            {
                Vector3 from = sideboard.position + sideboard.forward * 1.9f;
                Place(from, at);
                yield return null;
                Vector3 eye = Player.EyePosition;
                Player.SetPitch(-Mathf.Atan2(at.y - eye.y, new Vector2(at.x - eye.x, at.z - eye.z).magnitude) * Mathf.Rad2Deg);
                yield return null;
                yield return null;
            }

            // Shut: aiming at the cabinet (top, each drawer, where the note lies) only ever offers a drawer.
            foreach (var p in new[] { note.transform.position, key.transform.position, sideboard.position + Vector3.up * 1.3f })
            {
                yield return Aim(p);
                Assert.IsFalse(interactor.Current is JournalPickup || interactor.Current is KeyItem, $"nothing inside can be taken while shut (aimed at {p}: {(interactor.Current as Component)?.name}, hit {DebugHit()})");
            }
            yield return Aim(drawers[0].GetComponent<BoxCollider>().bounds.center); // its front
            Assert.AreSame(drawers[0], interactor.Current, "the top drawer is what the aim finds");

            int heard = 0;
            System.Action<NoiseEvent> count = e => { if (e.Source == drawers[0].gameObject) heard++; };
            NoiseSystem.OnNoise += count;
            drawers[0].Interact(Player.gameObject);
            NoiseSystem.OnNoise -= count;
            Assert.AreEqual(1, heard, "a drawer makes a little noise");
            Assert.IsTrue(drawers[0].IsDisturbed, "an open drawer is a disturbance (Rule 4)");
            yield return new WaitForSeconds(1f);
            yield return Aim(note.transform.position);
            Assert.AreSame(note, interactor.Current, "open: the note can be taken");
            drawers[0].Restore();
            yield return new WaitForSeconds(1f);
            Assert.IsFalse(drawers[0].IsOpen, "a servant pushes it shut again");
        }

        [UnityTest]
        public IEnumerator StorageIsLockedAndItsKeyIsInTheSideboard()
        {
            yield return LoadMain();
            var marker = Object.FindObjectsByType<DoorwayMarker>(FindObjectsSortMode.None).First(m => m.keyId == "StorageKey");
            var door = marker.GetComponentInChildren<Door>(true);
            Assert.IsTrue(door.locked);
            Assert.AreEqual("StorageKey", door.requiredKey);
            Assert.AreEqual("Locked", door.Prompt);
            var key = Object.FindObjectsByType<KeyItem>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single(k => k.keyId == "StorageKey");
            Assert.IsNotNull(key.GetComponentInParent<Drawer>(), "kept in the sideboard");
            Assert.IsNotNull(key.icon, "HUD icon");

            // The storage's candle is one the mirror needs: the storage is on the main path.
            var floor = new Bounds(new Vector3(-10.8f, 0f, -38.5f), new Vector3(11.4f, 4f, 8.7f));
            var cipher = Object.FindAnyObjectByType<Ashcombe.Puzzles.CandleCipher>();
            Assert.IsTrue(cipher.Required.Any(c => floor.Contains(new Vector3(c.transform.position.x, 0f, c.transform.position.z))), "a required candle in the storage");

            // Nobody patrols a locked room.
            foreach (var g in Object.FindObjectsByType<GhostBrain>(FindObjectsSortMode.None))
            {
                Assert.IsFalse(floor.Contains(new Vector3(g.transform.position.x, 0f, g.transform.position.z)), g.name + " starts outside the storage");
                if (g.route == null) continue;
                for (int i = 0; i < g.route.Count; i++)
                {
                    var p = g.route.GetPosition(i);
                    Assert.IsFalse(floor.Contains(new Vector3(p.x, 0f, p.z)), $"{g.name} route stop {i} outside the storage");
                }
            }

            // Locked, the storage can't be walked into; with the key it opens.
            yield return new WaitForSeconds(0.5f); // the door's carve
            UnityEngine.AI.NavMesh.SamplePosition(new Vector3(-10.5f, 0f, -31f), out var corridor, 3f, UnityEngine.AI.NavMesh.AllAreas);
            UnityEngine.AI.NavMesh.SamplePosition(new Vector3(-12f, 0f, -38.5f), out var inside, 3f, UnityEngine.AI.NavMesh.AllAreas);
            var path = new UnityEngine.AI.NavMeshPath();
            UnityEngine.AI.NavMesh.CalculatePath(corridor.position, inside.position, UnityEngine.AI.NavMesh.AllAreas, path);
            Assert.AreNotEqual(UnityEngine.AI.NavMeshPathStatus.PathComplete, path.status, "ghosts can't path into the locked storage");
            key.gameObject.SetActive(true);
            key.Interact(Player.gameObject);
            door.Interact(Player.gameObject);
            Assert.IsFalse(door.locked);
            yield return new WaitForSeconds(0.5f);
            UnityEngine.AI.NavMesh.CalculatePath(corridor.position, inside.position, UnityEngine.AI.NavMesh.AllAreas, path);
            Assert.AreEqual(UnityEngine.AI.NavMeshPathStatus.PathComplete, path.status, "open once unlocked");
        }

        [UnityTest]
        public IEnumerator ALitFlashlightShowsTheEffigysFaceInTheJumpscare([Values(true, false)] bool lit)
        {
            yield return LoadMain();
            Find<FlashlightPickup>().Interact(Player.gameObject);
            var flashlight = PlayerFlashlight.Of(Player.gameObject);
            flashlight.SetOn(lit);
            yield return null;
            var model = Player.GetComponentsInChildren<Transform>(true).First(t => t.name == "FlashlightHoldPoint").GetChild(0).gameObject;
            Vector3 hold = model.transform.parent.localPosition;

            var awakener = Object.FindAnyObjectByType<EffigyAwakener>();
            awakener.WakeNow();
            var effigy = awakener.effigy;
            effigy.HoldUntil = 0f;
            yield return null;
            effigy.Agent.Warp(Player.transform.position + Player.transform.forward * 2f);
            yield return null;
            float charge = flashlight.Charge;
            GameEvents.RaisePlayerCaught(effigy);
            yield return new WaitForSeconds(0.35f);
            yield return null; // not WaitForEndOfFrame: it never fires in batch mode
            var head = effigy.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Character1_Head")
                ?? effigy.GetComponentsInChildren<Transform>().First(t => t.name.EndsWith("_Head"));

            if (lit)
            {
                Assert.IsTrue(flashlight.Beam.enabled, "the lit flashlight stays on");
                Assert.Less(Vector3.Angle(flashlight.Beam.transform.forward, head.position - flashlight.Beam.transform.position), 2f, "steady on its face");
                Assert.Less(flashlight.Beam.intensity, flashlight.intensity, "dimmer up close, so the face is not blown out");
                Assert.IsTrue(model.activeInHierarchy, "still in the hand");
                Assert.AreNotEqual(hold, model.transform.parent.localPosition, "trembling");
                Assert.AreEqual(charge, flashlight.Charge, 1e-5f, "no drain during the scare");
            }
            else
            {
                Assert.IsFalse(flashlight.Beam.enabled, "off stays off: a dark scare");
                Assert.IsFalse(flashlight.Scaring);
            }

            var handler = Player.GetComponent<PlayerCaughtHandler>();
            yield return new WaitForSeconds(handler.scareSeconds + handler.freezeSeconds);
            Assert.IsFalse(flashlight.Beam.enabled, "the light goes with the cut to black");
            Assert.IsFalse(flashlight.Scaring);
        }

        [UnityTest]
        public IEnumerator CaughtByTheEffigyIsAJumpscare()
        {
            yield return LoadMain();
            var awakener = Object.FindAnyObjectByType<EffigyAwakener>();
            awakener.WakeNow();
            var effigy = awakener.effigy;
            effigy.HoldUntil = 0f;
            yield return null;
            effigy.Agent.Warp(Player.transform.position + Player.transform.forward * 2f);
            yield return null;
            var cam = Player.GetComponentInChildren<Camera>();
            float fov = cam.fieldOfView;
            var handler = Player.GetComponent<PlayerCaughtHandler>();

            GameEvents.RaisePlayerCaught(effigy);
            Assert.IsTrue(handler.Scaring, "the Effigy's catch is a jumpscare");
            yield return new WaitForSeconds(0.35f);
            var head = effigy.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Character1_Head")
                ?? effigy.GetComponentsInChildren<Transform>().First(t => t.name.EndsWith("_Head"));
            Assert.Less(Vector3.Distance(cam.transform.position, head.position), 1.4f, "its face fills the view");
            Assert.Less(Vector3.Angle(cam.transform.forward, head.position - cam.transform.position), 6f, "the view snaps straight to its face");
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(0f, cam.transform.eulerAngles.z)), 5f, "camera roll stays upright during the roar");
            Assert.Less(cam.fieldOfView, fov - 5f, "the view squeezes in");

            // Wait for FNAF lunge + peak freeze-frame to finish -> hard cut directly to black.
            yield return new WaitForSecondsRealtime(Mathf.Max(0.1f, handler.scareSeconds - 0.35f) + handler.freezeSeconds + 0.08f);
            Assert.IsFalse(handler.Scaring);
            Assert.AreEqual(1f, ScreenFader.Alpha, 0.01f, "hard cut to black");
            Assert.AreEqual(fov, cam.fieldOfView, 0.5f, "view FOV restored behind the black");
            var effAnim = effigy.GetComponentInChildren<Animator>();
            if (effAnim != null) Assert.Greater(effAnim.speed, 0.5f, "Effigy animator speed restored after freeze");

            yield return new WaitForSecondsRealtime(handler.blackoutSeconds + 0.15f);
            Assert.AreEqual(0f, ScreenFader.Alpha, 0.01f);
            Assert.AreEqual(DisplayStyle.Flex, UiEl("game-over").resolvedStyle.display, "then the game over screen");
            Assert.IsTrue(UnityEngine.Cursor.visible, "cursor freed for Retry/Menu");
            Assert.AreEqual(CursorLockMode.None, UnityEngine.Cursor.lockState, "cursor unlocked for Retry/Menu");
        }

        [UnityTest]
        public IEnumerator AVolacKillIsNotAJumpscare()
        {
            yield return LoadMain();
            var eye = Object.FindObjectsByType<KamikazeEye>(FindObjectsSortMode.None).First();
            Health.Kill(eye, "The eye burst in your face.");
            yield return null;
            Assert.IsFalse(Player.GetComponent<PlayerCaughtHandler>().Scaring, "only the Effigy jumpscares (owner)");
        }

        [UnityTest]
        public IEnumerator TheViewBreathesWhenStill()
        {
            yield return LoadMain();
            var pivot = Player.cameraPivot;
            var cam = pivot.GetComponentInChildren<Camera>();
            float fov = cam.fieldOfView;
            float lo = float.MaxValue, hi = float.MinValue;
            for (float t = 0f; t < 2.5f; t += Time.deltaTime)
            {
                lo = Mathf.Min(lo, pivot.localPosition.y);
                hi = Mathf.Max(hi, pivot.localPosition.y);
                yield return null;
            }
            Assert.Greater(hi - lo, 0.004f, "a slow breath moves the view");
            Assert.Less(hi - lo, 0.05f, "but only a little");
            Assert.AreEqual(fov, cam.fieldOfView, 0.2f, "no sprint widening while standing");
        }

        [UnityTest]
        public IEnumerator StaminaComesBackInTheWardrobe()
        {
            yield return LoadMain();
            var spot = Object.FindObjectsByType<HidingSpot>(FindObjectsSortMode.None).First();
            Place(spot.ExitPose.position, spot.transform.position);
            yield return null;
            typeof(PlayerController).GetProperty("Stamina").SetValue(Player, 5f);
            spot.Interact(Player.gameObject);
            yield return null;
            Assert.IsTrue(Player.IsHidden);
            yield return new WaitForSeconds(Player.staminaRegenDelay + 1.5f);
            Assert.Greater(Player.Stamina, 25f, "catching your breath while hidden");
        }

        [UnityTest]
        public IEnumerator PagesHaveNoGlintAndNothingShinesOutOfTheSideboard()
        {
            yield return LoadMain();
            foreach (var p in Object.FindObjectsByType<JournalPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Assert.IsEmpty(p.GetComponentsInChildren<Light>(true), p.name + ": no glint (owner: the flashlight finds them)");
            foreach (var d in Object.FindObjectsByType<Drawer>(FindObjectsSortMode.None))
                Assert.IsTrue(d.GetComponentsInChildren<Light>(true).All(l => !l.enabled), "no light leaks out of the shut sideboard");
        }

        static T Find<T>() where T : Object => Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);

        [UnityTest]
        public IEnumerator CrouchingBehindACrateHidesYouFromTheWatcher()
        {
            yield return LoadMain();
            var g = Object.FindAnyObjectByType<Gargoyle>();
            g.enabled = false; // no sweep, no scream: just its eyes
            var per = g.GetComponent<GhostPerception>();
            Vector3 fwd = Vector3.ProjectOnPlane(g.transform.forward, Vector3.up).normalized;
            Vector3 at = g.transform.position + fwd * 4f;
            float floor = Physics.Raycast(at + Vector3.up * 2f, Vector3.down, out var hit, 4f, GameLayers.SolidMask, QueryTriggerInteraction.Ignore) ? hit.point.y : at.y;
            at.y = floor + 0.05f;
            // A crate as tall as the corridor ones (1.33 m), right in front of the player.
            var crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crate.transform.localScale = new Vector3(1.4f, 1.33f, 1f);
            crate.transform.SetPositionAndRotation(new Vector3(at.x, floor + 0.665f, at.z) - fwd * 1f, Quaternion.LookRotation(fwd));
            Place(at, g.transform.position);

            var crouch = typeof(PlayerController).GetField("m_CrouchToggled", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            crouch.SetValue(Player, true);
            yield return new WaitForSeconds(0.8f);
            Assert.IsTrue(Player.IsCrouching);
            Assert.Greater(Player.EyePosition.y, floor + 1.33f, "the head is over the crate...");
            Assert.IsFalse(per.CanSeePlayer, "...but crouched behind it you are hidden");

            crouch.SetValue(Player, false);
            yield return new WaitForSeconds(0.8f);
            Assert.IsTrue(per.CanSeePlayer, "standing up, it sees you over the crate");
        }

        [UnityTest]
        public IEnumerator TheFlashlightLightsYouUpAndDrains()
        {
            yield return LoadMain();
            var light = PlayerFlashlight.Of(Player.gameObject);
            var inv = PlayerInventory.Of(Player.gameObject);
            Assert.IsFalse(light.Owned);
            var pickup = Find<FlashlightPickup>();
            Assert.IsNotNull(pickup, "on the Foyer mantel");
            pickup.Interact(Player.gameObject);
            yield return null;
            Assert.IsTrue(light.Owned);
            Assert.AreEqual(0.8f, light.Charge, 0.01f, "80% to start (owner)");
            Assert.AreEqual(Hand.Light, inv.Active, "held at once (the hand was empty)");
            light.SetOn(true);
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(light.Beam.enabled);
            Assert.AreEqual(1f, Player.GetComponent<PlayerLightSensor>().LightLevel, 0.01f, "a lit flashlight gives you away (Rule 2)");
            float before = light.Charge;
            yield return new WaitForSeconds(1f);
            Assert.Less(light.Charge, before, "drains while on");
            inv.Select(Hand.Light); // put away
            yield return null;
            Assert.IsFalse(light.IsOn, "only works in the hand");
            float off = light.Charge;
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(off, light.Charge, 0.0001f, "no drain while off");
            Assert.AreEqual(DisplayStyle.Flex, UiEl("light-row").resolvedStyle.display, "battery bar above the health bar");
        }

        [UnityTest]
        public IEnumerator BatteriesWaitInTheBagAndFillTheFlashlight()
        {
            yield return LoadMain();
            var inv = PlayerInventory.Of(Player.gameObject);
            var batteries = Object.FindObjectsByType<BatteryItem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Assert.AreEqual(2, batteries.Length, "two in the house (owner)");
            Assert.IsNotNull(batteries.First(b => b.batteryId == "Battery1").GetComponentInParent<Drawer>(true), "one in the sideboard");
            var battery = batteries.First(b => b.batteryId == "Battery2");
            battery.Interact(Player.gameObject);
            Assert.Contains(battery, inv.Bag.ToList(), "into the bag");
            Assert.IsFalse(inv.UseBattery(battery), "nothing to put it in yet");
            Find<FlashlightPickup>().Interact(Player.gameObject);
            var light = PlayerFlashlight.Of(Player.gameObject);
            light.SetCharge(0.2f);
            inv.UseFromBag(battery);
            Assert.AreEqual(1f, light.Charge, 0.001f, "full again");
            Assert.IsFalse(inv.Bag.Contains(battery), "used up");
            yield return null;
        }

        [UnityTest]
        public IEnumerator TheBagHoldsFour()
        {
            yield return LoadMain();
            var inv = PlayerInventory.Of(Player.gameObject);
            var template = Find<BatteryItem>();
            for (int i = 0; i < PlayerInventory.BagSize; i++)
            {
                var b = Object.Instantiate(template.gameObject).GetComponent<BatteryItem>();
                b.batteryId = "Test" + i;
                b.gameObject.SetActive(true);
                b.Interact(Player.gameObject);
            }
            Assert.IsTrue(inv.BagFull);
            var fifth = Object.Instantiate(template.gameObject).GetComponent<BatteryItem>();
            fifth.batteryId = "Test5";
            fifth.gameObject.SetActive(true);
            fifth.Interact(Player.gameObject);
            Assert.IsFalse(inv.Bag.Contains(fifth), "no room");
            Assert.IsTrue(fifth.gameObject.activeSelf, "left where it was");
            yield return null;
        }

        [UnityTest]
        public IEnumerator ADoorNeedsItsKeyInTheSlotAndInTheHand()
        {
            yield return LoadMain();
            var inv = PlayerInventory.Of(Player.gameObject);
            var keys = Object.FindObjectsByType<KeyItem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var storageKey = keys.First(k => k.keyId == "StorageKey");
            var bedroomKey = keys.First(k => k.keyId == "BedroomKey");
            storageKey.gameObject.SetActive(true);
            bedroomKey.gameObject.SetActive(true);
            storageKey.Interact(Player.gameObject);
            bedroomKey.Interact(Player.gameObject);
            Assert.AreSame(storageKey, inv.KeySlot, "the first key takes the key slot");
            Assert.Contains(bedroomKey, inv.Bag.ToList(), "the second waits in the bag");

            var door = Object.FindObjectsByType<DoorwayMarker>(FindObjectsSortMode.None).First(m => m.keyId == "BedroomKey").GetComponentInChildren<Door>(true);
            StringAssert.StartsWith("Locked — put the bedroom key in the key slot", door.Prompt);
            door.Interact(Player.gameObject);
            Assert.IsTrue(door.locked, "the key in the bag does not open it");

            inv.EquipKey(bedroomKey); // right-click in the inventory
            Assert.AreSame(bedroomKey, inv.KeySlot);
            Assert.Contains(storageKey, inv.Bag.ToList(), "swapped into the bag");
            if (inv.Active == Hand.Key) inv.Select(Hand.Key); // put it away
            StringAssert.StartsWith("Locked — hold the bedroom key", door.Prompt);
            door.Interact(Player.gameObject);
            Assert.IsTrue(door.locked, "in the slot but not in the hand");
            inv.Select(Hand.Key);
            Assert.AreEqual("Unlock", door.Prompt);
            door.Interact(Player.gameObject);
            Assert.IsFalse(door.locked);
            Assert.IsNull(inv.KeySlot, "the lock kept it");
            yield return null;
        }

        [UnityTest]
        public IEnumerator OneThingInTheHandAtATime()
        {
            yield return LoadMain();
            var inv = PlayerInventory.Of(Player.gameObject);
            var bottles = Object.FindObjectsByType<Throwable>(FindObjectsSortMode.None).Where(t => t.GetComponentInParent<Drawer>() == null).Take(2).ToArray();
            bottles[0].Interact(Player.gameObject);
            Assert.AreEqual(Hand.Throw, inv.Active);
            bottles[1].Interact(Player.gameObject);
            Assert.AreSame(bottles[0], Player.GetComponent<PlayerThrower>().Held, "only one bottle (owner)");
            Assert.IsFalse(bottles[1].IsHeld);

            Find<FlashlightPickup>().Interact(Player.gameObject);
            Assert.AreEqual(Hand.Throw, inv.Active, "the hand was busy: the flashlight waits in its slot");
            inv.Select(Hand.Light);
            yield return null;
            Assert.IsTrue(bottles[0].GetComponentsInChildren<Renderer>().All(r => !r.enabled), "the bottle is put away while the flashlight is out");
            inv.Select(Hand.Throw);
            yield return null;
            Assert.IsTrue(bottles[0].GetComponentsInChildren<Renderer>().Any(r => r.enabled), "and back");
        }

        [UnityTest]
        public IEnumerator AVolacFacingTheBeamComesToLook()
        {
            yield return LoadMain();
            var eye = Object.FindObjectsByType<KamikazeEye>(FindObjectsSortMode.None).First(e => e.name == "Eye_Kitchen");
            var brain = eye.GetComponent<GhostBrain>();
            Find<FlashlightPickup>().Interact(Player.gameObject);
            var light = PlayerFlashlight.Of(Player.gameObject);

            // Somewhere open in the dining room: the eye 9 m off, turned toward the player.
            Vector3 eyeAt = new Vector3(14f, 0f, -6f);
            UnityEngine.AI.NavMesh.SamplePosition(eyeAt, out var hit, 3f, UnityEngine.AI.NavMesh.AllAreas);
            brain.Agent.Warp(hit.position);
            Vector3 playerAt = hit.position + Vector3.right * 9f;
            UnityEngine.AI.NavMesh.SamplePosition(playerAt, out var ph, 3f, UnityEngine.AI.NavMesh.AllAreas);
            Place(ph.position, hit.position);
            brain.HoldUntil = Time.time + 30f; // keep it in place
            brain.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(ph.position - hit.position, Vector3.up));
            yield return null;
            Vector3 eyePos = brain.Perception.EyePosition;
            Player.SetPitch(-Mathf.Atan2(eyePos.y - Player.EyePosition.y, Vector3.Distance(new Vector3(eyePos.x, 0, eyePos.z), new Vector3(Player.EyePosition.x, 0, Player.EyePosition.z))) * Mathf.Rad2Deg);
            light.SetOn(true);
            yield return new WaitForSeconds(0.6f);
            Assert.Greater(eye.NoticedLightAt, Time.time - 0.5f, "the beam on its pupil catches it");
            Assert.Greater(brain.Suspicion.Value, 15f);

            // Turned away: the beam on its back does nothing.
            brain.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(hit.position - ph.position, Vector3.up));
            yield return new WaitForSeconds(0.3f);
            float since = eye.NoticedLightAt;
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(since, eye.NoticedLightAt, 0.001f, "not from behind");
        }

        [UnityTest]
        public IEnumerator TheHouseGoesDarkWhenTheEffigyWakes()
        {
            yield return LoadMain();
            var lamps = HouseBlackout.HouseLamps();
            Assert.Greater(lamps.Count, 10, "the house's lamps");
            var candle = Object.FindObjectsByType<CandleLight>(FindObjectsSortMode.None).First();
            Assert.IsFalse(lamps.Any(l => l.GetComponentInParent<CandleLight>() != null), "candles are not lamps");
            var exit = Find<ExitDoor>().GetComponentInChildren<Light>(true);
            Assert.IsFalse(lamps.Contains(exit), "the front door's lamp stays lit (owner)");
            var before = lamps.ToDictionary(l => l, l => l.intensity);
            float exitBefore = exit.intensity;
            Find<EffigyAwakener>().WakeNow();
            yield return new WaitForSeconds(HouseBlackout.FadeSeconds + 0.5f);
            float worst = 0f;
            for (int f = 0; f < 10; f++)
            {
                foreach (var l in lamps) if (l != null && before[l] > 0.01f) worst = Mathf.Max(worst, l.intensity / Mathf.Max(before[l], 0.01f));
                yield return null;
            }
            Assert.Less(worst, 0.12f, "down to a few percent");
            Assert.AreEqual(exitBefore, exit.intensity, 0.001f);
        }

        [UnityTest]
        public IEnumerator FindEleanorUntilYouTouchHer()
        {
            yield return LoadMain();
            yield return null;
            StringAssert.Contains(StoryText.ObjectiveFindEleanor, Ui("objective").text);
            var spirit = Find<HealingSpirit>();
            spirit.gameObject.SetActive(true);
            spirit.transform.position = Player.transform.position;
            yield return null;
            yield return null;
            Assert.IsTrue(GameState.Instance.IsCollected(StoryText.FoundEleanorId), "touching her counts, even at full health");
            StringAssert.DoesNotContain(StoryText.ObjectiveFindEleanor, Ui("objective").text);
        }

        [UnityTest]
        public IEnumerator AtFullHealthEleanorStaysAndSaysSo()
        {
            yield return LoadMain();
            var spirit = Find<HealingSpirit>();
            spirit.gameObject.SetActive(true);
            var toasts = new System.Collections.Generic.List<string>();
            System.Action<string> grab = toasts.Add;
            GameState.Toast += grab;
            try
            {
                int Unhurt() => toasts.Count(t => t.Contains(spirit.fullHealthLine));
                spirit.transform.position = Player.transform.position;
                for (int i = 0; i < 10; i++) yield return null;
                Assert.IsTrue(spirit.gameObject.activeSelf, "unhurt: she stays");
                Assert.AreEqual(1f, Health.Normalized, 0.001f);
                Assert.AreEqual(1, Unhurt(), "one note for the whole stay, not one per frame");
                Assert.AreEqual(spirit.fullHealthLine, toasts.First(t => t.Contains(spirit.fullHealthLine)), "clean full-health toast without old first-touch hint");
                Assert.IsTrue(Ashcombe.UI.EleanorReunionScreen.IsOpen, "first touch opens the Eleanor reunion dialogue");
                Object.FindAnyObjectByType<Ashcombe.UI.EleanorReunionScreen>().Skip();
                yield return new WaitForSecondsRealtime(0.45f);
                Assert.IsFalse(Ashcombe.UI.EleanorReunionScreen.IsOpen);

                spirit.transform.position = Player.transform.position + Vector3.right * 10f; // walk away...
                yield return null;
                spirit.transform.position = Player.transform.position; // ...and back
                yield return null;
                yield return null;
                Assert.AreEqual(2, Unhurt(), "says it again on the next approach");
                Assert.IsFalse(Ashcombe.UI.EleanorReunionScreen.IsOpen, "reunion plays only on the first touch");
                Assert.AreEqual(spirit.fullHealthLine, toasts.Last(t => t.Contains(spirit.fullHealthLine)), "without the introduction this time");

                Health.DamageFraction(0.3f, spirit);
                spirit.transform.position = Player.transform.position + Vector3.right * 10f;
                yield return null;
                spirit.transform.position = Player.transform.position;
                yield return null;
                yield return null;
                Assert.IsFalse(spirit.gameObject.activeSelf, "hurt: she heals you and fades");
                Assert.AreEqual(1f, Health.Normalized, 0.001f);
                Assert.AreEqual(2, Unhurt());
            }
            finally
            {
                GameState.Toast -= grab;
            }
        }

        [UnityTest]
        public IEnumerator HealingShowsAGreenPlusAndOnlyAVolacFlashesRed()
        {
            yield return LoadMain();
            var eye = Object.FindObjectsByType<KamikazeEye>(FindObjectsSortMode.None).First();
            Health.DamageFraction(0.4f, eye);
            yield return null;
            Assert.Greater(UiEl("damage-flash").resolvedStyle.opacity, 0.5f, "a Volac's burst: red edges");
            Health.HealFraction(0.35f, Find<HealingSpirit>());
            yield return null;
            Assert.AreEqual("+35", Ui("heal-pop").text);
            Assert.Greater(UiEl("heal-pop").resolvedStyle.opacity, 0.5f);

            yield return LoadMain();
            Health.Kill(Find<EffigyAwakener>().effigy, "test");
            yield return null;
            Assert.Less(UiEl("damage-flash").resolvedStyle.opacity, 0.05f, "no red over the Effigy's jumpscare");
        }

        [UnityTest]
        public IEnumerator AfterTheBookACheckpointStartsAtTheRitualWingDoor()
        {
            yield return LoadMain();
            var book = Find<Ashcombe.Puzzles.LiberPickup>();
            book.Interact(Player.gameObject);
            if (CutsceneDirector.IsPlaying && CutsceneDirector.Instance != null)
            {
                CutsceneDirector.Instance.SkipCurrent();
                for (int i = 0; i < 40 && CutsceneDirector.IsPlaying; i++) yield return null;
            }
            Assert.IsTrue(Checkpoint.Has);
            Checkpoint.Retry();
            yield return new WaitForSeconds(1f);
            var spot = Checkpoint.BookRespawn();
            Assert.IsNotNull(spot);
            Assert.Less(Vector3.Distance(Player.transform.position, spot.position), 1.5f, "back at the Ritual Wing door, not the Foyer");
        }

        [UnityTest]
        public IEnumerator InventoryOpensWithRAndTheHouseKeepsMoving()
        {
            yield return LoadMain();
            var screen = Object.FindAnyObjectByType<Ashcombe.UI.InventoryScreen>();
            Assert.IsNotNull(screen);
            screen.Open();
            yield return null;
            Assert.IsTrue(Ashcombe.UI.InventoryScreen.IsOpen);
            Assert.AreEqual(1f, Time.timeScale, "not paused (owner)");
            Assert.IsTrue(Player.InputLocked, "the player stands still");
            Assert.AreEqual(3, UiEl("inv-hand").childCount);
            Assert.AreEqual(PlayerInventory.BagSize, UiEl("inv-bag").childCount);
            screen.Close();
            Assert.IsFalse(Player.InputLocked);
        }

        [UnityTest]
        public IEnumerator EleanorsCardGoesToTheBagAndTheJournal()
        {
            yield return LoadMain();
            var card = Find<LoreItem>();
            Assert.IsNotNull(card, "in the bathroom");
            card.gameObject.SetActive(true);
            card.Interact(Player.gameObject);
            yield return null;
            Assert.Contains((IBagItem)card, PlayerInventory.Of(Player.gameObject).Bag.ToList());
            Assert.IsTrue(Ashcombe.UI.JournalScreen.IsOpen, "it opens in the journal");
            Assert.AreEqual(StoryText.CardTitle, Ui("journal-title").text);
            Object.FindAnyObjectByType<Ashcombe.UI.JournalScreen>().Close();
        }

        [UnityTest]
        public IEnumerator ACheckpointKeepsTheFlashlightAndTheBag()
        {
            yield return LoadMain();
            Find<FlashlightPickup>().Interact(Player.gameObject);
            PlayerFlashlight.Of(Player.gameObject).SetCharge(0.42f);
            var battery = Object.FindObjectsByType<BatteryItem>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(b => b.batteryId == "Battery2");
            battery.Interact(Player.gameObject);
            Find<EffigyAwakener>().WakeNow();
            Assert.IsTrue(Checkpoint.Has);
            Checkpoint.Retry();
            yield return new WaitForSeconds(1f);
            var light = PlayerFlashlight.Of(Player.gameObject);
            Assert.IsTrue(light.Owned);
            Assert.AreEqual(0.42f, light.Charge, 0.02f);
            Assert.IsTrue(PlayerInventory.Of(Player.gameObject).Bag.Any(i => i.CollectId == "Battery:Battery2"), "the battery is still in the bag");
            Assert.IsTrue(HouseBlackout.Active, "and the house is still dark");
        }

        [UnityTest]
        public IEnumerator NoBoxColliderUnderAMirroredScale()
        {
            yield return LoadMain();
            var mirrored = Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None)
                .Where(b => b.enabled && (b.transform.lossyScale.x < 0f || b.transform.lossyScale.y < 0f || b.transform.lossyScale.z < 0f))
                .Select(b => b.name).ToArray();
            Assert.IsEmpty(mirrored, "\"BoxCollider does not support negative scale\": " + string.Join(", ", mirrored));
        }
    }
}
