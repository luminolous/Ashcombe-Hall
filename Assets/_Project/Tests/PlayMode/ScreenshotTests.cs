using System.Collections;
using System.IO;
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
    /// <summary>
    /// Visual check, run on purpose only: renders the menu and in-game screens (camera + UI) to PNGs in
    /// <c>$SHOT_DIR</c> (default: Temp/Shots). <c>-testFilter ScreenshotTests</c>.
    /// </summary>
    [Explicit]
    public class ScreenshotTests
    {
        static string Dir => System.Environment.GetEnvironmentVariable("SHOT_DIR") ?? "Temp/Shots";

        // Shots reach endings: the player's gallery (every difficulty) is put back afterwards.
        int[] m_Gallery;

        [SetUp]
        public void KeepGallery() => m_Gallery = EndingScreen.AllPrefKeys().Select(k => PlayerPrefs.GetInt(k, 0)).ToArray();

        [TearDown]
        public void RestoreGallery()
        {
            var keys = EndingScreen.AllPrefKeys();
            for (int i = 0; i < keys.Length; i++)
            {
                if (m_Gallery[i] == 1) PlayerPrefs.SetInt(keys[i], 1);
                else PlayerPrefs.DeleteKey(keys[i]);
            }
        }

        static IEnumerator Load(string path)
        {
            Time.timeScale = 1f;
            Checkpoint.Clear();
#if UNITY_EDITOR
            var op = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            while (!op.isDone) yield return null;
#endif
            for (int i = 0; i < 5; i++) yield return null;
        }

        /// <summary>Camera image with the UI (rendered to its own transparent texture) laid over it.</summary>
        static IEnumerator Shot(string name)
        {
            const int w = 1920, h = 1080;
            var cam = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).FirstOrDefault(c => c.isActiveAndEnabled && c.targetTexture == null);
            var camRt = new RenderTexture(w, h, 24);
            var uiRt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var docs = Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None);
            var original = docs.Select(d => d.panelSettings).ToArray();
            foreach (var d in docs)
            {
                var ps = Object.Instantiate(d.panelSettings);
                ps.targetTexture = uiRt;
                ps.clearColor = true;
                ps.colorClearValue = Color.clear;
                d.panelSettings = ps;
            }
            for (int i = 0; i < 6; i++) yield return null; // (no WaitForEndOfFrame: it never fires in batch mode)

            var result = new Texture2D(w, h, TextureFormat.RGB24, false);
            if (cam != null)
            {
                cam.targetTexture = camRt;
                cam.Render();
                cam.targetTexture = null;
                RenderTexture.active = camRt;
                result.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            }
            var ui = new Texture2D(w, h, TextureFormat.RGBA32, false);
            RenderTexture.active = uiRt;
            ui.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            RenderTexture.active = null;

            var a = result.GetPixels();
            var b = ui.GetPixels();
            for (int i = 0; i < a.Length; i++)
            {
                // UI Toolkit draws premultiplied alpha.
                a[i] = new Color(b[i].r + a[i].r * (1f - b[i].a), b[i].g + a[i].g * (1f - b[i].a), b[i].b + a[i].b * (1f - b[i].a));
            }
            result.SetPixels(a);
            result.Apply();
            Directory.CreateDirectory(Dir);
            File.WriteAllBytes(Path.Combine(Dir, name + ".png"), result.EncodeToPNG());

            for (int i = 0; i < docs.Length; i++) docs[i].panelSettings = original[i];
            camRt.Release();
            uiRt.Release();
            yield return null;
        }

        [UnityTest]
        public IEnumerator MenuScreens()
        {
            int escapeBefore = PlayerPrefs.GetInt(EndingScreen.PrefKey(Ending.Escape), 0);
            int hardBefore = PlayerPrefs.GetInt(EndingScreen.PrefKey(Ending.Escape, Difficulty.Hard), 0);
            PlayerPrefs.SetInt(EndingScreen.PrefKey(Ending.Escape), 1);
            PlayerPrefs.SetInt(EndingScreen.PrefKey(Ending.Escape, Difficulty.Hard), 1);
            yield return Load("Assets/_Project/Scenes/MainMenu.unity");
            yield return new WaitForSecondsRealtime(1.2f); // fade in
            var menu = Object.FindAnyObjectByType<MainMenuScreen>();
            yield return Shot("menu_title");
            menu.Show(MainMenuScreen.Page.Difficulty);
            yield return Shot("menu_difficulty");
            menu.Show(MainMenuScreen.Page.HowTo);
            yield return Shot("menu_howto");
            menu.Show(MainMenuScreen.Page.Endings);
            yield return Shot("menu_endings");
            menu.Show(MainMenuScreen.Page.Settings);
            yield return Shot("menu_settings");
            LogAssert.ignoreFailingMessages = true;
            menu.gameScene = "None";
            menu.Play();
            yield return new WaitForSecondsRealtime(2.2f);
            yield return Shot("menu_loading_start");
            while (menu.Current != MainMenuScreen.Page.Intro) yield return null;
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("menu_intro1");
            menu.NextIntroPage();
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("menu_intro2");
            menu.NextIntroPage();
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("menu_intro3");
            menu.Show(MainMenuScreen.Page.Loading);
            yield return Shot("menu_loading");
            if (escapeBefore == 0) PlayerPrefs.DeleteKey(EndingScreen.PrefKey(Ending.Escape));
            if (hardBefore == 0) PlayerPrefs.DeleteKey(EndingScreen.PrefKey(Ending.Escape, Difficulty.Hard));
        }

        [UnityTest]
        public IEnumerator GameScreens()
        {
            yield return Load("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            yield return new WaitForSeconds(1f);
            GameState.ShowToast("Picked up the old key.");
            yield return Shot("game_hud");

            var pause = Object.FindAnyObjectByType<PauseMenu>();
            pause.Open();
            yield return Shot("game_pause");
            typeof(PauseMenu).GetMethod("ShowSettings", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Invoke(pause, new object[] { true });
            yield return Shot("game_pause_settings");
            pause.Resume();

            GameState.Instance.Collect(StoryText.RulesId);
            GameState.Instance.Collect(StoryText.NoteId(0));
            var journal = Object.FindAnyObjectByType<JournalScreen>();
            journal.Open(0);
            yield return Shot("game_journal");
            journal.Close();
            yield return null;

            typeof(KeypadScreen).GetMethod("Open", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Invoke(Object.FindAnyObjectByType<KeypadScreen>(), new object[] { Object.FindAnyObjectByType<Ashcombe.Puzzles.CodeLock>() });
            yield return Shot("game_keypad");
            typeof(KeypadScreen).GetMethod("Close", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Invoke(Object.FindAnyObjectByType<KeypadScreen>(), null);
            yield return null;

            PlayerHealth.Of(PlayerController.Instance.gameObject).Kill(null, "The Effigy found you.");
            yield return new WaitForSeconds(3f);
            yield return Shot("game_over");
        }

        [UnityTest]
        public IEnumerator EndingScreen_()
        {
            yield return Load("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            GameEvents.RaiseEndingRequested(Ending.Escape);
            yield return new WaitForSecondsRealtime(3f);
            yield return Shot("game_ending");
            Time.timeScale = 1f;
        }

        [UnityTest]
        public IEnumerator AllEndingScreens()
        {
            foreach (Ending e in System.Enum.GetValues(typeof(Ending)))
            {
                int before = PlayerPrefs.GetInt(EndingScreen.PrefKey(e), 0);
                yield return Load("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
                GameEvents.RaiseEndingRequested(e);
                yield return new WaitForSecondsRealtime(3f);
                yield return Shot("ending_" + e.ToString().ToLowerInvariant());
                Time.timeScale = 1f;
                if (before == 0) PlayerPrefs.DeleteKey(EndingScreen.PrefKey(e));
            }
        }

        /// <summary>The lore pages (Notes 3 and 4) and the Truth card, to check the longer texts fit.</summary>
        [UnityTest]
        public IEnumerator LoreShots()
        {
            yield return Load("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            yield return new WaitForSeconds(1f);
            GameState.Instance.Collect(StoryText.NoteId(2));
            GameState.Instance.Collect(StoryText.NoteId(3));
            var journal = Object.FindAnyObjectByType<JournalScreen>();
            journal.Open(2);
            yield return Shot("lore_note3");
            journal.Open(3);
            yield return Shot("lore_note4");
            journal.Close();
            yield return null;
            GameState.Instance.SetBookUnmade();
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("lore_truth_card");
            Time.timeScale = 1f;
        }

        /// <summary>The sideboard (shut, open), the storage door, inside the storage, keys in hand (owner, 2026-10-25).</summary>
        [UnityTest]
        public IEnumerator StoryAdditionShots()
        {
            yield return Load("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            yield return new WaitForSeconds(0.5f);
            var player = PlayerController.Instance;
            var cam = player.GetComponentInChildren<Camera>();
            var fill = new GameObject("Shot Fill").AddComponent<Light>();
            fill.type = LightType.Point;
            fill.color = new Color(1f, 0.85f, 0.7f);
            fill.range = 10f;
            fill.intensity = 2f;
            fill.shadows = LightShadows.None;
            fill.transform.SetParent(cam.transform, false);

            IEnumerator View(string name, Vector3 from, Vector3 at)
            {
                Vector3 f = at - from;
                f.y = 0f;
                player.Teleport(from, Quaternion.LookRotation(f));
                yield return null;
                Vector3 eye = cam.transform.position;
                float pitch = -Mathf.Atan2(at.y - eye.y, new Vector2(at.x - eye.x, at.z - eye.z).magnitude) * Mathf.Rad2Deg;
                player.SetPitch(pitch);
                yield return null;
                yield return Shot(name);
            }

            var drawers = Object.FindObjectsByType<Ashcombe.World.Drawer>(FindObjectsSortMode.None);
            var sideboard = drawers[0].transform.parent;
            Vector3 sb = sideboard.position;
            yield return View("story_sideboard_shut", sb + sideboard.forward * 3.2f, sb + Vector3.up * 0.7f);
            foreach (var d in drawers) d.SnapOpen(true);
            yield return View("story_sideboard_open", sb + sideboard.forward * 2.2f + sideboard.right * 0.4f, sb + sideboard.forward * 0.6f + Vector3.up * 0.4f);

            var marker = Object.FindObjectsByType<Ashcombe.World.DoorwayMarker>(FindObjectsSortMode.None).First(m => m.keyId == "StorageKey");
            Vector3 door = marker.transform.position;
            yield return View("story_storage_door", door + Vector3.forward * 5f, door + Vector3.up * 1.4f);
            marker.GetComponentInChildren<Ashcombe.World.Door>().gameObject.SetActive(false);
            yield return View("story_storage_inside", door + Vector3.back * 1.2f, door + Vector3.back * 6f + Vector3.up * 0.6f);
            yield return View("story_storage_inside_2", door + new Vector3(-4.5f, 0f, -7.5f), door + new Vector3(2f, 0.8f, -3f));

            foreach (var key in Object.FindObjectsByType<Ashcombe.World.KeyItem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                key.gameObject.SetActive(true);
                key.Interact(player.gameObject);
            }
            yield return View("story_keys_in_hand", door + Vector3.forward * 4f, door + Vector3.forward * 4f + Vector3.left * 3f + Vector3.up * 2f);
        }

        /// <summary>The statue hall, the Effigy waking (dust), the Effigy up close (owner, 2026-10-25).</summary>
        [UnityTest]
        public IEnumerator EffigyShots()
        {
            yield return Load("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            yield return new WaitForSeconds(0.5f);
            foreach (var d in Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None)) d.enabled = false;
            var player = PlayerController.Instance;
            var cam = player.GetComponentInChildren<Camera>();
            var fill = new GameObject("Shot Fill").AddComponent<Light>();
            fill.type = LightType.Point;
            fill.color = new Color(1f, 0.85f, 0.7f);
            fill.range = 12f;
            fill.intensity = 2.5f;
            fill.shadows = LightShadows.None;
            fill.transform.SetParent(cam.transform, false);
            // The Effigy must not catch the camera mid-shot.
            foreach (var g in Object.FindObjectsByType<Ashcombe.AI.GhostBrain>(FindObjectsInactive.Include, FindObjectsSortMode.None)) g.catchDistance = 0f;

            IEnumerator View(string name, Vector3 from, Vector3 at)
            {
                Vector3 f = at - from;
                f.y = 0f;
                player.Teleport(from, Quaternion.LookRotation(f));
                yield return null;
                Vector3 eye = cam.transform.position;
                player.SetPitch(-Mathf.Atan2(at.y - eye.y, new Vector2(at.x - eye.x, at.z - eye.z).magnitude) * Mathf.Rad2Deg);
                yield return null;
                yield return Shot(name);
            }

            var awakener = Object.FindAnyObjectByType<Ashcombe.AI.EffigyAwakener>(FindObjectsInactive.Include);
            var statues = awakener.statues.Where(s => s != null).ToList();
            Vector3 hall = statues.Aggregate(Vector3.zero, (a, s) => a + s.transform.position) / statues.Count;
            Vector3 along = (statues.OrderBy(s => s.transform.position.z).Last().transform.position - statues.OrderBy(s => s.transform.position.z).First().transform.position);
            along.y = 0f;
            along = along.normalized;
            yield return View("effigy_statue_hall", hall - along * 7f, hall + Vector3.up * 1.5f);
            var first = statues[0];
            yield return View("effigy_statue_close", first.transform.position + first.transform.forward * 3.5f + Vector3.up * 0.3f, first.transform.position + Vector3.up * 2.2f);

            awakener.statues = new System.Collections.Generic.List<GameObject> { first };
            awakener.WakeNow();
            yield return new WaitForSeconds(0.35f);
            yield return Shot("effigy_waking_dust");
            yield return new WaitForSeconds(1f);
            yield return Shot("effigy_waking_roar");
            var effigy = awakener.effigy;
            yield return new WaitForSeconds(2.5f);
            Vector3 e = effigy.transform.position;
            yield return View("effigy_close", e + effigy.transform.forward * 4f, e + Vector3.up * 2.2f);
        }

        /// <summary>The corridor crate stacks, each seen from across its corridor.</summary>
        [UnityTest]
        public IEnumerator CrateShots()
        {
            yield return Load("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            yield return new WaitForSeconds(0.5f);
            foreach (var d in Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None)) d.enabled = false;
            foreach (var g in Object.FindObjectsByType<Ashcombe.AI.GhostBrain>(FindObjectsInactive.Include, FindObjectsSortMode.None)) g.gameObject.SetActive(false);
            var player = PlayerController.Instance;
            var cam = player.GetComponentInChildren<Camera>();
            var fill = new GameObject("Shot Fill").AddComponent<Light>();
            fill.type = LightType.Point;
            fill.range = 12f;
            fill.intensity = 2f;
            fill.shadows = LightShadows.None;
            fill.transform.SetParent(cam.transform, false);
            var root = SceneManager.GetActiveScene().GetRootGameObjects().First(g => g.name == "Corridor Crates");
            int i = 0;
            foreach (Transform stack in root.transform)
            {
                if (i >= 6) break;
                var b = stack.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((a, c) => { a.Encapsulate(c); return a; });
                Vector3 best = b.center;
                float far = 0f;
                for (int k = 0; k < 8; k++)
                {
                    Vector3 dir = Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward;
                    float d = Physics.Raycast(b.center + Vector3.up * 0.3f, dir, out var hit, 7f) ? hit.distance : 7f;
                    if (d > far) { far = d; best = b.center + dir * Mathf.Min(d - 0.8f, 5f); }
                }
                best.y = 0.05f;
                Vector3 f = b.center - best;
                f.y = 0f;
                player.Teleport(best, Quaternion.LookRotation(f));
                yield return null;
                Vector3 eye = cam.transform.position;
                player.SetPitch(-Mathf.Atan2(b.center.y - eye.y, new Vector2(b.center.x - eye.x, b.center.z - eye.z).magnitude) * Mathf.Rad2Deg);
                yield return null;
                yield return Shot($"crates_{i++}");
            }
        }

        /// <summary>Flashlight on the mantel, in the hand lit in the dark house, HUD (light bar, hotbar), inventory.</summary>
        [UnityTest]
        public IEnumerator FlashlightShots()
        {
            yield return Load("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            yield return new WaitForSeconds(0.5f);
            var player = PlayerController.Instance;
            var cam = player.GetComponentInChildren<Camera>();
            foreach (var g in Object.FindObjectsByType<Ashcombe.AI.GhostBrain>(FindObjectsInactive.Include, FindObjectsSortMode.None)) g.catchDistance = 0f;

            IEnumerator View(string name, Vector3 from, Vector3 at)
            {
                Vector3 f = at - from;
                f.y = 0f;
                player.Teleport(from, Quaternion.LookRotation(f));
                yield return null;
                Vector3 eye = cam.transform.position;
                player.SetPitch(-Mathf.Atan2(at.y - eye.y, new Vector2(at.x - eye.x, at.z - eye.z).magnitude) * Mathf.Rad2Deg);
                yield return new WaitForSeconds(0.2f);
                yield return Shot(name);
            }

            var pickup = Object.FindAnyObjectByType<Ashcombe.World.FlashlightPickup>();
            Vector3 p = pickup.transform.position;
            Vector3 away = Vector3.ProjectOnPlane(Vector3.Cross(pickup.transform.forward, Vector3.up), Vector3.up).normalized;
            // stand in front of the fireplace (the side away from its wall)
            if (Physics.Raycast(p + Vector3.up * 0.5f, away, 1.5f)) away = -away;
            yield return View("flash_mantel", new Vector3(p.x, 0.05f, p.z) + away * 2.4f, p);

            pickup.Interact(player.gameObject);
            Object.FindAnyObjectByType<Ashcombe.AI.EffigyAwakener>(FindObjectsInactive.Include).WakeNow(); // the house goes dark
            yield return new WaitForSeconds(Ashcombe.World.HouseBlackout.FadeSeconds + 0.5f);
            yield return View("flash_dark_off", new Vector3(-26f, 0.05f, -30.8f), new Vector3(-10f, 1.5f, -30.8f));
            Ashcombe.Player.PlayerFlashlight.Of(player.gameObject).SetOn(true);
            yield return View("flash_dark_on", new Vector3(-26f, 0.05f, -30.8f), new Vector3(-10f, 1.5f, -30.8f));

            var key = Object.FindObjectsByType<Ashcombe.World.KeyItem>(FindObjectsInactive.Include, FindObjectsSortMode.None).First();
            key.gameObject.SetActive(true);
            key.Interact(player.gameObject);
            var battery = Object.FindObjectsByType<Ashcombe.World.BatteryItem>(FindObjectsInactive.Include, FindObjectsSortMode.None).First();
            battery.gameObject.SetActive(true);
            battery.Interact(player.gameObject);
            var screen = Object.FindAnyObjectByType<InventoryScreen>();
            screen.Open();
            yield return new WaitForSeconds(0.2f);
            yield return Shot("flash_inventory");
            screen.Close();
        }

        /// <summary>The jumpscare a quarter of a second in.</summary>
        [UnityTest]
        public IEnumerator JumpscareShot()
        {
            yield return Load("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            yield return new WaitForSeconds(0.5f);
            var player = PlayerController.Instance;
            var awakener = Object.FindAnyObjectByType<Ashcombe.AI.EffigyAwakener>(FindObjectsInactive.Include);
            awakener.WakeNow();
            awakener.effigy.HoldUntil = 0f;
            yield return null;
            awakener.effigy.Agent.Warp(player.transform.position + player.transform.forward * 2f);
            yield return null;
            GameEvents.RaisePlayerCaught(awakener.effigy);
            yield return new WaitForSeconds(0.28f);
            yield return Shot("jumpscare");
        }

        /// <summary>The jumpscare with the flashlight on: its face in the beam.</summary>
        [UnityTest]
        public IEnumerator JumpscareFlashlightShot()
        {
            yield return Load("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            yield return new WaitForSeconds(0.5f);
            var player = PlayerController.Instance;
            Object.FindAnyObjectByType<Ashcombe.World.FlashlightPickup>().Interact(player.gameObject);
            Ashcombe.Player.PlayerFlashlight.Of(player.gameObject).SetOn(true);
            var awakener = Object.FindAnyObjectByType<Ashcombe.AI.EffigyAwakener>(FindObjectsInactive.Include);
            awakener.WakeNow();
            yield return new WaitForSeconds(Ashcombe.World.HouseBlackout.FadeSeconds + 0.3f); // the house dark, as in play
            awakener.effigy.HoldUntil = 0f;
            awakener.effigy.Agent.Warp(player.transform.position + player.transform.forward * 2f);
            yield return null;
            GameEvents.RaisePlayerCaught(awakener.effigy);
            yield return new WaitForSeconds(0.28f);
            yield return Shot("jumpscare_flashlight");
        }

        /// <summary>In-game references for the ending illustrations (no UI, a soft fill light).</summary>
        [UnityTest]
        public IEnumerator ArtReferences()
        {
            yield return Load("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            yield return new WaitForSeconds(0.5f);
            foreach (var d in Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None)) d.enabled = false;
            var player = PlayerController.Instance;
            Vector3 spawn = player.transform.position;
            var cam = player.GetComponentInChildren<Camera>();
            var fill = new GameObject("Ref Fill").AddComponent<Light>();
            fill.type = LightType.Point;
            fill.color = new Color(1f, 0.85f, 0.7f);
            fill.range = 9f;
            fill.intensity = 2.5f;
            fill.shadows = LightShadows.None;
            fill.transform.SetParent(cam.transform, false);

            var free = new GameObject("Ref Camera").AddComponent<Camera>();
            free.fieldOfView = 50f;
            cam.enabled = false;

            IEnumerator Look(string name, Vector3 target, float dist, float height, float targetHeight)
            {
                Vector3 aim = target + Vector3.up * targetHeight;
                Vector3 best = aim + Vector3.back * dist + Vector3.up * height;
                float bestClear = -1f;
                for (int i = 0; i < 16; i++)
                {
                    Vector3 dir = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                    Vector3 pos = aim + dir * dist + Vector3.up * (height - targetHeight);
                    float clear = Physics.Raycast(aim, (pos - aim).normalized, out RaycastHit hit, dist + 1f, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : dist + 1f;
                    float toSpawn = -Vector3.Distance(pos, spawn) * 0.01f; // prefer the side the player comes from
                    if (clear + toSpawn > bestClear) { bestClear = clear + toSpawn; best = pos; }
                }
                free.transform.position = best;
                free.transform.rotation = Quaternion.LookRotation(aim - best);
                fill.transform.SetParent(free.transform, false);
                fill.transform.localPosition = new Vector3(0.6f, 0.4f, 0f);
                yield return null;
                yield return Shot(name);
            }

            var door = GameObject.Find("_Ashcombe Story/Front Door");
            free.transform.position = spawn + Vector3.up * 2.4f;
            if (door != null) free.transform.rotation = Quaternion.LookRotation(door.transform.position + Vector3.up * 1.6f - free.transform.position);
            fill.transform.SetParent(free.transform, false);
            yield return Shot("ref_front_door");
            free.transform.rotation = Quaternion.LookRotation(free.transform.forward * -1f);
            yield return Shot("ref_foyer");

            var eye = Object.FindObjectsByType<Ashcombe.AI.KamikazeEye>(FindObjectsSortMode.None).FirstOrDefault();
            if (eye != null)
            {
                foreach (var b in Object.FindObjectsByType<Ashcombe.AI.GhostBrain>(FindObjectsSortMode.None)) b.enabled = false;
                var model = eye.GetComponentsInChildren<Renderer>().Select(r => r.bounds).DefaultIfEmpty(new Bounds(eye.transform.position, Vector3.one)).First();
                yield return Look("ref_eye_ghost", new Vector3(model.center.x, 0f, model.center.z), 2.6f, model.center.y, model.center.y);
            }
            var statue = Object.FindAnyObjectByType<Ashcombe.World.FrozenStatue>();
            if (statue != null) yield return Look("ref_effigy_statue", statue.transform.position, 3.6f, 2.0f, 1.4f);
            var gargoyle = Object.FindAnyObjectByType<Ashcombe.AI.Gargoyle>();
            if (gargoyle != null)
            {
                var gb = gargoyle.GetComponentsInChildren<Renderer>().Select(r => r.bounds).DefaultIfEmpty(new Bounds(gargoyle.transform.position, Vector3.one)).First();
                yield return Look("ref_gargoyle", new Vector3(gb.center.x, 0f, gb.center.z), 4.5f, gb.center.y + 0.5f, gb.center.y);
            }
            var spirit = Object.FindAnyObjectByType<Ashcombe.World.HealingSpiritSpawner>();
            if (spirit != null && spirit.spirit != null)
            {
                spirit.enabled = false;
                spirit.spirit.gameObject.SetActive(true);
                spirit.spirit.transform.position = spawn + Vector3.up * 1.6f;
                yield return null;
                var sb = spirit.spirit.GetComponentsInChildren<Renderer>().Select(r => r.bounds).DefaultIfEmpty(new Bounds(spawn + Vector3.up * 1.6f, Vector3.one)).First();
                yield return Look("ref_healing_spirit", new Vector3(sb.center.x, 0f, sb.center.z), 3.2f, sb.center.y, sb.center.y);
            }
            var circle = Object.FindAnyObjectByType<Ashcombe.Puzzles.SigilCircle>();
            if (circle != null)
            {
                free.transform.position = circle.transform.position + new Vector3(0f, 3.4f, -5.5f);
                free.transform.rotation = Quaternion.LookRotation(circle.transform.position - free.transform.position);
                fill.transform.SetParent(free.transform, false);
                fill.range = 16f;
                yield return Shot("ref_ritual_circle");
                fill.range = 9f;
            }
            var book = Object.FindAnyObjectByType<Ashcombe.Puzzles.LiberPickup>();
            if (book != null) yield return Look("ref_liber_book", book.transform.position, 1.6f, 1.2f, 0.2f);
        }

        /// <summary>Close-ups of the Tahap 8 props (camera in front of each, a soft fill light).</summary>
        [UnityTest]
        public IEnumerator PropShots()
        {
            yield return Load("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            yield return new WaitForSeconds(0.5f);
            foreach (var d in Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None)) d.enabled = false;
            foreach (var b in Object.FindObjectsByType<Ashcombe.AI.GhostBrain>(FindObjectsSortMode.None)) b.gameObject.SetActive(false);
            PlayerController.Instance.GetComponentInChildren<Camera>().enabled = false;
            var cam = new GameObject("Prop Camera").AddComponent<Camera>();
            cam.fieldOfView = 40f;
            cam.nearClipPlane = 0.02f;
            var fill = new GameObject("Prop Fill").AddComponent<Light>();
            fill.type = LightType.Point;
            fill.color = new Color(1f, 0.86f, 0.7f);
            fill.range = 6f;
            fill.intensity = 1.6f;
            fill.shadows = LightShadows.None;
            fill.transform.SetParent(cam.transform, false);
            fill.transform.localPosition = new Vector3(0.4f, 0.5f, 0f);

            IEnumerator Front(string name, Transform t, Vector3 local, Vector3 aimLocal)
            {
                cam.transform.position = t.TransformPoint(local);
                cam.transform.rotation = Quaternion.LookRotation(t.TransformPoint(aimLocal) - cam.transform.position);
                yield return null;
                yield return Shot(name);
            }
            Transform Story(string n) => GameObject.Find("_Ashcombe Story/" + n)?.transform;

            var liber = Story("Liber Vinculorum");
            if (liber != null) yield return Front("prop_liber", liber, new Vector3(0.7f, 0.75f, -0.55f), new Vector3(0f, 0.06f, 0f));
            var lectern = Story("Lectern");
            if (lectern != null) yield return Front("prop_lectern", lectern, new Vector3(0.9f, 0.9f, 1.9f), new Vector3(0f, 0.1f, 0f));
            var note = Story("Note 3");
            if (note != null) yield return Front("prop_note", note, new Vector3(0f, 0.55f, -0.35f), Vector3.zero);
            var box = Object.FindAnyObjectByType<Ashcombe.Puzzles.MusicBox>();
            if (box != null)
            {
                yield return Front("prop_musicbox", box.transform, new Vector3(0.45f, 0.45f, 0.7f), new Vector3(0f, 0.15f, 0f));
                box.Interact(PlayerController.Instance.gameObject);
                yield return new WaitForSeconds(1.2f);
                yield return Front("prop_musicbox_open", box.transform, new Vector3(0.3f, 0.6f, 0.6f), new Vector3(0f, 0.2f, 0f));
            }
            var altar = GameObject.Find("Altar (model)")?.transform;
            if (altar != null) yield return Front("prop_altar", altar, new Vector3(1.2f, 1.6f, 3.2f), new Vector3(0f, 0.6f, 0f));
            var circle = Object.FindAnyObjectByType<Ashcombe.Puzzles.SigilCircle>();
            if (circle != null)
            {
                var sigil = circle.transform.Find("Sigil (Candle)");
                if (sigil != null) yield return Front("prop_sigil", sigil, new Vector3(0f, 1.3f, -1.5f), Vector3.zero);
            }
            var collapse = Object.FindAnyObjectByType<Ashcombe.World.CollapsePhase>();
            if (collapse != null)
            {
                var p = PlayerController.Instance.transform;
                collapse.Begin();
                for (int i = 0; i < 3; i++)
                {
                    collapse.SendMessage("DropDebris");
                    yield return new WaitForSeconds(0.2f);
                }
                yield return new WaitForSeconds(0.8f);
                var debris = GameObject.Find("Debris");
                if (debris != null)
                {
                    cam.transform.position = debris.transform.position + new Vector3(2.2f, 1.6f, 2.2f);
                    cam.transform.rotation = Quaternion.LookRotation(debris.transform.position + Vector3.up * 0.3f - cam.transform.position);
                    yield return Shot("prop_debris");
                }
            }
        }

        [UnityTest]
        public IEnumerator AimShots()
        {
            yield return Load("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            yield return new WaitForSeconds(0.5f);
            foreach (var b in Object.FindObjectsByType<Ashcombe.AI.GhostBrain>(FindObjectsSortMode.None)) b.enabled = false;
            var player = PlayerController.Instance;
            var spot = Object.FindObjectsByType<Ashcombe.World.HidingSpot>(FindObjectsSortMode.None).First();
            var exit = spot.ExitPose;
            Vector3 toSpot = Vector3.ProjectOnPlane(spot.InsidePosition - exit.position, Vector3.up).normalized;
            player.Teleport(exit.position - toSpot * 0.6f, Quaternion.LookRotation(toSpot));
            yield return new WaitForSeconds(0.3f);
            yield return Shot("game_prompt");
            var thrower = player.GetComponent<PlayerThrower>();
            thrower.PickUp(Object.FindObjectsByType<Ashcombe.World.Throwable>(FindObjectsSortMode.None).First());
            yield return new WaitForSeconds(0.2f);
            yield return Shot("game_hold");
        }

        [UnityTest]
        public IEnumerator IntroUpgradeShots()
        {
            yield return Load("Assets/_Project/Scenes/MainMenu.unity");
            yield return new WaitForSecondsRealtime(1.2f);
            var menu = Object.FindAnyObjectByType<MainMenuScreen>();
            LogAssert.ignoreFailingMessages = true;
            menu.gameScene = "None";
            menu.loadingMinSeconds = 0.2f;
            menu.Play();
            while (menu.Current != MainMenuScreen.Page.Intro) yield return null;
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("intro_page1");
            menu.NextIntroPage();
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("intro_page2");
            menu.NextIntroPage();
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("intro_page3");

            // 3D Opening Foyer cutscene shots inside Ashcombe.unity
            SceneFlow.PendingOpeningCutscene = true;
            yield return Load("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            // Wait into Lectern beat (~1.9s), then Mantel beat (~3.3s), then post-handoff (~5.6s)
            yield return new WaitForSeconds(1.85f);
            yield return Shot("opening_lectern");
            yield return new WaitForSeconds(1.45f);
            yield return Shot("opening_mantel");
            yield return new WaitForSeconds(2.3f);
            yield return Shot("opening_handoff");
        }

        [UnityTest]
        public IEnumerator DialogueHudShot()
        {
            yield return Load("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            foreach (var b in Object.FindObjectsByType<Ashcombe.AI.GhostBrain>(FindObjectsSortMode.None)) b.enabled = false;
            var player = PlayerController.Instance;
            var flash = Object.FindAnyObjectByType<Ashcombe.World.FlashlightPickup>();
            if (flash != null) flash.Interact(player.gameObject);
            GameState.ShowDialogue(StoryText.DlgOpening, urgent: true);
            yield return new WaitForSeconds(2.5f);
            yield return Shot("hud_dialogue_vertical_hotbar");
        }

        [UnityTest]
        public IEnumerator EleanorReunionShots()
        {
            yield return Load("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            foreach (var b in Object.FindObjectsByType<Ashcombe.AI.GhostBrain>(FindObjectsSortMode.None)) b.enabled = false;
            var reunion = Object.FindAnyObjectByType<EleanorReunionScreen>();
            reunion.Open();
            yield return new WaitForSeconds(0.95f);
            yield return Shot("reunion_wait_dark");

            reunion.Advance(); // player's first click reveals beat 0 (Yelena)
            yield return new WaitForSeconds(1.8f);
            reunion.Advance(); // ensure beat 0 is fully typed
            yield return new WaitForSeconds(0.15f);
            yield return Shot("reunion_yelena");

            // Jump to beat 5 (Eleanor urging Yelena to take the Liber Vinculorum)
            for (int i = 0; i < 5; i++)
            {
                reunion.Advance();
                yield return null;
                if (reunion.LineIndex == i) reunion.Advance();
                yield return null;
            }
            yield return new WaitForSeconds(0.5f);
            reunion.Advance(); // ensure beat 5 (Eleanor) is fully typed
            yield return new WaitForSeconds(0.25f);
            yield return Shot("reunion_eleanor");
        }

        [UnityTest]
        public IEnumerator WardrobeAndMicShots()
        {
            yield return Load("Assets/_Project/Scenes/MainMenu.unity");
            yield return new WaitForSecondsRealtime(0.9f);
            var menu = Object.FindAnyObjectByType<MainMenuScreen>();
            menu.Show(MainMenuScreen.Page.Settings);
            yield return new WaitForSecondsRealtime(0.2f);
            yield return Shot("settings_with_mic");

            yield return Load("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            foreach (var b in Object.FindObjectsByType<Ashcombe.AI.GhostBrain>(FindObjectsSortMode.None)) b.enabled = false;
            var player = PlayerController.Instance;
            var spot = Object.FindObjectsByType<Ashcombe.World.HidingSpot>(FindObjectsSortMode.None).First();
            player.Teleport(spot.ExitPose.position, Quaternion.LookRotation(spot.InsidePosition - spot.ExitPose.position));
            spot.Interact(player.gameObject);
            yield return new WaitForSeconds(0.35f);
            var mic = Object.FindAnyObjectByType<PlayerMicrophone>();
            mic.InjectTestLevel(0.32f, 0.8f);
            yield return new WaitForSeconds(0.25f);
            yield return Shot("wardrobe_outlast_view");
        }

        [UnityTest]
        public IEnumerator VolacWardrobeThrowPreviewFrames()
        {
            yield return Load("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            var player = PlayerController.Instance;
            var spot = Object.FindObjectsByType<Ashcombe.World.HidingSpot>(FindObjectsSortMode.None).First();
            var eye = Object.FindObjectsByType<Ashcombe.AI.KamikazeEye>(FindObjectsSortMode.None).First();
            var brain = eye.GetComponent<Ashcombe.AI.GhostBrain>();

            // Hide inside the wardrobe with the doors closed first
            player.Teleport(spot.ExitPose.position, Quaternion.LookRotation(spot.InsidePosition - spot.ExitPose.position));
            spot.Interact(player.gameObject);
            yield return new WaitForSeconds(0.35f);

            // Capture smooth 20 FPS sequence (48 frames over ~2.4s) at 1280x720 with UI + camera
            string frameDir = Path.Combine(Dir, "volac_throw_frames");
            Directory.CreateDirectory(frameDir);
            const int w = 1280, h = 720;
            var cam = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).FirstOrDefault(c => c.isActiveAndEnabled && c.targetTexture == null);
            var camRt = new RenderTexture(w, h, 24);
            var uiRt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var docs = Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None);
            var original = docs.Select(d => d.panelSettings).ToArray();
            foreach (var d in docs)
            {
                var ps = Object.Instantiate(d.panelSettings);
                ps.targetTexture = uiRt;
                ps.clearColor = true;
                ps.colorClearValue = Color.clear;
                d.panelSettings = ps;
            }
            var result = new Texture2D(w, h, TextureFormat.RGB24, false);
            var uiTex = new Texture2D(w, h, TextureFormat.RGBA32, false);

            Time.captureFramerate = 20; // deterministic 20 FPS step so every frame is silky smooth!
            try
            {
                for (int f = 0; f < 52; f++)
                {
                    if (f == 6) brain.ChangeState(Ashcombe.AI.GhostStateId.Caught); // brief beat inside wardrobe, then Volac yanks doors open!
                    yield return null;

                    if (cam != null)
                    {
                        cam.targetTexture = camRt;
                        cam.Render();
                        cam.targetTexture = null;
                        RenderTexture.active = camRt;
                        result.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    }
                    RenderTexture.active = uiRt;
                    uiTex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    RenderTexture.active = null;

                    var a = result.GetPixels32();
                    var b = uiTex.GetPixels32();
                    for (int i = 0; i < a.Length; i++)
                    {
                        int inv = 255 - b[i].a;
                        a[i].r = (byte)Mathf.Min(255, b[i].r + (a[i].r * inv) / 255);
                        a[i].g = (byte)Mathf.Min(255, b[i].g + (a[i].g * inv) / 255);
                        a[i].b = (byte)Mathf.Min(255, b[i].b + (a[i].b * inv) / 255);
                    }
                    result.SetPixels32(a);
                    result.Apply();
                    File.WriteAllBytes(Path.Combine(frameDir, $"frame_{f:D3}.png"), result.EncodeToPNG());
                }
            }
            finally
            {
                Time.captureFramerate = 0;
                for (int i = 0; i < docs.Length; i++) docs[i].panelSettings = original[i];
                camRt.Release();
                uiRt.Release();
            }
        }

        /// <summary>
        /// Captures exact 1:1 normal-speed 24 FPS frame sequences for all three upgraded ending cutscenes
        /// (Possessed, Truth, Escape) including the seamless handoff into the upgraded EndingScreen.
        /// </summary>
        [UnityTest]
        public IEnumerator EndingCutscenePreviewFrames()
        {
            var keys = EndingScreen.AllPrefKeys();
            var saved = keys.Select(k => PlayerPrefs.GetInt(k, 0)).ToArray();
            try
            {
                yield return CaptureSingleEnding("ending_possessed_frames", Ending.Possessed, totalFrames: 348, notes: 2);
                yield return CaptureSingleEnding("ending_truth_frames", Ending.Truth, totalFrames: 314, notes: 5);
                yield return CaptureSingleEnding("ending_escape_frames", Ending.Escape, totalFrames: 304, notes: 3);
            }
            finally
            {
                Time.captureFramerate = 0;
                Time.timeScale = 1f;
                for (int i = 0; i < keys.Length; i++)
                {
                    if (saved[i] == 1) PlayerPrefs.SetInt(keys[i], 1);
                    else PlayerPrefs.DeleteKey(keys[i]);
                }
                PlayerPrefs.Save();
            }
        }

        IEnumerator CaptureSingleEnding(string folderName, Ending ending, int totalFrames, int notes)
        {
            yield return Load("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            yield return null;
            PlayerPrefs.DeleteKey(EndingScreen.PrefKey(ending));

            // Prepare realistic run state so Run Summary stats & NEW ENDING UNLOCKED badge look authentic
            var player = PlayerController.Instance;
            var state = GameState.Instance;
            for (int i = 0; i < notes; i++) state.Collect(StoryText.NoteId(i));
            state.SetHasBook();
            if (ending == Ending.Truth)
            {
                state.SetSigilOrderSolved();
                // Trigger BookUnmade silently without opening Truth card first (EndingScreen watches Changed)
                var collapse = Object.FindAnyObjectByType<Ashcombe.World.CollapsePhase>();
                if (collapse != null) collapse.Begin();
            }

            string frameDir = Path.Combine(Dir, folderName);
            if (Directory.Exists(frameDir)) Directory.Delete(frameDir, true);
            Directory.CreateDirectory(frameDir);

            const int w = 1280, h = 720;
            var cam = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).FirstOrDefault(c => c.isActiveAndEnabled && c.targetTexture == null);
            var camRt = new RenderTexture(w, h, 24);
            var uiRt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var docs = Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None);
            var original = docs.Select(d => d.panelSettings).ToArray();
            foreach (var d in docs)
            {
                var ps = Object.Instantiate(d.panelSettings);
                ps.targetTexture = uiRt;
                ps.clearColor = true;
                ps.colorClearValue = Color.clear;
                d.panelSettings = ps;
            }
            var result = new Texture2D(w, h, TextureFormat.RGB24, false);
            var uiTex = new Texture2D(w, h, TextureFormat.RGBA32, false);

            Time.captureFramerate = 24; // Exact 24 FPS step -> encode at 24.0 FPS for true 1:1 normal speed!
            try
            {
                GameEvents.RaiseEndingRequested(ending);
                for (int f = 0; f < totalFrames; f++)
                {
                    yield return null;

                    if (cam != null)
                    {
                        cam.targetTexture = camRt;
                        cam.Render();
                        cam.targetTexture = null;
                        RenderTexture.active = camRt;
                        result.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    }
                    RenderTexture.active = uiRt;
                    uiTex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    RenderTexture.active = null;

                    var a = result.GetPixels32();
                    var b = uiTex.GetPixels32();
                    for (int i = 0; i < a.Length; i++)
                    {
                        int inv = 255 - b[i].a;
                        a[i].r = (byte)Mathf.Min(255, b[i].r + (a[i].r * inv) / 255);
                        a[i].g = (byte)Mathf.Min(255, b[i].g + (a[i].g * inv) / 255);
                        a[i].b = (byte)Mathf.Min(255, b[i].b + (a[i].b * inv) / 255);
                    }
                    result.SetPixels32(a);
                    result.Apply();
                    File.WriteAllBytes(Path.Combine(frameDir, $"frame_{f:D3}.png"), result.EncodeToPNG());
                }
            }
            finally
            {
                Time.captureFramerate = 0;
                Time.timeScale = 1f;
                for (int i = 0; i < docs.Length; i++) docs[i].panelSettings = original[i];
                camRt.Release();
                uiRt.Release();
                Object.Destroy(result);
                Object.Destroy(uiTex);
            }
        }
    }
}
