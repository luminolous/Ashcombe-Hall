using System.Collections.Generic;
using System.Linq;
using Ashcombe.AI;
using Ashcombe.Core;
using Ashcombe.Player;
using Ashcombe.World;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace Ashcombe.Editor
{
    /// <summary>
    /// Wires the game systems into the main map (Ashcombe.unity). Re-runnable: everything it creates lives under
    /// one generated root, and its edits to hand-made objects (deactivated originals, light shadows) are recorded
    /// and reverted before regenerating. The player is created once and then left where the team puts it.
    ///
    /// Steps: player at the Foyer, ceiling over every floor, wardrobes → HidingSpot, candlesticks → CandleLight,
    /// bottles → Throwable, point-light shadows off, NavMesh bake (saved asset), then ghosts with patrol routes
    /// (Kitchen, Dining, Bedroom), Eleanor in the Bathroom and a Watcher in the main corridor.
    ///
    /// Batch: Unity -batchmode -quit -projectPath ... -executeMethod Ashcombe.Editor.MainSceneSetup.RunBatch
    /// </summary>
    public static class MainSceneSetup
    {
        const string k_ScenePath = "Assets/_3DStealthGame/Scenes/Ashcombe.unity";
        const string k_RootName = "_Ashcombe Systems (Generated)";
        const string k_WingRootName = "Ritual Wing (Generated)";
        /// <summary>Ghosts, routes and Watchers. Created once, then kept: the team moves/deletes them by hand.</summary>
        const string k_EnemiesRootName = "_Ashcombe Enemies";
        const string k_PlayerPrefab = "Assets/_Project/Prefabs/Player.prefab";
        const string k_NavMeshAsset = "Assets/_Project/Data/NavMesh_Ashcombe.asset";

        const string k_Wardrobe = "Assets/_3DStealthGame/Prefabs/Environment/Decorations/Bedroom/Wardrobe.prefab";
        const string k_Candle = "Assets/_3DStealthGame/Prefabs/Environment/Decorations/Diningroom/Candlestick.prefab";
        const string k_Bottle = "Assets/_3DStealthGame/Prefabs/Environment/Decorations/Kitchen/Bottle.prefab";
        const string k_CeilingMaterial = "Assets/_3DStealthGame/Art/Materials/Wallls/Black.mat";

        const string k_Foyer = "Room_Start";
        const string k_Corridor = "Room 3 x 12";
        const string k_Bathroom = "Room_Bathroom";
        const string k_StatueRoom = "Room 3 x 4";

        const float k_CeilingCell = 0.5f;

        static readonly List<string> s_Log = new List<string>();
        static bool s_RebuildRoutes, s_PlaceStatues;

        // ---------- Entry points ----------

        [MenuItem("Ashcombe/Setup Main Scene (open scene)")]
        static void RunMenu()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!EditorUtility.DisplayDialog("Setup Main Scene",
                    $"Wire player, ceiling, interactables, NavMesh and enemies into '{scene.name}'?\n\n" +
                    "A previous run is reverted first. Save the scene afterwards.", "Run", "Cancel"))
                return;
            s_Log.Clear();
            Run(scene, resetPlayer: false, ceiling: true);
        }

        /// <summary>Batch-mode entry: opens the main scene, runs, saves. Flags: -resetPlayer, -noCeiling.</summary>
        public static void RunBatch()
        {
            var args = System.Environment.GetCommandLineArgs();
            var scene = EditorSceneManager.OpenScene(k_ScenePath, OpenSceneMode.Single);
            s_Log.Clear();
            s_RebuildRoutes = args.Contains("-rebuildRoutes");
            s_PlaceStatues = args.Contains("-placeStatues");
            Run(scene, args.Contains("-resetPlayer"), !args.Contains("-noCeiling"), args.Contains("-resetEnemies"));
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[Ashcombe Setup] Scene saved.");
        }

        /// <summary>
        /// After the team scales rooms up: props back to a uniform 1.5x, working doors rebuilt, player prefab and
        /// Ritual Wing regenerated at the character scale, then the full setup (player re-placed, no ceiling).
        /// </summary>
        public static void RunRescaleBatch()
        {
            var scene = EditorSceneManager.OpenScene(k_ScenePath, OpenSceneMode.Single);
            s_Log.Clear();

            RoomPropRescaler.Run(scene, s_Log);
            DoorTools.RebuildDoorsFromPropContainers(scene, s_Log);

            PlayerPrefabBuilder.Build();
            RitualWingBuilder.BuildInScene(scene);
            s_Log.Add("Player prefab and Ritual Wing rebuilt at character scale.");

            Run(scene, resetPlayer: true, ceiling: false);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[Ashcombe Setup] Scene saved.");
        }

        static void Run(Scene scene, bool resetPlayer, bool ceiling, bool resetEnemies = false)
        {
            Undo.SetCurrentGroupName("Setup Main Scene");
            int group = Undo.GetCurrentGroup();

            SetupFixes.AdoptLockedDoors(scene, k_RootName, s_Log);
            Cleanup(scene);
            Physics.SyncTransforms();

            var root = new GameObject(k_RootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            Undo.RegisterCreatedObjectUndo(root, "Create systems root");
            var record = root.AddComponent<GeneratedSetupRecord>();

            var excluded = new List<Transform> { root.transform };
            var wing = FindRoot(scene, k_WingRootName);
            if (wing != null) excluded.Add(wing.transform);
            var enemies = FindRoot(scene, k_EnemiesRootName);
            if (enemies != null) excluded.Add(enemies.transform);
            var story = SetupFixes.StoryRoot(scene);
            excluded.Add(story);

            RemoveStackedDuplicates(scene, excluded);
            var player = EnsurePlayer(scene, record, excluded, resetPlayer);
            if (player != null) excluded.Add(player.transform);
            SetupFixes.LiftSunkenRooms(scene, excluded, s_Log);
            Physics.SyncTransforms();

            if (ceiling) BuildCeiling(scene, root.transform, excluded);
            else s_Log.Add("Ceiling skipped (-noCeiling).");
            SetupFixes.ApplyMood(scene, s_Log);
            ConvertWardrobes(scene, root.transform, excluded);
            ConvertCandles(scene, root.transform, excluded);
            ConvertBottles(scene, root.transform, record, excluded);
            SetupFixes.TidyCorridorGapWall(scene, s_Log);
            SetupFixes.EnsureDoorwayBetweenPosts(scene, "Room_Bedroom", "Post (10)", "Post (11)", s_Log);
            StoryAdditions.EnsureStorageMarker(scene, s_Log);
            int doors = DoorTools.RebuildDoors(scene, Child(root.transform, "Doors"), record.deactivated, t => IsExcluded(t, excluded));
            s_Log.Add($"Doors: {doors} working door(s) rebuilt from the tutorial doors in the map.");
            DisableLightShadows(scene, record, excluded);

            if (resetEnemies && enemies != null)
            {
                excluded.Remove(enemies.transform);
                Undo.DestroyObjectImmediate(enemies);
                enemies = null;
                s_Log.Add("Enemies removed (-resetEnemies).");
            }
            if (enemies == null)
            {
                enemies = new GameObject(k_EnemiesRootName);
                SceneManager.MoveGameObjectToScene(enemies, scene);
                Undo.RegisterCreatedObjectUndo(enemies, "Create enemies root");
                excluded.Add(enemies.transform);
            }

            if (s_PlaceStatues) EffigyBuilder.PlaceStatues(scene, k_StatueRoom, path => InstancesOf(scene, path, excluded), s_Log);

            // Statues need their colliders before the bake (they block like furniture).
            EffigyBuilder.Ensure(scene, enemies.transform, path => InstancesOf(scene, path, excluded), s_Log);
            MutantSetup.Upgrade(scene, s_Log);
            SetupFixes.EnsureStoryItems(scene, story, enemies, player, s_Log);
            SetupFixes.EnsureMusicBox(scene, story, s_Log);
            SetupFixes.EnsureCandleCipher(scene, story, s_Log);
            SetupFixes.EnsureRitualLock(scene, s_Log);
            SetupFixes.EnsureRitualPuzzle(scene, story, s_Log);
            SetupFixes.EnsureFrontDoor(scene, story, player, s_Log);
            SetupFixes.EnsureCollapse(story, s_Log);
            SetupFixes.EnsureAudio(story, s_Log);
            PropUpgrades.Upgrade(scene, s_Log);
            SetupFixes.UnstaticMovers(scene, s_Log);
            SetupFixes.TuneHearing(scene, s_Log);
            StoryAdditions.EnsureSideboard(scene, s_Log);
            StoryAdditions.FitDrawerContents(scene, s_Log);
            StoryAdditions.EnsureStorageProps(scene, s_Log);
            StoryAdditions.EnsureCorridorCrates(scene, s_Log);
            ItemKit.Run(scene, s_Log);

            HouseSolidity.Solidify(scene, s_Log);
            Physics.SyncTransforms();
            BakeNavMesh(scene, root.transform, excluded);
            HouseSolidity.FixHidingSpots(s_Log);
            SetReachabilityReference(scene, player);

            bool hasEnemies = enemies.GetComponentsInChildren<GhostBrain>(true).Any(g => g.GetComponentInParent<EffigyAwakener>(true) == null)
                              || enemies.GetComponentsInChildren<Gargoyle>(true).Length > 0;
            if (!hasEnemies)
            {
                PlaceEnemies(scene, enemies.transform);
            }
            else if (s_RebuildRoutes)
            {
                RebuildDutyRoutes(scene, enemies.transform);
            }
            else
            {
                SnapEnemies(enemies);
            }

            // Locked doors carve the NavMesh only at runtime, so they're built after the bake.
            var locked = SetupFixes.BuildLockedDoors(scene, root.transform, SnapToReachable, s_Log);
            SetupFixes.EnsureEyes(enemies, s_Log);
            SetupFixes.EnsureWatchers(enemies, s_Log);
            StoryAdditions.MatchStorageDoorToBedroom(locked, s_Log);
            StoryAdditions.MoveEyeOutOfStorage(scene, s_Log);
            var bedroomDoor = locked.FirstOrDefault(kv => kv.Key.keyId == "BedroomKey").Value;
            SetupFixes.ConfineEleanor(scene, enemies, bedroomDoor, SnapToReachable, s_Log);
            SetupFixes.DisableBrokenFlickers(scene, s_Log);
            // The owner set the lamps by hand (2026-10-26): no re-dealing of flicker / steady on setup runs any more.
            // (SetupFixes.MixLampFlickerBatch still exists for a deliberate re-deal.)
            SetupFixes.BuildHealingSpirit(scene, root.transform, s_Log);
            SetupFixes.BuildHUD(root.transform, s_Log);
            SetupFixes.FixZombieMaterials(
                EffigyBuilder.StatuePrefabs.SelectMany(p => InstancesOf(scene, p, excluded))
                    .Concat(enemies.GetComponentsInChildren<EffigyAwakener>(true).Select(a => a.gameObject)), s_Log);

            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[Ashcombe Setup] Done.\n  " + string.Join("\n  ", s_Log));
        }

        // ---------- Cleanup ----------

        static void Cleanup(Scene scene)
        {
            var old = FindRoot(scene, k_RootName);
            if (old == null) return;

            var rec = old.GetComponent<GeneratedSetupRecord>();
            if (rec != null)
            {
                foreach (var go in rec.deactivated)
                {
                    if (go == null) continue;
                    Undo.RecordObject(go, "Restore");
                    go.SetActive(true);
                }
                for (int i = 0; i < rec.lights.Count; i++)
                {
                    if (rec.lights[i] == null) continue;
                    Undo.RecordObject(rec.lights[i], "Restore");
                    rec.lights[i].shadows = rec.originalShadows[i];
                }
            }

            // Enemies used to live under the generated root; keep the team's edits by moving them out once.
            if (FindRoot(scene, k_EnemiesRootName) == null)
            {
                var keep = new[] { "Ghosts", "Patrol Routes" }.Select(n => old.transform.Find(n)).Where(t => t != null).ToList();
                if (keep.Count > 0)
                {
                    var enemiesRoot = new GameObject(k_EnemiesRootName);
                    SceneManager.MoveGameObjectToScene(enemiesRoot, scene);
                    Undo.RegisterCreatedObjectUndo(enemiesRoot, "Create enemies root");
                    foreach (var t in keep) Undo.SetTransformParent(t, enemiesRoot.transform, "Keep enemies");
                    s_Log.Add($"Kept existing ghosts/routes (moved to '{k_EnemiesRootName}').");
                }
            }

            if (rec != null && rec.createdPlayer != null &&
                (rec.createdPlayer.transform.position - rec.playerSpawn).sqrMagnitude < 0.01f)
                Undo.DestroyObjectImmediate(rec.createdPlayer);

            Undo.DestroyObjectImmediate(old);
            s_Log.Add("Reverted previous run.");
        }

        // ---------- Duplicates ----------

        /// <summary>
        /// Batch: only the merge clean-up (copies stacked in place, including the generated root itself), keeping
        /// the owner's saved edits everywhere else.
        /// </summary>
        public static void RemoveDuplicatesBatch()
        {
            s_Log.Clear();
            var scene = EditorSceneManager.OpenScene(k_ScenePath);
            var excluded = new List<Transform> { SetupFixes.StoryRoot(scene) };
            foreach (var n in new[] { k_WingRootName, k_EnemiesRootName })
            {
                var r = FindRoot(scene, n);
                if (r != null) excluded.Add(r.transform);
            }
            RemoveStackedDuplicates(scene, excluded);
            if (s_Log.Count == 0) s_Log.Add("No duplicates.");
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Ashcombe Setup] Duplicates:\n  " + string.Join("\n  ", s_Log));
        }

        /// <summary>
        /// Scene merges have left exact copies of props stacked on top of each other (5 bottles in one spot, 5 candles
        /// in one holder: snuffing one leaves the others burning). Keep the first of every group of prefab instances with
        /// the same source, parent and transform; delete the rest.
        /// </summary>
        static void RemoveStackedDuplicates(Scene scene, List<Transform> excluded)
        {
            // 1) Whole root groups duplicated in place (e.g. five "Room_Kitchen Props"): same name + same transform.
            int groupsRemoved = 0;
            foreach (var group in scene.GetRootGameObjects()
                         .Where(g => !IsExcluded(g.transform, excluded) && !PrefabUtility.IsAnyPrefabInstanceRoot(g))
                         .GroupBy(g => $"{g.name}|{g.transform.position.x:F2},{g.transform.position.y:F2},{g.transform.position.z:F2}")
                         .Where(gr => gr.Count() > 1))
            {
                var copies = group.ToList();
                var sigs = copies.Select(Signature).ToList();
                // Keep the copy someone edited (its content differs from the others), else the first.
                int keep = 0;
                for (int i = 0; i < copies.Count; i++)
                    if (sigs.Count(x => x == sigs[i]) == 1) { keep = i; break; }
                bool allSame = sigs.Distinct().Count() == 1;
                for (int i = 0; i < copies.Count; i++)
                {
                    if (i == keep) continue;
                    Undo.DestroyObjectImmediate(copies[i]);
                    groupsRemoved++;
                }
                s_Log.Add($"!! '{group.First().name}' existed {copies.Count}x in the same spot; kept one" +
                          (allSame ? " (all copies identical)." : " (kept the copy whose contents differ; check it)."));
            }

            var seen = new Dictionary<string, GameObject>();
            var extras = new List<GameObject>();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var go = t.gameObject;
                if (go.scene != scene || IsExcluded(t, excluded) || !PrefabUtility.IsOutermostPrefabInstanceRoot(go)) continue;
                if (go.GetComponent<PlayerController>() != null) continue; // handled by EnsurePlayer
                var src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(go);
                if (src == null) continue;

                Vector3 p = t.position, e = t.eulerAngles, sc = t.lossyScale;
                string key = $"{AssetDatabase.GetAssetPath(src)}|{(t.parent != null ? t.parent.GetInstanceID() : 0)}|" +
                             $"{p.x:F2},{p.y:F2},{p.z:F2}|{e.x:F0},{e.y:F0},{e.z:F0}|{sc.x:F2},{sc.y:F2},{sc.z:F2}";
                if (seen.ContainsKey(key)) extras.Add(go);
                else seen[key] = go;
            }

            foreach (var go in extras) Undo.DestroyObjectImmediate(go);
            if (extras.Count > 0)
                s_Log.Add($"!! Removed {extras.Count} stacked duplicate prop(s) (exact copies in the same spot, likely from scene merges).");
        }

        /// <summary>Content fingerprint of a group: child names and local transforms.</summary>
        static string Signature(GameObject root)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                Vector3 p = t.localPosition, e = t.localEulerAngles;
                sb.Append(t.name).Append(':').Append($"{p.x:F2},{p.y:F2},{p.z:F2},{e.y:F0}").Append(t.gameObject.activeSelf ? '1' : '0').Append(';');
            }
            return sb.ToString();
        }

        // ---------- Player ----------

        static GameObject EnsurePlayer(Scene scene, GeneratedSetupRecord record, List<Transform> excluded, bool reset)
        {
            // Prefer the active player: duplicates (inactive copies from edits/merges) must never steal the camera.
            var all = Object.FindObjectsByType<PlayerController>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(p => p.gameObject.scene == scene).ToList();
            var existing = all.FirstOrDefault(p => p.gameObject.activeInHierarchy);
            if (existing == null) existing = all.FirstOrDefault();
            // Duplicated copies of our Player prefab (edits/merges) all take input at once: keep one, remove the rest.
            int removed = 0;
            foreach (var extra in all)
            {
                if (extra == existing) continue;
                var src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(extra.gameObject);
                if (src != null && AssetDatabase.GetAssetPath(src) == k_PlayerPrefab && PrefabUtility.IsAnyPrefabInstanceRoot(extra.gameObject))
                {
                    Undo.DestroyObjectImmediate(extra.gameObject);
                    removed++;
                }
                else
                {
                    Undo.RecordObject(extra.gameObject, "Disable extra player");
                    extra.gameObject.SetActive(false);
                }
            }
            if (all.Count > 1)
                s_Log.Add($"!! Found {all.Count} players; kept one, removed {removed} duplicate Player prefab copies" +
                          (all.Count - 1 - removed > 0 ? $", disabled {all.Count - 1 - removed} other(s)." : "."));
            GameObject player = existing != null ? existing.gameObject : null;
            if (player != null && !player.activeSelf)
            {
                Undo.RecordObject(player, "Activate player");
                player.SetActive(true);
            }

            // Batch flag -resetPlayer: put the player back at the Foyer spawn.
            if (player != null && reset)
            {
                Undo.DestroyObjectImmediate(player);
                player = null;
                s_Log.Add("Existing player removed (-resetPlayer).");
            }

            if (player == null)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_PlayerPrefab);
                if (prefab == null)
                {
                    s_Log.Add($"!! {k_PlayerPrefab} missing; run Ashcombe > Create Player Prefab. No player placed.");
                    return null;
                }

                player = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                Undo.RegisterCreatedObjectUndo(player, "Create player");

                var foyer = FindRoot(scene, k_Foyer);
                var corridor = FindRoot(scene, k_Corridor);
                // Room prefabs pivot at their centre; their renderer bounds can include neighbouring pieces.
                Vector3 pos = foyer != null ? FloorPoint(foyer.transform.position) : Vector3.zero;
                Vector3 face = corridor != null ? GetBounds(corridor).center - pos : Vector3.forward;
                face.y = 0f;
                player.transform.SetPositionAndRotation(pos + Vector3.up * 0.05f,
                    Quaternion.LookRotation(face.sqrMagnitude > 0.01f ? face : Vector3.forward));
                record.createdPlayer = player;
                record.playerSpawn = player.transform.position;
                s_Log.Add($"Player placed in the Foyer at {player.transform.position}.");
            }
            else
            {
                s_Log.Add("Player already in scene; left where it is.");
            }

            // The player's own camera must be on (an older run may have switched it off).
            foreach (var own in player.GetComponentsInChildren<Camera>(true))
                if (!own.gameObject.activeSelf)
                {
                    Undo.RecordObject(own.gameObject, "Enable player camera");
                    own.gameObject.SetActive(true);
                }

            // One camera / listener: the player's.
            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (cam.gameObject.scene != scene || cam.transform.IsChildOf(player.transform)) continue;
                Undo.RecordObject(cam.gameObject, "Disable scene camera");
                cam.gameObject.SetActive(false);
                record.deactivated.Add(cam.gameObject);
                s_Log.Add($"Disabled scene camera '{cam.name}'.");
            }

            return player;
        }

        // ---------- Ceiling ----------

        static void BuildCeiling(Scene scene, Transform root, List<Transform> excluded)
        {
            var floors = new List<Bounds>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (r.gameObject.scene != scene || IsExcluded(r.transform, excluded)) continue;
                Bounds b = r.bounds;
                if (b.size.y > 0.02f || b.max.y > 1.2f || b.size.x * b.size.z < 1.5f) continue; // flat, low, large = floor (not rugs)
                floors.Add(b);
            }

            if (floors.Count == 0)
            {
                s_Log.Add("!! No floors found; ceiling skipped.");
                return;
            }

            // Walls in the map are scaled (rooms ~1.94x tall): measure them, not the tutorial prefab.
            var wallHeights = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(r => r.gameObject.scene == scene && !IsExcluded(r.transform, excluded) && r.name.StartsWith("Wall_") && r.bounds.size.y > 2f)
                .Select(r => r.bounds.size.y).OrderBy(h => h).ToList();
            float wallHeight = wallHeights.Count > 0 ? wallHeights[wallHeights.Count / 2] : RitualWingBuilder.MeasureWall().height;

            // Rasterise floor footprints into half-metre cells, each at its own floor height.
            var cells = new Dictionary<Vector2Int, float>();
            foreach (var b in floors)
            {
                int x0 = Mathf.FloorToInt(b.min.x / k_CeilingCell), x1 = Mathf.CeilToInt(b.max.x / k_CeilingCell);
                int z0 = Mathf.FloorToInt(b.min.z / k_CeilingCell), z1 = Mathf.CeilToInt(b.max.z / k_CeilingCell);
                for (int x = x0; x < x1; x++)
                for (int z = z0; z < z1; z++)
                {
                    var c = new Vector2Int(x, z);
                    float top = b.max.y;
                    if (!cells.TryGetValue(c, out float cur) || top > cur) cells[c] = top;
                }
            }

            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            foreach (var kv in cells)
            {
                float x = kv.Key.x * k_CeilingCell, z = kv.Key.y * k_CeilingCell, y = kv.Value + wallHeight;
                int i = verts.Count;
                verts.Add(new Vector3(x, y, z));
                verts.Add(new Vector3(x, y, z + k_CeilingCell));
                verts.Add(new Vector3(x + k_CeilingCell, y, z + k_CeilingCell));
                verts.Add(new Vector3(x + k_CeilingCell, y, z));
                for (int k = 0; k < 4; k++) uvs.Add(new Vector2(verts[i + k].x, verts[i + k].z) * 0.5f);
                tris.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 }); // facing down
            }

            var mesh = new Mesh { name = "MainMap_Ceiling", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            const string dir = "Assets/_Project/Art/Meshes/Generated";
            DoorTools.EnsureFolder(dir);
            string path = $"{dir}/{mesh.name}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);

            var go = new GameObject("Ceiling");
            go.transform.SetParent(root, false);
            go.isStatic = true;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided; // keeps the moon out (faces point down)
            var mat = RitualWingBuilder.Tiled(AssetDatabase.LoadAssetAtPath<Material>(k_CeilingMaterial), "MainMap_Ceiling");
            if (mat != null) mr.sharedMaterial = mat;
            go.AddComponent<MeshCollider>().sharedMesh = mesh; // faces down: stops a jump from a table

            s_Log.Add($"Ceiling: {cells.Count} cells over {floors.Count} floor pieces, {wallHeight:0.00} m above each floor.");
        }

        // ---------- Interactables ----------

        static void ConvertWardrobes(Scene scene, Transform root, List<Transform> excluded)
        {
            var parent = Child(root, "Hiding Spots");
            int n = 0;
            foreach (var w in InstancesOf(scene, k_Wardrobe, excluded))
            {
                Bounds b = GetBounds(w);
                bool wideAlongX = b.size.x >= b.size.z;
                float width = wideAlongX ? b.size.x : b.size.z;
                float depth = wideAlongX ? b.size.z : b.size.x;

                // The opening faces the side with more free space (the back is against a wall).
                Vector3 axis = wideAlongX ? Vector3.forward : Vector3.right;
                Vector3 front = FreeSpace(b, axis) >= FreeSpace(b, -axis) ? axis : -axis;

                var spotGo = new GameObject($"HidingSpot ({w.name})");
                spotGo.transform.SetParent(parent, false);
                spotGo.transform.SetPositionAndRotation(new Vector3(b.center.x, b.min.y, b.center.z), Quaternion.LookRotation(front));

                var inside = Child(spotGo.transform, "InsidePoint");
                var exit = Child(spotGo.transform, "ExitPoint");
                exit.localPosition = new Vector3(0f, 0f, depth / 2f + 0.6f);

                var zone = new GameObject("InteractZone");
                zone.layer = GameLayers.Interactable;
                zone.transform.SetParent(spotGo.transform, false);
                var box = zone.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.center = new Vector3(0f, b.size.y / 2f, 0f);
                box.size = new Vector3(width + 0.3f, b.size.y, depth + 0.4f);

                var spot = spotGo.AddComponent<HidingSpot>();
                spot.insidePoint = inside;
                spot.exitPoint = exit;
                n++;
            }
            s_Log.Add($"Hiding spots: {n} wardrobe(s).");
        }

        static float FreeSpace(Bounds b, Vector3 dir)
        {
            float extent = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(dir.x), 0f, Mathf.Abs(dir.z))));
            Vector3 from = new Vector3(b.center.x, b.min.y + 1f, b.center.z) + dir * (extent + 0.05f);
            int mask = ~(GameLayers.PlayerMask | GameLayers.EnemyMask | GameLayers.InteractableMask);
            return Physics.Raycast(from, dir, out RaycastHit hit, 3f, mask, QueryTriggerInteraction.Ignore) ? hit.distance : 3f;
        }

        static void ConvertCandles(Scene scene, Transform root, List<Transform> excluded)
        {
            var parent = Child(root, "Candles");
            int n = 0;
            int skipped = 0;
            foreach (var c in InstancesOf(scene, k_Candle, excluded))
            {
                // Hidden or mesh-less candlesticks would leave a light switch floating in the air.
                if (!c.GetComponentsInChildren<Renderer>().Any(r => r.enabled && !(r is ParticleSystemRenderer)))
                {
                    skipped++;
                    continue;
                }
                SetupFixes.SettleCandle(c, s_Log);
                BuildCandleController(parent, c);
                n++;
            }
            s_Log.Add($"Candles: {n} lightable (the house starts dark; all must burn for the mirror code)" + (skipped > 0 ? $"; {skipped} hidden one(s) skipped." : "."));
        }

        /// <summary>Lightable controller for one candlestick model: gameplay light, interact zone, CandleLight.</summary>
        internal static CandleLight BuildCandleController(Transform parent, GameObject c)
        {
            Bounds b = GetBounds(c);
            var ctrl = new GameObject($"Candle ({c.name})");
            Undo.RegisterCreatedObjectUndo(ctrl, "Candle");
            ctrl.transform.SetParent(parent, false);
            ctrl.transform.position = new Vector3(b.center.x, b.min.y, b.center.z);

            // A gameplay-strength light on top of the tutorial's tiny one; no shadows (URP shadow atlas).
            var light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(ctrl.transform, false);
            light.transform.position = new Vector3(b.center.x, b.max.y + 0.1f, b.center.z);
            light.type = LightType.Point;
            light.color = new Color(1f, 0.68f, 0.38f);
            light.range = 5.5f;
            light.intensity = 2.4f;
            light.shadows = LightShadows.None;

            var zone = new GameObject("InteractZone");
            zone.layer = GameLayers.Interactable;
            zone.transform.SetParent(ctrl.transform, false);
            var box = zone.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = new Vector3(0f, b.size.y / 2f, 0f);
            box.size = new Vector3(Mathf.Max(0.4f, b.size.x), Mathf.Max(0.6f, b.size.y), Mathf.Max(0.4f, b.size.z));

            var candle = ctrl.AddComponent<CandleLight>();
            var lights = new List<Light>(c.GetComponentsInChildren<Light>(true)) { light };
            candle.lights = lights.ToArray();
            candle.flames = c.GetComponentsInChildren<ParticleSystem>(true).Select(p => p.gameObject).ToArray();
            // Mirror puzzle (owner, 2026-10-20): the house starts dark, the player lights every candle; servants leave them be.
            candle.startsLit = false;
            candle.watched = false;
            return candle;
        }

        /// <summary>
        /// Batch: give lightable controllers to candlesticks placed since the last setup run (e.g. the two on the
        /// dining-room mantel), and switch the existing house candles to the mirror-puzzle defaults. Nothing else.
        /// </summary>
        public static void AddNewCandlesBatch()
        {
            var scene = EditorSceneManager.OpenScene(k_ScenePath, OpenSceneMode.Single);
            s_Log.Clear();
            var root = FindRoot(scene, k_RootName);
            if (root == null) { Debug.LogError("[Ashcombe] Run Setup Main Scene first."); return; }
            var parent = root.transform.Find("Candles") ?? Child(root.transform, "Candles");
            var excluded = new List<Transform> { root.transform };
            foreach (var n in new[] { k_WingRootName, k_EnemiesRootName, "_Ashcombe Story" })
            {
                var r = FindRoot(scene, n);
                if (r != null) excluded.Add(r.transform);
            }
            var existing = Object.FindObjectsByType<CandleLight>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            int added = 0;
            foreach (var c in InstancesOf(scene, k_Candle, excluded))
            {
                if (!c.GetComponentsInChildren<Renderer>().Any(r => r.enabled && !(r is ParticleSystemRenderer))) continue;
                Bounds b = GetBounds(c);
                bool has = existing.Any(e => Vector2.Distance(new Vector2(e.transform.position.x, e.transform.position.z), new Vector2(b.center.x, b.center.z)) < 0.3f);
                if (has) continue;
                BuildCandleController(parent, c);
                s_Log.Add($"New candle '{c.transform.parent?.name}/{c.name}' at ({b.center.x:0.0}, {b.center.z:0.0}) is now lightable.");
                added++;
            }
            foreach (var cl in Object.FindObjectsByType<CandleLight>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!cl.transform.IsChildOf(parent)) continue;
                cl.startsLit = false;
                cl.watched = false;
            }
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[Ashcombe] New candles batch: {added} added.\n  " + string.Join("\n  ", s_Log));
        }

        static void ConvertBottles(Scene scene, Transform root, GeneratedSetupRecord record, List<Transform> excluded)
        {
            var parent = Child(root, "Throwables");
            int n = 0;
            foreach (var bottle in InstancesOf(scene, k_Bottle, excluded))
            {
                if (bottle.GetComponentInParent<Throwable>(true) != null) continue; // already a throwable's model (sideboard, storage)
                var t = TestSceneBuilder.BuildBottle(bottle.transform.position);
                t.transform.SetParent(parent, true);
                t.transform.rotation = Quaternion.Euler(0f, bottle.transform.eulerAngles.y, 0f);

                Undo.RecordObject(bottle, "Hide original bottle");
                bottle.SetActive(false);
                record.deactivated.Add(bottle);
                n++;
            }
            s_Log.Add($"Throwables: {n} bottle(s) replaced (originals deactivated).");
        }

        static void DisableLightShadows(Scene scene, GeneratedSetupRecord record, List<Transform> excluded)
        {
            int n = 0;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (l.gameObject.scene != scene || IsExcluded(l.transform, excluded)) continue;
                if (l.type == LightType.Directional || l.shadows == LightShadows.None) continue;
                record.lights.Add(l);
                record.originalShadows.Add(l.shadows);
                Undo.RecordObject(l, "Disable shadows");
                l.shadows = LightShadows.None;
                n++;
            }
            s_Log.Add($"Lights: shadows turned off on {n} point/spot light(s).");
        }

        // ---------- NavMesh ----------

        /// <summary>
        /// The default Humanoid agent (radius 0.5) can't fit the tutorial's ~1 m doorways, so bake for the ghosts'
        /// actual size. Shared by every NavMesh in the project (test scenes bake with it too).
        /// </summary>
        internal static void EnsureAgentSettings()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/NavMeshAreas.asset");
            if (assets.Length == 0) return;
            var so = new SerializedObject(assets[0]);
            var list = so.FindProperty("m_Settings");
            if (list == null || list.arraySize == 0) return;

            var humanoid = list.GetArrayElementAtIndex(0);
            // Ghosts are 1.5x (radius 0.45); bake slightly tighter so doorways stay open.
            humanoid.FindPropertyRelative("agentRadius").floatValue = 0.4f;
            humanoid.FindPropertyRelative("agentHeight").floatValue = 2.6f;
            humanoid.FindPropertyRelative("agentClimb").floatValue = 0.5f;
            if (so.ApplyModifiedPropertiesWithoutUndo())
                s_Log.Add("NavMesh agent: radius 0.4, height 2.6, step 0.5 (1.5x ghosts).");
            AssetDatabase.SaveAssets();
        }

        /// <summary>Bake again in place (after colliders changed), with the same exclusions as a full setup.</summary>
        internal static void RebakeNavMesh(Scene scene, List<string> log)
        {
            var root = FindRoot(scene, k_RootName);
            if (root == null) { log.Add("!! No generated root: run Setup Main Scene."); return; }
            var old = root.transform.Find("NavMesh");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var excluded = new List<Transform> { root.transform, SetupFixes.StoryRoot(scene) };
            foreach (var n in new[] { k_WingRootName, k_EnemiesRootName })
            {
                var r = FindRoot(scene, n);
                if (r != null) excluded.Add(r.transform);
            }
            var player = Object.FindAnyObjectByType<PlayerController>();
            if (player != null) excluded.Add(player.transform);
            s_Log.Clear();
            BakeNavMesh(scene, root.transform, excluded);
            log.AddRange(s_Log);
        }

        static void BakeNavMesh(Scene scene, Transform root, List<Transform> excluded)
        {
            EnsureAgentSettings();
            var go = new GameObject("NavMesh");
            go.transform.SetParent(root, false);
            var surface = go.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = ~(GameLayers.PlayerMask | GameLayers.EnemyMask | GameLayers.InteractableMask | (1 << 2));
            surface.minRegionArea = 4f; // drop leftover islands

            // Furniture tops (tables, beds, counters) must not become walkable islands where ghosts spawn or get stuck:
            // mark every furniture-sized collider Not Walkable for the bake only. Walls (taller) and floors (thin) stay.
            var temp = new List<NavMeshModifier>();
            var wing = FindRoot(scene, k_WingRootName);
            foreach (var col in Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (col.isTrigger || col.gameObject.scene != scene) continue;
                if (IsExcluded(col.transform, excluded) && (wing == null || !col.transform.IsChildOf(wing.transform))) continue;
                int layer = col.gameObject.layer;
                if (layer == GameLayers.Player || layer == GameLayers.Enemy || layer == GameLayers.Interactable || layer == 2) continue;
                Bounds b = col.bounds;
                if (b.size.y < 0.3f || b.size.y > 3.2f || b.max.y > 3.6f) continue;
                if (col.GetComponent<NavMeshModifier>() != null) continue;
                var m = col.gameObject.AddComponent<NavMeshModifier>();
                m.overrideArea = true;
                m.area = 1; // built-in "Not Walkable"
                temp.Add(m);
            }

            surface.BuildNavMesh();
            foreach (var m in temp) Object.DestroyImmediate(m);
            s_Log.Add($"NavMesh: {temp.Count} furniture collider(s) excluded from walkable area during bake.");

            if (surface.navMeshData != null)
            {
                DoorTools.EnsureFolder("Assets/_Project/Data");
                AssetDatabase.DeleteAsset(k_NavMeshAsset);
                AssetDatabase.CreateAsset(surface.navMeshData, k_NavMeshAsset);
                var tri = NavMesh.CalculateTriangulation();
                var nb = new Bounds(tri.vertices.Length > 0 ? tri.vertices[0] : Vector3.zero, Vector3.zero);
                foreach (var v in tri.vertices) nb.Encapsulate(v);
                s_Log.Add($"NavMesh baked ({tri.vertices.Length} vertices, x {nb.min.x:0}..{nb.max.x:0}, z {nb.min.z:0}..{nb.max.z:0}) → {k_NavMeshAsset}.");
            }
            else
            {
                s_Log.Add("!! NavMesh bake produced no data.");
            }
        }

        // ---------- Enemies ----------

        static void PlaceEnemies(Scene scene, Transform root)
        {
            var ghosts = Child(root, "Ghosts");
            var routes = Child(root, "Patrol Routes");

            foreach (var duty in k_Duties)
            {
                var stops = new List<(Vector3 pos, float wait, string what)>();
                foreach (var (roomName, keywords, wait) in duty.stops)
                    if (FindStop(scene, roomName, keywords, out Vector3 pos, out string what))
                        stops.Add((pos, wait, what));

                if (stops.Count < 2)
                {
                    s_Log.Add($"!! {duty.ghost}: only {stops.Count} duty stop(s) found; no ghost.");
                    continue;
                }

                var route = TestAISceneBuilder.Route($"Route ({duty.ghost})", PatrolRoute.Mode.Loop, stops.Select(x => x.pos).ToArray());
                route.transform.SetParent(routes, true);
                for (int i = 0; i < stops.Count; i++)
                {
                    var wp = route.transform.GetChild(i);
                    wp.name = $"WP_{i} {stops[i].what}";
                    wp.gameObject.AddComponent<PatrolPoint>().wait = stops[i].wait;
                }

                Vector3 look = stops[1].pos - stops[0].pos;
                var g = TestAISceneBuilder.BuildGhost(duty.ghost, stops[0].pos, Quaternion.LookRotation(look).eulerAngles.y, route);
                g.transform.SetParent(ghosts, true);
                s_Log.Add($"{duty.ghost}: duty route {string.Join(" → ", stops.Select(x => x.what))}.");
            }


            var corridor = FindRoot(scene, k_Corridor);
            var foyer = FindRoot(scene, k_Foyer);
            if (corridor != null)
            {
                Bounds b = GetBounds(corridor);
                bool alongX = b.size.x >= b.size.z;
                Vector3 axis = alongX ? Vector3.right : Vector3.forward;
                Vector3 side = alongX ? Vector3.forward : Vector3.right;
                float len = alongX ? b.size.x : b.size.z;
                float width = alongX ? b.size.z : b.size.x;

                Vector3 c = new Vector3(b.center.x, 0f, b.center.z);
                Vector3 endA = c - axis * len / 2f, endB = c + axis * len / 2f;
                Vector3 foyerPos = foyer != null ? foyer.transform.position : endA;
                Vector3 far = (endA - foyerPos).sqrMagnitude > (endB - foyerPos).sqrMagnitude ? endA : endB;
                Vector3 near = far == endA ? endB : endA;

                // A third of the way down from the far end, against one wall, looking back toward the Foyer.
                Vector3 pos = far + (near - far) / 3f + side * (width / 2f - 0.6f);
                if (SnapReachable(pos, out Vector3 gp)) pos = gp;
                Vector3 look = near - far;
                var gargoyle = TestAISceneBuilder.BuildGargoyle(pos, Quaternion.LookRotation(look).eulerAngles.y);
                gargoyle.transform.SetParent(ghosts, true);
                s_Log.Add($"Watcher (gargoyle) in {k_Corridor}, facing the Foyer end.");
            }
        }

        /// <summary>
        /// -rebuildRoutes: keep only the ghosts listed in <see cref="k_Duties"/> (create missing ones), give each a fresh
        /// duty route; remove other patrol ghosts and their routes. Watchers and the Effigy are left alone.
        /// </summary>
        static void RebuildDutyRoutes(Scene scene, Transform enemies)
        {
            var ghostsParent = enemies.Find("Ghosts") ?? Child(enemies, "Ghosts");
            var routesParent = enemies.Find("Patrol Routes") ?? Child(enemies, "Patrol Routes");
            var wanted = new HashSet<string>(k_Duties.Select(d => d.ghost));

            foreach (var g in enemies.GetComponentsInChildren<GhostBrain>(true))
            {
                if (g.GetComponentInParent<EffigyAwakener>(true) != null || wanted.Contains(g.name)) continue;
                if (g.route != null) Undo.DestroyObjectImmediate(g.route.gameObject);
                s_Log.Add($"Removed ghost '{g.name}'.");
                Undo.DestroyObjectImmediate(g.gameObject);
            }

            // Routes nobody walks any more (their ghost was deleted by hand).
            var used = new HashSet<PatrolRoute>(enemies.GetComponentsInChildren<GhostBrain>(true).Select(g => g.route).Where(x => x != null));
            foreach (var orphan in routesParent.GetComponentsInChildren<PatrolRoute>(true))
                if (!used.Contains(orphan) && !k_Duties.Any(d => orphan.name == $"Route ({d.ghost})"))
                {
                    s_Log.Add($"Removed unused route '{orphan.name}'.");
                    Undo.DestroyObjectImmediate(orphan.gameObject);
                }

            foreach (var duty in k_Duties)
            {
                var stops = DutyStops(scene, duty);
                if (stops.Count < 2)
                {
                    s_Log.Add($"!! {duty.ghost}: only {stops.Count} reachable duty stop(s); route unchanged.");
                    continue;
                }

                var ghost = enemies.GetComponentsInChildren<GhostBrain>(true).FirstOrDefault(g => g.name == duty.ghost);
                if (ghost != null && ghost.route != null) Undo.DestroyObjectImmediate(ghost.route.gameObject);

                var route = MakeRoute(duty, stops, routesParent);
                Vector3 look = stops[1].pos - stops[0].pos;
                if (ghost == null)
                {
                    var g = TestAISceneBuilder.BuildGhost(duty.ghost, stops[0].pos, Quaternion.LookRotation(look).eulerAngles.y, route);
                    g.transform.SetParent(ghostsParent, true);
                }
                else
                {
                    Undo.RecordObject(ghost, "Assign route");
                    Undo.RecordObject(ghost.transform, "Move ghost");
                    ghost.route = route;
                    ghost.transform.SetPositionAndRotation(stops[0].pos, Quaternion.LookRotation(look));
                }
                s_Log.Add($"{duty.ghost}: duty route {string.Join(" → ", stops.Select(x => x.what))}.");
            }
        }

        static List<(Vector3 pos, float wait, string what)> DutyStops(Scene scene, Duty duty)
        {
            var stops = new List<(Vector3 pos, float wait, string what)>();
            foreach (var (roomName, keywords, wait) in duty.stops)
            {
                if (!FindStop(scene, roomName, keywords, out Vector3 pos, out string what)) continue;
                if (stops.Count > 0 && (stops[stops.Count - 1].pos - pos).sqrMagnitude < 6.25f) continue; // < 2.5 m apart
                stops.Add((pos, wait, what));
            }
            return stops;
        }

        static PatrolRoute MakeRoute(Duty duty, List<(Vector3 pos, float wait, string what)> stops, Transform parent)
        {
            var route = TestAISceneBuilder.Route($"Route ({duty.ghost})", PatrolRoute.Mode.Loop, stops.Select(x => x.pos).ToArray());
            route.transform.SetParent(parent, true);
            Undo.RegisterCreatedObjectUndo(route.gameObject, "Create route");
            for (int i = 0; i < stops.Count; i++)
            {
                var wp = route.transform.GetChild(i);
                wp.name = $"WP_{i} {stops[i].what}";
                wp.gameObject.AddComponent<PatrolPoint>().wait = stops[i].wait;
            }
            return route;
        }

        // ---------- Duty routes ----------

        /// <summary>One Bound servant and the stops of their eternal chores (room, furniture keywords or null = room centre, wait).</summary>
        struct Duty
        {
            public string ghost;
            public (string room, string[] keywords, float wait)[] stops;
        }

        static readonly Duty[] k_Duties =
        {
            // East half: kitchen, the dining table, down the main corridor and back.
            new Duty
            {
                ghost = "Eye_Kitchen",
                stops = new (string, string[], float)[]
                {
                    ("Room_Kitchen", null, 4f),
                    ("Room_Dinning", new[] { "table" }, 3f),
                    (k_Corridor, null, 2f),
                    ("Room 3 x 12 (3)", null, 2f),
                }
            },
            // West half: shut in the locked bedroom + bath until the door opens (ConfinedPatrol), then this route.
            new Duty
            {
                ghost = "Eye_Bedroom",
                stops = new (string, string[], float)[]
                {
                    ("Room_Bathroom", null, 5f),
                    ("Room_Bedroom", new[] { "bed" }, 3f),
                    (k_StatueRoom, null, 2f),
                    ("Room_Bedroom (1)", new[] { "bed" }, 3f),
                }
            },
            // South: the side room with the tables, the foyer corridor, the foyer.
            new Duty
            {
                ghost = "Eye_Foyer",
                stops = new (string, string[], float)[]
                {
                    ("Room 3 x 12 (2)", null, 3f), // the Watcher corridor: Room 4 x 6 (1) is the locked storage room now
                    ("Room 3 x 12 (1)", null, 2f),
                    (k_Foyer, null, 3f),
                    ("Room 3 x 12 (1)", null, 2f),
                }
            },
        };

        /// <summary>
        /// Walkable point next to the first matching piece of furniture inside the room (nearest the room centre),
        /// or the room centre if no keywords. Searches the room's props container and generated candles.
        /// </summary>
        static bool FindStop(Scene scene, string roomName, string[] keywords, out Vector3 pos, out string what)
        {
            pos = default;
            what = roomName;
            var room = FindRoot(scene, roomName);
            if (room == null) return false;

            Bounds rb = GetBounds(room);
            Vector3 target = new Vector3(rb.center.x, rb.min.y, rb.center.z);

            if (keywords != null)
            {
                Transform best = null;
                float bestD = float.MaxValue;
                foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (t.gameObject.scene != scene || t.root.name == k_WingRootName) continue;
                    // Skip our own generated objects (waypoints...) except the candle controllers, and containers/rooms.
                    if (t.root.name == k_RootName && (t.parent == null || t.parent.name != "Candles")) continue;
                    if (t.root.name == k_EnemiesRootName) continue;
                    if (t.parent == null || t.name.EndsWith(" Props")) continue;
                    var words = Words(t.name);
                    if (!keywords.Any(words.Contains)) continue;
                    Vector3 p = t.position;
                    if (p.x < rb.min.x || p.x > rb.max.x || p.z < rb.min.z || p.z > rb.max.z) continue;
                    float d = (p - rb.center).sqrMagnitude;
                    if (d < bestD) { bestD = d; best = t; }
                }
                if (best == null) return false;
                Bounds fb = GetBounds(best.gameObject);
                target = new Vector3(fb.center.x, rb.min.y, fb.center.z);
                what = best.name;
            }

            return SnapReachable(target, out pos);
        }

        // ---------- Reachability ----------

        static Vector3 s_Reference;
        static bool s_HasReference;

        /// <summary>A walkable point at the player's spawn; everything ghosts use must connect to it.</summary>
        static void SetReachabilityReference(Scene scene, GameObject player)
        {
            s_HasReference = false;
            Vector3 p = player != null ? player.transform.position
                : (FindRoot(scene, k_Foyer) != null ? FindRoot(scene, k_Foyer).transform.position : Vector3.zero);
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 4f, NavMesh.AllAreas))
            {
                s_Reference = hit.position;
                s_HasReference = true;
            }
            else s_Log.Add("!! Player spawn is not on the NavMesh; reachability checks disabled.");
        }

        static bool Reachable(Vector3 p)
        {
            if (!s_HasReference) return true;
            var path = new NavMeshPath();
            return NavMesh.CalculatePath(s_Reference, p, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete;
        }

        /// <summary>Nearest NavMesh point around <paramref name="near"/> that the player's area connects to (never a furniture top).</summary>
        static (bool ok, Vector3 p) SnapToReachable(Vector3 near) => SnapReachable(near, out Vector3 p) ? (true, p) : (false, near);

        static bool SnapReachable(Vector3 near, out Vector3 result)
        {
            float y = s_HasReference ? s_Reference.y : near.y;
            foreach (float r in new[] { 0f, 0.75f, 1.5f, 2.5f, 3.5f, 5f })
            {
                int steps = r == 0f ? 1 : 12;
                for (int i = 0; i < steps; i++)
                {
                    float a = i * Mathf.PI * 2f / steps;
                    var c = new Vector3(near.x + Mathf.Cos(a) * r, y, near.z + Mathf.Sin(a) * r);
                    if (NavMesh.SamplePosition(c, out NavMeshHit hit, 1.5f, NavMesh.AllAreas) && Reachable(hit.position))
                    {
                        result = hit.position;
                        return true;
                    }
                }
            }
            result = near;
            return false;
        }

        /// <summary>Keep the team's ghosts and routes, only move anything standing off the reachable floor back onto it.</summary>
        static void SnapEnemies(GameObject enemies)
        {
            int moved = 0, lost = 0;
            var points = new List<Transform>();
            points.AddRange(enemies.GetComponentsInChildren<GhostBrain>(true)
                .Where(g => g.GetComponentInParent<EffigyAwakener>(true) == null) // the Effigy appears at a statue later
                .Select(g => g.transform));
            foreach (var route in enemies.GetComponentsInChildren<PatrolRoute>(true))
                foreach (Transform wp in route.transform) points.Add(wp);

            foreach (var t in points)
            {
                if (NavMesh.SamplePosition(t.position, out NavMeshHit h, 0.4f, NavMesh.AllAreas) && Reachable(h.position)) continue;
                if (SnapReachable(t.position, out Vector3 p))
                {
                    Undo.RecordObject(t, "Snap to floor");
                    t.position = p;
                    moved++;
                }
                else lost++;
            }

            int ghosts = enemies.GetComponentsInChildren<GhostBrain>(true).Count(g => g.GetComponentInParent<EffigyAwakener>(true) == null);
            int watchers = enemies.GetComponentsInChildren<Gargoyle>(true).Length;
            s_Log.Add($"Enemies kept as placed ({ghosts} ghost(s), {watchers} watcher(s)); {moved} ghost/waypoint(s) moved back onto reachable floor" +
                      (lost > 0 ? $", !! {lost} could not be placed (check them)." : "."));
        }

        /// <summary>Lower-case words of a name: "KitchenStove (1)" → kitchen, stove, 1; "Dining_Table" → dining, table.</summary>
        static HashSet<string> Words(string name)
        {
            var spaced = System.Text.RegularExpressions.Regex.Replace(name, "([a-z])([A-Z])", "$1 $2");
            return new HashSet<string>(System.Text.RegularExpressions.Regex
                .Split(spaced.ToLowerInvariant(), "[^a-z0-9]+").Where(w => w.Length > 0));
        }

        /// <summary>Four corners of a room inset from its walls, snapped to the NavMesh.</summary>
        static List<Vector3> RoomLoop(Bounds b, float inset)
        {
            float x0 = b.min.x + inset, x1 = b.max.x - inset, z0 = b.min.z + inset, z1 = b.max.z - inset;
            if (x1 < x0) x0 = x1 = b.center.x;
            if (z1 < z0) z0 = z1 = b.center.z;

            float xm = (x0 + x1) / 2f, zm = (z0 + z1) / 2f, y = b.min.y;
            var corners = new[]
            {
                new Vector3(x0, y, z0), new Vector3(xm, y, z0), new Vector3(x1, y, z0), new Vector3(x1, y, zm),
                new Vector3(x1, y, z1), new Vector3(xm, y, z1), new Vector3(x0, y, z1), new Vector3(x0, y, zm)
            };

            var result = new List<Vector3>();
            foreach (var p in corners)
            {
                if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)) continue;
                if (result.Any(q => (q - hit.position).sqrMagnitude < 2.25f)) continue;
                result.Add(hit.position);
            }
            return result;
        }

        // ---------- Helpers ----------

        static IEnumerable<GameObject> InstancesOf(Scene scene, string prefabPath, List<Transform> excluded)
        {
            var found = new List<GameObject>();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                var go = t.gameObject;
                if (go.scene != scene || IsExcluded(t, excluded)) continue;
                if (!PrefabUtility.IsAnyPrefabInstanceRoot(go)) continue;
                for (Object src = PrefabUtility.GetCorrespondingObjectFromSource(go); src != null;
                     src = PrefabUtility.GetCorrespondingObjectFromSource(src))
                {
                    if (AssetDatabase.GetAssetPath(src) != prefabPath) continue;
                    if (src is GameObject sg && sg.transform.parent != null) break; // a part of that prefab, not the prefab itself
                    found.Add(go);
                    break;
                }
            }
            return found;
        }

        static bool IsExcluded(Transform t, List<Transform> excluded)
        {
            foreach (var e in excluded)
                if (e != null && t.IsChildOf(e)) return true;
            return false;
        }

        static GameObject FindRoot(Scene scene, string name) =>
            scene.GetRootGameObjects().FirstOrDefault(g => g.name.Trim() == name.Trim());

        static Bounds GetBounds(GameObject go)
        {
            Bounds b = SetupFixes.MeshBounds(go); // particle systems ignored (their idle bounds sit at the origin)
            return b.size == Vector3.zero ? new Bounds(go.transform.position, Vector3.one) : b;
        }

        static Vector3 FloorPoint(Vector3 p)
        {
            int mask = ~(GameLayers.PlayerMask | GameLayers.EnemyMask | GameLayers.InteractableMask);
            return Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 10f, mask, QueryTriggerInteraction.Ignore)
                ? hit.point
                : new Vector3(p.x, 0f, p.z);
        }

        static Transform Child(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }
    }
}
