using System.Collections.Generic;
using System.Linq;
using Ashcombe.Core;
using Ashcombe.UI;
using Ashcombe.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Ashcombe.Editor
{
    /// <summary>
    /// Builds <c>_Project/Scenes/MainMenu.unity</c> (re-runnable): the real Foyer copied from Ashcombe.unity as a dim,
    /// candle-lit backdrop with a drifting camera, the UI Toolkit menu (MainMenu.uxml), menu music, and the build
    /// list MainMenu → Ashcombe. The teammate's Bloodlines demo scene is left untouched (reference only).
    /// </summary>
    public static class MainMenuBuilder
    {
        const string k_MenuPath = "Assets/_Project/Scenes/MainMenu.unity";
        const string k_GamePath = "Assets/_3DStealthGame/Scenes/Ashcombe.unity";
        const string k_MenuUxml = "Assets/_Project/UI/MainMenu.uxml";
        const string k_SoundBank = "Assets/_Project/Data/SoundBank.asset";
        static readonly string[] k_FoyerRoots = { "Room_Start", "Room_Start Props" };

        [MenuItem("Ashcombe/Build Main Menu")]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var log = Build();
            Debug.Log("[Ashcombe] Main menu:\n  " + string.Join("\n  ", log));
        }

        public static void BuildBatch()
        {
            var log = Build();
            Debug.Log("[Ashcombe] Main menu:\n  " + string.Join("\n  ", log));
        }

        static List<string> Build()
        {
            var log = new List<string>();
            DoorTools.EnsureFolder("Assets/_Project/Scenes");
            var menu = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SceneManager.SetActiveScene(menu);

            // ---- Backdrop: the Foyer from the real map ----
            var backdrop = new GameObject("Backdrop (Foyer copy)");
            var game = EditorSceneManager.OpenScene(k_GamePath, OpenSceneMode.Additive);
            SceneManager.SetActiveScene(menu);
            foreach (var name in k_FoyerRoots)
            {
                var src = game.GetRootGameObjects().FirstOrDefault(g => g.name == name);
                if (src == null) { log.Add($"!! '{name}' not found in Ashcombe.unity."); continue; }
                var copy = Object.Instantiate(src);
                copy.name = name;
                SceneManager.MoveGameObjectToScene(copy, menu);
                copy.transform.SetParent(backdrop.transform, true);
            }
            EditorSceneManager.CloseScene(game, true);
            int stripped = StripToVisuals(backdrop);
            log.Add($"Backdrop: Foyer copied ({stripped} gameplay components removed; renderers, lights, flames kept).");

            // ---- Framing ----
            var floor = backdrop.GetComponentsInChildren<Renderer>(true)
                .FirstOrDefault(r => r.name == "Plane" && r.transform.parent != null && r.transform.parent.name == "Room_Start");
            Bounds room = floor != null ? floor.bounds : new Bounds(Vector3.zero, new Vector3(12f, 0f, 12f));
            Vector3 c = room.center;
            Vector3 e = room.extents;
            float eye = 2.4f; // 1.5x characters

            var camGo = new GameObject("Menu Camera");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 120f;
            camGo.tag = "MainCamera";
            camGo.AddComponent<AudioListener>();
            var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;

            var drift = backdrop.AddComponent<MenuBackdrop>();
            drift.cameraRig = camGo.transform;
            drift.poseA = c + new Vector3(-e.x * 0.55f, eye, -e.z * 0.6f);
            drift.poseB = c + new Vector3(e.x * 0.15f, eye + 0.2f, -e.z * 0.7f);
            drift.lookA = c + new Vector3(e.x * 0.3f, eye * 0.6f, e.z * 0.5f);
            drift.lookB = c + new Vector3(-e.x * 0.1f, eye * 0.65f, e.z * 0.6f);
            camGo.transform.position = drift.poseA;
            camGo.transform.rotation = Quaternion.LookRotation(drift.lookA - drift.poseA);

            // ---- Light: candlelight in the dark, like the house at night ----
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.045f, 0.04f, 0.055f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.035f;
            RenderSettings.fogColor = new Color(0.01f, 0.008f, 0.01f);
            RenderSettings.skybox = null;
            RenderSettings.reflectionIntensity = 0.3f;

            var lights = new List<Light>();
            var candleRoot = new GameObject("Candlelight");
            candleRoot.transform.SetParent(backdrop.transform, false);
            Vector3[] spots =
            {
                c + new Vector3(e.x * 0.25f, 1.6f, e.z * 0.35f),
                c + new Vector3(-e.x * 0.45f, 1.4f, e.z * 0.1f),
                c + new Vector3(e.x * 0.5f, 1.3f, -e.z * 0.2f),
            };
            for (int i = 0; i < spots.Length; i++)
            {
                var l = new GameObject("Candle Light " + (i + 1)).AddComponent<Light>();
                l.transform.SetParent(candleRoot.transform, false);
                l.transform.position = spots[i];
                l.type = LightType.Point;
                l.color = new Color(1f, 0.62f, 0.32f);
                l.range = 7f;
                l.intensity = i == 0 ? 3.2f : 2.2f;
                l.shadows = i == 0 ? LightShadows.Soft : LightShadows.None;
                lights.Add(l);
            }
            // Lights that came with the props (wall lamps, candles) flicker too, a little dimmer.
            foreach (var l in backdrop.GetComponentsInChildren<Light>(true).Where(l => !lights.Contains(l)))
            {
                l.intensity *= 0.7f;
                l.shadows = LightShadows.None;
                lights.Add(l);
            }
            drift.candles = lights.ToArray();
            var moon = new GameObject("Moonlight").AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = new Color(0.45f, 0.55f, 0.85f);
            moon.intensity = 0.12f;
            moon.shadows = LightShadows.Soft;
            moon.transform.rotation = Quaternion.Euler(35f, -30f, 0f);
            log.Add($"Lighting: {lights.Count} flickering lights, moonlight, dark fog.");

            // ---- UI + music ----
            var ui = new GameObject("Main Menu UI");
            var doc = ui.AddComponent<UIDocument>();
            doc.panelSettings = SetupFixes.GetOrCreatePanelSettings();
            doc.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(k_MenuUxml);
            var screen = ui.AddComponent<MainMenuScreen>();
            screen.bank = AssetDatabase.LoadAssetAtPath<SoundBank>(k_SoundBank);
            var musicGo = new GameObject("Menu Music");
            var music = musicGo.AddComponent<AudioSource>();
            music.clip = screen.bank != null ? screen.bank.music : null;
            music.loop = true;
            music.playOnAwake = false;
            music.spatialBlend = 0f;
            screen.music = music;
            if (doc.visualTreeAsset == null) log.Add("!! MainMenu.uxml missing.");
            if (music.clip == null) log.Add("!! No music clip (SoundBank.music).");

            EditorSceneManager.SaveScene(menu, k_MenuPath);
            log.Add("Saved " + k_MenuPath);

            // ---- Build list: menu first, then the house ----
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(k_MenuPath, true),
                new EditorBuildSettingsScene(k_GamePath, true),
            };
            log.Add("Build list: MainMenu (0), Ashcombe (1). Bloodlines demo + tutorial menu taken out of the build (files kept).");
            return log;
        }

        /// <summary>Only what is seen stays: scripts, colliders, sounds and physics go.</summary>
        static int StripToVisuals(GameObject root)
        {
            int n = 0;
            foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                Object.DestroyImmediate(mb);
                n++;
            }
            foreach (var c in root.GetComponentsInChildren<Component>(true)
                         .Where(c => c is Collider || c is AudioSource || c is Rigidbody || c is UnityEngine.AI.NavMeshObstacle)
                         .ToList())
            {
                Object.DestroyImmediate(c);
                n++;
            }
            return n;
        }
    }
}
