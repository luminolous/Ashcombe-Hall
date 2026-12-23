using System.Collections.Generic;
using System.Linq;
using Ashcombe.AI;
using Ashcombe.Core;
using Ashcombe.World;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace Ashcombe.Editor
{
    /// <summary>
    /// The Effigy: zombie figures placed by the team stand frozen as statues; after 5 minutes one of them wakes as a
    /// blind mob that hunts by sound and has no patrol route (it roams toward what it last heard).
    /// Setup step: freezes every Zombie prefab placed in the main map, then creates (once) the awakener + mob under the
    /// enemies root and refreshes its statue list each run.
    /// </summary>
    public static class EffigyBuilder
    {
        /// <summary>Statue prefabs found in the map: the Mutant (since 2026-10-25) and the original zombies.</summary>
        internal static IEnumerable<string> StatuePrefabs => k_StatuePrefabs.Append(MutantSetup.MutantPrefab);

        static readonly string[] k_StatuePrefabs =
        {
            "Assets/Zombie/Prefabs/Zombie1.prefab",
            "Assets/Zombie/Prefabs/Zombie2.prefab",
            "Assets/Zombie/Prefabs/Zombie3.prefab",
        };
        const string k_MobModel = "Assets/Zombie/Prefabs/Zombie1.prefab";
        const string k_ControllerPath = "Assets/_Project/Art/Animations/Effigy.controller";
        const string k_ClipDir = "Assets/Zombie/Animations/";
        const string k_AwakenerName = "Effigy Awakening";

        internal static void Ensure(Scene scene, Transform enemiesRoot, System.Func<string, IEnumerable<GameObject>> instancesOf,
            List<string> log)
        {
            var statues = StatuePrefabs.SelectMany(instancesOf).Distinct().ToList();
            foreach (var s in statues) MakeStatue(s);

            var awakener = enemiesRoot.GetComponentInChildren<EffigyAwakener>(true);
            if (statues.Count == 0)
            {
                log.Add(awakener != null
                    ? "!! Effigy: no Zombie statues left in the map; it will wake at its own spot."
                    : "Effigy: no Zombie statues in the map yet (drop Assets/Zombie/Prefabs/Zombie1-3 into the statue room, then re-run).");
                if (awakener == null) return;
            }

            if (awakener == null)
            {
                var go = new GameObject(k_AwakenerName);
                go.transform.SetParent(enemiesRoot, false);
                Undo.RegisterCreatedObjectUndo(go, "Create Effigy awakener");
                awakener = go.AddComponent<EffigyAwakener>();

                var mob = Build();
                mob.transform.SetParent(go.transform, false);
                mob.SetActive(false);
                awakener.effigy = mob.GetComponent<GhostBrain>();
                log.Add("Effigy: created (blind, hunts by sound, roams with no route).");
            }

            Undo.RecordObject(awakener, "Refresh statues");
            awakener.statues = statues;
            if (statues.Count > 0)
            {
                Vector3 c = statues.Aggregate(Vector3.zero, (a, s) => a + s.transform.position) / statues.Count;
                Undo.RecordObject(awakener.transform, "Centre awakener");
                awakener.transform.position = c;
            }
            log.Add($"Effigy: {statues.Count} statue(s); one wakes after {awakener.wakeAfterSeconds / 60f:0.#} min.");
        }

        /// <summary>
        /// Lays out the hall of figures: <paramref name="count"/> zombie statues in two staggered rows along the room's long
        /// axis, facing the aisle, leaving the middle walkable. Skipped if statues already exist (the team may move them).
        /// </summary>
        internal static void PlaceStatues(Scene scene, string roomName, System.Func<string, IEnumerable<GameObject>> instancesOf,
            List<string> log, int count = 5)
        {
            if (k_StatuePrefabs.SelectMany(instancesOf).Any())
            {
                log.Add("Statues: already in the map; none added.");
                return;
            }

            var room = scene.GetRootGameObjects().FirstOrDefault(g => g.name.Trim() == roomName.Trim());
            if (room == null)
            {
                log.Add($"!! Statues: room '{roomName}' not found.");
                return;
            }

            var rs = room.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) { log.Add($"!! Statues: '{roomName}' has no geometry."); return; }
            Bounds b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);

            bool alongX = b.size.x >= b.size.z;
            Vector3 axis = alongX ? Vector3.right : Vector3.forward;
            Vector3 side = alongX ? Vector3.forward : Vector3.right;
            float length = alongX ? b.size.x : b.size.z;
            float width = alongX ? b.size.z : b.size.x;
            Vector3 centre = new Vector3(b.center.x, b.min.y, b.center.z);
            float sideOffset = width >= 5f ? width * 0.5f - 1.6f : 0f;

            var parent = new GameObject("Effigy Statues");
            SceneManager.MoveGameObjectToScene(parent, scene);
            Undo.RegisterCreatedObjectUndo(parent, "Create statues");
            parent.transform.position = centre;

            var rng = new System.Random(1871);
            for (int i = 0; i < count; i++)
            {
                float t = (i + 1f) / (count + 1f) - 0.5f;
                float sign = i % 2 == 0 ? 1f : -1f;
                Vector3 pos = centre + axis * t * Mathf.Max(0f, length - 3f) + side * sign * sideOffset;
                if (Physics.Raycast(pos + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 6f, ~(GameLayers.PlayerMask | GameLayers.EnemyMask | GameLayers.InteractableMask), QueryTriggerInteraction.Ignore))
                    pos.y = hit.point.y;

                Vector3 face = sideOffset > 0f ? -side * sign : -axis;
                float yaw = Quaternion.LookRotation(face).eulerAngles.y + (float)(rng.NextDouble() * 40.0 - 20.0);

                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_StatuePrefabs[i % k_StatuePrefabs.Length]);
                if (prefab == null) continue;
                var statue = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.transform);
                statue.name = $"Statue_{i + 1}";
                statue.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
                statue.transform.localScale = Vector3.one * CharacterScale.Value;
            }
            log.Add($"Statues: {count} placed in '{roomName.Trim()}' (two rows facing the aisle) under 'Effigy Statues'.");
        }

        /// <summary>Freeze a placed zombie: hold its idle pose, block the player, never move.</summary>
        static void MakeStatue(GameObject s)
        {
            if (s.GetComponent<FrozenStatue>() == null) Undo.AddComponent<FrozenStatue>(s);
            if (s.GetComponentInChildren<Collider>() == null)
            {
                var col = Undo.AddComponent<CapsuleCollider>(s);
                Bounds b = new Bounds(s.transform.position, Vector3.zero);
                foreach (var r in s.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                Vector3 lossy = s.transform.lossyScale;
                col.height = b.size.y / Mathf.Max(0.01f, lossy.y);
                col.radius = Mathf.Min(b.size.x, b.size.z) * 0.35f / Mathf.Max(0.01f, lossy.x);
                col.center = new Vector3(0f, col.height / 2f, 0f);
            }
        }

        /// <summary>The live mob: Zombie model at character scale, blind perception, roaming brain.</summary>
        static GameObject Build()
        {
            var go = new GameObject("Effigy (Zombie)");
            go.layer = GameLayers.Enemy;

            var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(k_MobModel); // MutantSetup.Upgrade swaps in the Mutant
            if (modelAsset != null)
            {
                var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, go.transform);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one * CharacterScale.Value;
                TestSceneBuilder.SetLayerRecursive(model, GameLayers.Enemy);
                foreach (var c in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);

                var animator = model.GetComponentInChildren<Animator>();
                if (animator == null) animator = model.AddComponent<Animator>();
                animator.applyRootMotion = false;
                animator.runtimeAnimatorController = GetOrCreateController();
            }

            var col = go.AddComponent<CapsuleCollider>();
            col.radius = 0.45f;
            col.height = 2.7f;
            col.center = new Vector3(0f, 1.35f, 0f);

            var agent = go.AddComponent<NavMeshAgent>();
            agent.radius = 0.45f;
            agent.height = 2.6f;
            agent.angularSpeed = 300f;
            agent.acceleration = 10f;
            agent.stoppingDistance = 0.3f;

            // Blind: no sight at all, only touch range; hears 1.5x further and through walls a bit better.
            var p = go.AddComponent<GhostPerception>();
            p.litViewDistance = 0f;
            p.darkViewDistance = 0f;
            p.fieldOfView = 30f;
            p.proximityRadius = 2f;
            p.hearingMultiplier = 2f; // owner 2026-10-21 (was 1.5)
            p.wallMuffling = 0.75f;

            // Sound alone can start a chase (it has nothing else to go on).
            var s = go.AddComponent<SuspicionMeter>();
            s.noiseCap = SuspicionMeter.Max;
            s.footstepGain = 30f;

            var brain = go.AddComponent<GhostBrain>();
            brain.roam = true;
            brain.patrolSpeed = 1.5f;
            brain.investigateSpeed = 4.2f; // owner: runs to what it hears (still slower than a running player)
            brain.searchSpeed = 2.2f;
            brain.returnSpeed = 1.8f;
            brain.chaseSpeed = 4.2f;     // slower than a running player (6.3), faster than walking (3.0)
            brain.alertRunSpeed = 4.2f;
            brain.stareTime = 0.8f;
            brain.catchDistance = 1.6f;

            go.AddComponent<MobAnimator>();
            go.AddComponent<GhostDebugView>();
            return go;
        }

        /// <summary>Speed blend tree (idle / walk / run, in-place clips) + Attack trigger.</summary>
        internal static RuntimeAnimatorController GetOrCreateController()
        {
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(k_ControllerPath);
            if (existing != null) return existing;

            DoorTools.EnsureFolder("Assets/_Project/Art/Animations");
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(k_ControllerPath);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);

            var sm = ctrl.layers[0].stateMachine;
            var loco = ctrl.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(Clip("Z_Idle"), 0f);
            tree.AddChild(Clip("Z_Walk_InPlace"), 1.2f);
            tree.AddChild(Clip("Z_Run_InPlace"), 3f);
            sm.defaultState = loco;

            var attack = sm.AddState("Attack");
            attack.motion = Clip("Z_Attack");
            var toAttack = sm.AddAnyStateTransition(attack);
            toAttack.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            toAttack.duration = 0.1f;

            AssetDatabase.SaveAssets();
            return ctrl;
        }

        static AnimationClip Clip(string name) => AssetDatabase.LoadAssetAtPath<AnimationClip>($"{k_ClipDir}{name}.anim");
    }
}
