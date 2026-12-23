using Ashcombe.AI;
using Ashcombe.Core;
using Ashcombe.World;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace Ashcombe.Editor
{
    /// <summary>
    /// Builds Assets/_Project/Scenes/Test_AI.unity for Tahap 2: three rooms, candles with dark
    /// lanes between them, two patrolling ghosts and one stationary guard, hiding spots and bottles.
    /// NavMesh is baked at runtime.
    /// </summary>
    public static class TestAISceneBuilder
    {
        const string k_ScenePath = "Assets/_Project/Scenes/Test_AI.unity";
        const string k_GhostModel = "Assets/_3DStealthGame/Art/Models/Characters/Enemies/RegularGhost_Model.fbx";
        const string k_GargoyleModel = "Assets/_3DStealthGame/Art/Models/Characters/Enemies/Gargoyle_Model.fbx";
        const string k_GhostController = "Assets/_3DStealthGame/Tutorial_Demo/Demo_Animators/Demo_Ghost.controller";
        const float k_H = 3f; // wall height

        static readonly Color k_Wall = new Color(0.35f, 0.33f, 0.36f);

        //  Top view (x →, z ↑), 24 x 20:
        //  +------------------+------------------+  z=10
        //  |  NW: guard       |  NE: patrol B    |
        //  |                  =  (door z=4)      |
        //  +----==------------+------------==----+  z=-2  (doors x=-6, x=6)
        //  |  South hall: patrol A, player start |
        //  +-------------------------------------+  z=-10
        [MenuItem("Ashcombe/Build Test Scene (AI)")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.07f, 0.07f, 0.1f);

            BuildLayout();
            BuildLights();
            BuildDoors();
            BuildNavMesh();

            TestSceneBuilder.BuildPlayer(new Vector3(-10f, 0f, -8.5f)).transform.rotation = Quaternion.Euler(0f, 45f, 0f);

            // Hiding spots and throwables.
            TestSceneBuilder.BuildWardrobe(new Vector3(4f, 0f, -9.4f), 0f);
            TestSceneBuilder.BuildWardrobe(new Vector3(11.4f, 0f, 3f), 270f);
            TestSceneBuilder.BuildWardrobe(new Vector3(-7f, 0f, 9.4f), 180f);
            TestSceneBuilder.BuildBottle(new Vector3(-9f, 0f, -9.3f));
            TestSceneBuilder.BuildBottle(new Vector3(-8.6f, 0f, -9.4f));
            TestSceneBuilder.BuildBottle(new Vector3(-11f, 0f, 0f));
            TestSceneBuilder.BuildBottle(new Vector3(1.5f, 0f, -1f));

            // Ghosts.
            var routeA = Route("Route_A (south hall)", PatrolRoute.Mode.PingPong,
                new Vector3(-9f, 0f, -5f), new Vector3(0f, 0f, -6.5f), new Vector3(9f, 0f, -5f));
            BuildGhost("Ghost_A", new Vector3(9f, 0f, -5f), 270f, routeA);

            var routeB = Route("Route_B (NE room)", PatrolRoute.Mode.Loop,
                new Vector3(3f, 0f, 0.5f), new Vector3(10f, 0f, 0.5f), new Vector3(10f, 0f, 8.5f), new Vector3(3f, 0f, 8.5f));
            BuildGhost("Ghost_B", new Vector3(3f, 0f, 0.5f), 90f, routeB);

            BuildGhost("Ghost_Guard (NW)", new Vector3(-3f, 0f, 7f), 200f, null);

            // Watcher in the south hall's east end, overlooking the east doorway and the lit table.
            BuildGargoyle(new Vector3(11f, 0f, -3f), 225f);

            EditorSceneManager.SaveScene(scene, k_ScenePath);
            Debug.Log($"[Ashcombe] AI test scene saved to {k_ScenePath}. Press Play. F1 toggles ghost labels.");
        }

        // ---------- Layout ----------

        static void BuildLayout()
        {
            var root = new GameObject("Layout").transform;
            var B = (System.Func<string, Vector3, Vector3, GameObject>)((n, p, s) => TestSceneBuilder.Block(n, root, p, s, k_Wall));

            TestSceneBuilder.Block("Floor", root, new Vector3(0f, -0.05f, 0f), new Vector3(24f, 0.1f, 20f), new Color(0.25f, 0.22f, 0.2f));
            TestSceneBuilder.Block("Ceiling", root, new Vector3(0f, k_H + 0.05f, 0f), new Vector3(24f, 0.1f, 20f), new Color(0.15f, 0.14f, 0.14f));

            // Outer walls
            B("Wall_N", new Vector3(0f, k_H / 2f, 10f), new Vector3(24f, k_H, 0.3f));
            B("Wall_S", new Vector3(0f, k_H / 2f, -10f), new Vector3(24f, k_H, 0.3f));
            B("Wall_E", new Vector3(12f, k_H / 2f, 0f), new Vector3(0.3f, k_H, 20f));
            B("Wall_W", new Vector3(-12f, k_H / 2f, 0f), new Vector3(0.3f, k_H, 20f));

            // South hall / north rooms partition, doorways at x = -6 and x = 6 (1.6 m wide)
            WallX(B, "Partition", -2f, -12f, -6.8f);
            WallX(B, "Partition", -2f, -5.2f, 5.2f);
            WallX(B, "Partition", -2f, 6.8f, 12f);

            // NW / NE divider, doorway at z = 4
            WallZ(B, "Divider", 0f, -2f, 3.2f);
            WallZ(B, "Divider", 0f, 4.8f, 10f);

            // Some cover in the south hall: pillars and a long table to break sight lines.
            B("Pillar_1", new Vector3(-4f, k_H / 2f, -6f), new Vector3(0.6f, k_H, 0.6f));
            B("Pillar_2", new Vector3(4f, k_H / 2f, -6f), new Vector3(0.6f, k_H, 0.6f));
            TestSceneBuilder.Block("Table", root, new Vector3(0f, 0.4f, -8.5f), new Vector3(3f, 0.8f, 1f), new Color(0.3f, 0.2f, 0.12f));
            TestSceneBuilder.Block("Crate_NE", root, new Vector3(6.5f, 0.6f, 4.5f), new Vector3(1.2f, 1.2f, 1.2f), new Color(0.3f, 0.2f, 0.12f));
        }

        static void WallX(System.Func<string, Vector3, Vector3, GameObject> b, string name, float z, float x0, float x1)
            => b($"{name}_{x0:0}_{x1:0}", new Vector3((x0 + x1) / 2f, k_H / 2f, z), new Vector3(x1 - x0, k_H, 0.3f));

        static void WallZ(System.Func<string, Vector3, Vector3, GameObject> b, string name, float x, float z0, float z1)
            => b($"{name}_{z0:0}_{z1:0}", new Vector3(x, k_H / 2f, (z0 + z1) / 2f), new Vector3(0.3f, k_H, z1 - z0));

        static void BuildLights()
        {
            var root = new GameObject("Lights").transform;
            TestSceneBuilder.Candle(root, new Vector3(0f, 0f, -9.3f));   // lit pool on the table, mid patrol A
            TestSceneBuilder.Candle(root, new Vector3(-6.8f, 0f, -2.8f)); // west doorway: lit chokepoint
            TestSceneBuilder.Candle(root, new Vector3(6f, 0f, 9f));       // NE corner on patrol B
            TestSceneBuilder.Candle(root, new Vector3(-4f, 0f, 5f));      // near the NW guard
        }

        static void BuildDoors()
        {
            var root = new GameObject("Doors").transform;
            // Doorways in the partition (z = -2) face north/south; the divider door (x = 0) faces east/west.
            TestSceneBuilder.BuildDoor(root, "Door_West", new Vector3(-6f, 0f, -2f), 0f, 1.6f);
            TestSceneBuilder.BuildDoor(root, "Door_East", new Vector3(6f, 0f, -2f), 0f, 1.6f);
            TestSceneBuilder.BuildDoor(root, "Door_Divider", new Vector3(0f, 0f, 4f), 90f, 1.6f);
        }

        internal static GameObject BuildGargoyle(Vector3 pos, float yaw)
        {
            var go = new GameObject("Gargoyle (Watcher)");
            go.layer = GameLayers.Enemy;
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(k_GargoyleModel);
            if (modelAsset != null)
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, go.transform);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one * (1.3f * CharacterScale.Value);
                TestSceneBuilder.SetLayerRecursive(model, GameLayers.Enemy);
            }

            // Solid statue: blocks the player and sight, but not the NavMesh (Enemy layer is excluded).
            var col = go.AddComponent<CapsuleCollider>();
            col.radius = 0.6f;
            col.height = 2.4f;
            col.center = new Vector3(0f, 1.2f, 0f);

            var eye = new GameObject("EyeLight").AddComponent<Light>();
            eye.transform.SetParent(go.transform, false);
            eye.transform.localPosition = new Vector3(0f, 2.1f, 0.5f);
            eye.type = LightType.Point;
            eye.range = 1.2f;
            eye.intensity = 1.2f;

            var perception = go.AddComponent<GhostPerception>();
            perception.eyeHeight = 2.1f;
            perception.fieldOfView = 70f;
            perception.litViewDistance = 18f;
            perception.darkViewDistance = 3f;
            perception.proximityRadius = 0f;

            var g = go.AddComponent<Gargoyle>();
            g.eyeLight = eye;
            return go;
        }

        static void BuildNavMesh()
        {
            var go = new GameObject("NavMesh");
            var surface = go.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = ~(GameLayers.PlayerMask | GameLayers.EnemyMask | GameLayers.InteractableMask | (1 << 2));
            go.AddComponent<RuntimeNavMeshBaker>();
        }

        // ---------- Ghosts ----------

        internal static PatrolRoute Route(string name, PatrolRoute.Mode mode, params Vector3[] points)
        {
            var go = new GameObject(name);
            var route = go.AddComponent<PatrolRoute>();
            route.mode = mode;
            route.defaultWait = 2.5f;
            for (int i = 0; i < points.Length; i++)
            {
                var p = new GameObject($"WP_{i}").transform;
                p.SetParent(go.transform, false);
                p.position = points[i];
            }
            return route;
        }

        internal static GameObject BuildGhost(string name, Vector3 pos, float yaw, PatrolRoute route)
        {
            var go = new GameObject(name);
            go.layer = GameLayers.Enemy;
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));

            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(k_GhostModel);
            if (modelAsset != null)
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, go.transform);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one * (1.3f * CharacterScale.Value); // same height scale as the player
                TestSceneBuilder.SetLayerRecursive(model, GameLayers.Enemy);

                // No ?? here: in the editor a missing component is a "fake null" object.
                var animator = model.GetComponent<Animator>();
                if (animator == null) animator = model.AddComponent<Animator>();
                animator.applyRootMotion = false;
                var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(k_GhostController);
                if (controller != null) animator.runtimeAnimatorController = controller;
            }
            else
            {
                var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                body.name = "Body";
                Object.DestroyImmediate(body.GetComponent<Collider>());
                body.transform.SetParent(go.transform, false);
                body.transform.localPosition = Vector3.up * 0.9f;
                body.layer = GameLayers.Enemy;
            }

            var col = go.AddComponent<CapsuleCollider>();
            col.radius = 0.45f;
            col.height = 2.55f;
            col.center = new Vector3(0f, 1.275f, 0f);

            var agent = go.AddComponent<NavMeshAgent>();
            agent.radius = 0.45f;
            agent.height = 2.55f;
            agent.speed = 1.2f;
            agent.angularSpeed = 360f;
            agent.acceleration = 10f;
            agent.stoppingDistance = 0.2f;

            go.AddComponent<GhostPerception>();
            go.AddComponent<SuspicionMeter>();
            var brain = go.AddComponent<GhostBrain>();
            brain.route = route;
            go.AddComponent<GhostMemory>();
            go.AddComponent<GhostDebugView>();
            return go;
        }
    }
}
