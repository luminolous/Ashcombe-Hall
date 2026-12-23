using Ashcombe.Core;
using Ashcombe.Player;
using Ashcombe.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ashcombe.Editor
{
    /// <summary>
    /// Builds Assets/_Project/Scenes/Test_Player.unity: a dark room with candles, a wardrobe
    /// and bottles, for testing Tahap 1 (gaits, noise, light, hiding, throwing).
    /// </summary>
    public static class TestSceneBuilder
    {
        const string k_ScenePath = "Assets/_Project/Scenes/Test_Player.unity";
        const string k_FootstepClip = "Assets/_3DStealthGame/Audio/SFXFootstepsLooping.wav";
        const string k_WardrobePrefab = "Assets/_3DStealthGame/Prefabs/Environment/Decorations/Bedroom/Wardrobe.prefab";
        const string k_BottlePrefab = "Assets/_3DStealthGame/Prefabs/Environment/Decorations/Kitchen/Bottle.prefab";
        const string k_CandlePrefab = "Assets/_3DStealthGame/Prefabs/Environment/Decorations/Diningroom/Candlestick.prefab";

        [MenuItem("Ashcombe/Build Test Scene (Player)")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.07f, 0.07f, 0.1f);

            BuildRoom();
            BuildLights();

            BuildPlayer(new Vector3(0f, 0f, -5f));
            BuildWardrobe(new Vector3(-5.5f, 0f, 6.4f));
            BuildBottle(new Vector3(-1.5f, 0f, -3.5f));
            BuildBottle(new Vector3(-1.0f, 0f, -3.8f));
            BuildBottle(new Vector3(4.0f, 0f, 2.0f));

            EditorSceneManager.SaveScene(scene, k_ScenePath);
            Debug.Log($"[Ashcombe] Test scene saved to {k_ScenePath}. Press Play.");
        }

        // ---------- Room ----------

        const float k_WallHeight = 3f;

        static void BuildRoom()
        {
            var root = new GameObject("Room").transform;

            var floor = Block("Floor", root, new Vector3(0f, -0.05f, 0f), new Vector3(16f, 0.1f, 16f), new Color(0.25f, 0.22f, 0.2f));
            floor.isStatic = true;

            Color wall = new Color(0.35f, 0.33f, 0.36f);
            Block("Wall_N", root, new Vector3(0f, k_WallHeight / 2f, 8f), new Vector3(16f, k_WallHeight, 0.3f), wall);
            Block("Wall_S", root, new Vector3(0f, k_WallHeight / 2f, -8f), new Vector3(16f, k_WallHeight, 0.3f), wall);
            Block("Wall_E", root, new Vector3(8f, k_WallHeight / 2f, 0f), new Vector3(0.3f, k_WallHeight, 16f), wall);
            Block("Wall_W", root, new Vector3(-8f, k_WallHeight / 2f, 0f), new Vector3(0.3f, k_WallHeight, 16f), wall);

            Block("Ceiling", root, new Vector3(0f, k_WallHeight + 0.05f, 0f), new Vector3(16f, 0.1f, 16f), new Color(0.15f, 0.14f, 0.14f));

            // Low shelf to test "can't stand up under cover" while crouched.
            Block("LowShelf", root, new Vector3(5f, 1.35f, -4f), new Vector3(2f, 0.1f, 1.2f), new Color(0.3f, 0.2f, 0.12f));

            // Partition with a doorway, to test light occlusion.
            Block("Partition_A", root, new Vector3(-4.5f, k_WallHeight / 2f, 1f), new Vector3(7f, k_WallHeight, 0.3f), wall);
            Block("Partition_B", root, new Vector3(5f, k_WallHeight / 2f, 1f), new Vector3(6f, k_WallHeight, 0.3f), wall);
        }

        internal static GameObject Block(string name, Transform parent, Vector3 pos, Vector3 size, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.isStatic = true;

            var baseMat = GraphicsSettings.currentRenderPipeline != null
                ? GraphicsSettings.currentRenderPipeline.defaultMaterial
                : null;
            if (baseMat != null)
            {
                var mat = new Material(baseMat) { color = color };
                go.GetComponent<Renderer>().sharedMaterial = mat;
            }

            return go;
        }

        // ---------- Lights ----------

        static void BuildLights()
        {
            var root = new GameObject("Lights").transform;

            // Lit pocket in the south room, a dark lane down the east side, one candle beyond the partition.
            // Ceiling blocks the sky, so these candles plus flat ambient are the only light.
            Candle(root, new Vector3(-3f, 0f, -4f));
            Candle(root, new Vector3(2f, 0f, -6f));
            Candle(root, new Vector3(2f, 0f, 5f));
        }

        /// <summary>Lit candlestick with a strong point light, snuffable via <see cref="CandleLight"/>.</summary>
        internal static void Candle(Transform parent, Vector3 pos)
        {
            var root = new GameObject("Candle").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_CandlePrefab);
            if (prefab != null)
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
                model.transform.localPosition = Vector3.zero;
            }

            var light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(root, false);
            light.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            light.type = LightType.Point;
            light.color = new Color(1f, 0.7f, 0.4f);
            light.range = 4.5f;
            light.intensity = 2.5f;
            light.shadows = LightShadows.Soft;

            // Interactable: snuff/relight (Rule 4 memory object).
            var zone = new GameObject("InteractZone");
            zone.layer = GameLayers.Interactable;
            zone.transform.SetParent(root, false);
            zone.transform.localPosition = new Vector3(0f, 0.7f, 0f);
            var box = zone.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(0.5f, 1.4f, 0.5f);
            root.gameObject.AddComponent<CandleLight>();
        }

        /// <summary>
        /// Hinged door filling a doorway. <paramref name="center"/> is the doorway centre on the floor,
        /// <paramref name="yaw"/> orients the door's forward (the side it faces), width is the gap width.
        /// </summary>
        internal static Door BuildDoor(Transform parent, string name, Vector3 center, float yaw, float width, float height = 2.4f)
        {
            Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            // Pivot on the left edge of the doorway.
            root.SetPositionAndRotation(center - rot * Vector3.right * (width / 2f), rot);

            var hinge = new GameObject("Hinge").transform;
            hinge.SetParent(root, false);

            var panel = Block("Panel", hinge, new Vector3(width / 2f, height / 2f, 0f), new Vector3(width - 0.05f, height, 0.08f), new Color(0.32f, 0.2f, 0.12f));
            panel.isStatic = false;
            panel.layer = GameLayers.Interactable;

            var door = root.gameObject.AddComponent<Door>();
            door.hinge = hinge;
            return door;
        }

        // ---------- Player ----------

        internal static GameObject BuildPlayer(Vector3 pos)
        {
            var player = new GameObject("Player");
            player.transform.position = pos;
            player.layer = GameLayers.Player;

            var cc = player.AddComponent<CharacterController>();
            // Character scale 1.5x (CharacterScale.Value).
            cc.radius = 0.5f;
            cc.height = 2.7f;
            cc.center = new Vector3(0f, 1.35f, 0f);
            cc.stepOffset = 0.45f;
            cc.skinWidth = 0.04f;

            var pivot = new GameObject("CameraPivot");
            pivot.transform.SetParent(player.transform, false);
            pivot.transform.localPosition = new Vector3(0f, 2.4f, 0f);
            pivot.layer = GameLayers.Player;

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(pivot.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.fieldOfView = 70f;
            cam.nearClipPlane = 0.05f;
            camGo.AddComponent<AudioListener>();

            var footsteps = player.AddComponent<AudioSource>();
            footsteps.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(k_FootstepClip);
            footsteps.loop = true;
            footsteps.playOnAwake = false;

            player.AddComponent<PlayerInputReader>();
            var controller = player.AddComponent<PlayerController>();
            controller.cameraPivot = pivot.transform;
            controller.footstepAudio = footsteps;
            player.AddComponent<PlayerLightSensor>();
            player.AddComponent<PlayerInteractor>();
            player.AddComponent<PlayerThrower>();
            player.AddComponent<PlayerDebugHUD>();
            player.AddComponent<PlayerCaughtHandler>();

            return player;
        }

        // ---------- Props ----------

        internal static void BuildWardrobe(Vector3 pos, float yaw = 180f)
        {
            // Unscaled wrapper: the tutorial model has a large root scale, which would distort child points.
            var root = new GameObject("Wardrobe (HidingSpot)");
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0f, yaw, 0f); // 180 = back to a north wall, opening faces south

            Bounds bounds = new Bounds(pos + Vector3.up, new Vector3(1.2f, 2f, 0.7f));
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_WardrobePrefab);
            if (prefab != null)
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
                model.transform.localPosition = Vector3.zero;
                // The prefab's own -90° yaw leaves the wide side along the wrapper's Z; turn it to face forward.
                model.transform.localRotation = Quaternion.Euler(0f, 90f, 0f) * model.transform.localRotation;
                bounds = WorldBounds(model, bounds);
            }
            else
            {
                Block("WardrobePlaceholder", root.transform, Vector3.up, new Vector3(1.2f, 2f, 0.7f), new Color(0.3f, 0.2f, 0.1f));
            }

            // Points are placed in world space from the model bounds, then parented.
            var inside = new GameObject("InsidePoint").transform;
            inside.SetParent(root.transform, false);
            inside.position = new Vector3(bounds.center.x, pos.y, bounds.center.z);

            float depth = Vector3.Scale(bounds.extents, Abs(root.transform.forward)).magnitude;
            var exit = new GameObject("ExitPoint").transform;
            exit.SetParent(root.transform, false);
            exit.position = inside.position + root.transform.forward * (depth + 0.6f);
            exit.rotation = root.transform.rotation;

            // Trigger on the Interactable layer, a bit larger than the model so it's easy to reach.
            var zone = new GameObject("InteractZone");
            zone.layer = GameLayers.Interactable;
            zone.transform.SetParent(root.transform, false);
            zone.transform.position = bounds.center;
            var box = zone.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = bounds.size + new Vector3(0.4f, 0f, 0.4f);

            var spot = root.AddComponent<HidingSpot>();
            spot.insidePoint = inside;
            spot.exitPoint = exit;
        }

        internal static GameObject BuildBottle(Vector3 pos)
        {
            var root = new GameObject("Bottle (Throwable)");
            root.layer = GameLayers.Interactable;
            root.transform.position = pos;

            Bounds bounds = new Bounds(pos + Vector3.up * 0.15f, new Vector3(0.1f, 0.3f, 0.1f));
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_BottlePrefab);
            if (prefab != null)
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
                model.transform.localPosition = Vector3.zero;
                SetLayerRecursive(model, GameLayers.Interactable);
                // The tutorial Bottle prefab is marked Static (batching): it must move with the throwable.
                foreach (var t in model.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
                bounds = WorldBounds(model, bounds);
            }
            else
            {
                var placeholder = Block("BottlePlaceholder", root.transform, Vector3.up * 0.15f, new Vector3(0.1f, 0.3f, 0.1f), new Color(0.2f, 0.5f, 0.3f));
                placeholder.isStatic = false;
                placeholder.layer = GameLayers.Interactable;
                Object.DestroyImmediate(placeholder.GetComponent<Collider>());
            }

            var col = root.AddComponent<BoxCollider>();
            col.center = bounds.center - pos;
            col.size = bounds.size;

            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 0.4f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            root.AddComponent<Throwable>();
            return root;
        }

        // ---------- Helpers ----------

        internal static Bounds WorldBounds(GameObject go, Bounds fallback)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return fallback;
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        internal static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform t in go.transform) SetLayerRecursive(t.gameObject, layer);
        }
    }
}
