using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ashcombe.AI;
using Ashcombe.Core;
using Ashcombe.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace Ashcombe.Editor
{
    /// <summary>
    /// Owner, 2026-10-25: the dining-room sideboard (three drawers: Note 3 — "the servants' ledger, hidden in the
    /// sideboard" —, the storage key, a bottle) and the storage room by the Watcher (Room 4 x 6 (1)), locked like the
    /// bedroom, filled with crates and a couple of bottles; its candle is one the mirror needs, so the storage is on the
    /// main path. Both keys get the low-poly models and a HUD icon. Everything is built once and kept as placed.
    /// Batch (keeps the owner's scene edits): -executeMethod Ashcombe.Editor.StoryAdditions.SideboardAndStorageBatch
    /// (no -nographics: it renders the key icons).
    /// </summary>
    public static class StoryAdditions
    {
        const string k_Scene = "Assets/_3DStealthGame/Scenes/Ashcombe.unity";
        const string k_CabinetModel = "Assets/Kitchen Cabinet/Prefabs/Kitchen_Cabinet_02.fbx";
        const string k_BedroomKeyModel = "Assets/Gabies_Assets/Keys/Prefabs/Simple_02.prefab";
        const string k_StorageKeyModel = "Assets/Gabies_Assets/Keys/Prefabs/SImple_03.prefab";
        const string k_BoxDir = "Assets/Abandoned World/Wood Box Free/Prefabs/";
        const string k_IconDir = "Assets/_Project/UI/Icons";

        const string k_Dining = "Room_Dinning";
        const string k_DiningProps = "Room_Dinning Props";
        internal const string StorageRoom = "Room 4 x 6 (1)";
        const string k_WatcherCorridor = "Room 3 x 12 (2)";
        internal const string StorageMarker = "Doorway_Storage (locked)";
        internal const string StorageKey = "StorageKey";
        const string k_StorageProps = "Storage Props";
        const string k_SideboardName = "Sideboard (drawers)";

        static int Solid => ~(GameLayers.PlayerMask | GameLayers.EnemyMask | (1 << 2));

        public static void SideboardAndStorageBatch()
        {
            var scene = EditorSceneManager.OpenScene(k_Scene);
            var log = new List<string>();
            Physics.SyncTransforms();
            EnsureStorageMarker(scene, log);
            EnsureSideboard(scene, log);
            FitDrawerContents(scene, log);
            EnsureStorageProps(scene, log);
            EnsureCorridorCrates(scene, log);
            HouseSolidity.Solidify(scene, log);
            MainSceneSetup.RebakeNavMesh(scene, log);

            // The storage door (built after the bake: it carves the NavMesh at runtime), as tall as the bedroom one.
            var holder = new GameObject("Keys (temp)").transform;
            SceneManager.MoveGameObjectToScene(holder.gameObject, scene);
            var locked = SetupFixes.BuildLockedDoors(scene, holder, p => (false, p), log);
            if (holder.childCount == 0) Object.DestroyImmediate(holder.gameObject);
            MatchStorageDoorToBedroom(locked, log);
            MoveEyeOutOfStorage(scene, log);
            KeyModelsAndIcons(scene, log);

            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Ashcombe] Sideboard + storage:\n  " + string.Join("\n  ", log));
        }

        // ---------- Storage door ----------

        /// <summary>The marker in the opening between the Watcher corridor's Post (7) and Post (6), once.</summary>
        internal static void EnsureStorageMarker(Scene scene, List<string> log)
        {
            if (Object.FindObjectsByType<DoorwayMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(m => m.gameObject.scene == scene && m.keyId == StorageKey))
                return;
            var room = scene.GetRootGameObjects().FirstOrDefault(g => g.name == k_WatcherCorridor);
            var a = room != null ? room.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Post (7)") : null;
            var b = room != null ? room.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Post (6)") : null;
            if (a == null || b == null) { log.Add("!! Storage: posts 'Post (7)'/'Post (6)' not found in the Watcher corridor; no locked door."); return; }

            Bounds ba = SetupFixes.MeshBounds(a.gameObject), bb = SetupFixes.MeshBounds(b.gameObject);
            if (ba.center.x > bb.center.x) { var t = ba; ba = bb; bb = t; }
            float lo = ba.max.x, hi = bb.min.x;
            float floor = Mathf.Min(ba.min.y, bb.min.y), top = Mathf.Min(ba.max.y, bb.max.y);
            var centre = new Vector3((lo + hi) / 2f, floor, (ba.center.z + bb.center.z) / 2f);

            var marker = new GameObject(StorageMarker);
            SceneManager.MoveGameObjectToScene(marker, scene);
            Undo.RegisterCreatedObjectUndo(marker, "Storage doorway");
            marker.transform.SetPositionAndRotation(centre, Quaternion.LookRotation(Vector3.Cross(Vector3.right, Vector3.up)));
            var m = marker.AddComponent<DoorwayMarker>();
            m.width = hi - lo;
            m.height = top - floor;
            m.keyId = StorageKey;
            m.keyName = "storage key";
            m.keyRoom = k_Dining;
            m.insideRoom = StorageRoom;
            log.Add($"Storage doorway: locked door marker {m.width:0.00} m wide at ({centre.x:0.00}, {centre.z:0.00}).");
        }

        /// <summary>The owner sized the bedroom door by hand: the storage door gets the same height.</summary>
        internal static void MatchStorageDoorToBedroom(Dictionary<DoorwayMarker, Door> locked, List<string> log)
        {
            var bedroom = locked.FirstOrDefault(kv => kv.Key.keyId == "BedroomKey").Value;
            var storage = locked.FirstOrDefault(kv => kv.Key.keyId == StorageKey).Value;
            if (bedroom == null || storage == null || storage.hinge == null) return;
            float want = SetupFixes.MeshBounds(bedroom.gameObject).size.y;
            float have = SetupFixes.MeshBounds(storage.gameObject).size.y;
            if (have < 0.01f || Mathf.Abs(want - have) < 0.02f) return;
            Undo.RecordObject(storage.hinge, "Storage door height");
            var s = storage.hinge.localScale;
            storage.hinge.localScale = new Vector3(s.x, s.y * want / have, s.z);
            log.Add($"Storage door: {want:0.00} m tall, like the bedroom door.");
        }

        /// <summary>Eye_Foyer started and paused inside what is now the locked storage: the Watcher corridor instead.</summary>
        internal static void MoveEyeOutOfStorage(Scene scene, List<string> log)
        {
            var storage = RoomFloor(scene, StorageRoom);
            if (!storage.HasValue) return;
            Bounds sb = storage.Value;
            var target = new Vector3(-10.5f, 0f, -31f);
            if (!NavMesh.SamplePosition(target, out var hit, 3f, NavMesh.AllAreas)) return;
            foreach (var brain in Object.FindObjectsByType<GhostBrain>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (brain.gameObject.scene != scene || brain.GetComponentInParent<EffigyAwakener>(true) != null) continue;
                bool inside(Vector3 p) => p.x > sb.min.x && p.x < sb.max.x && p.z > sb.min.z && p.z < sb.max.z;
                if (inside(brain.transform.position))
                {
                    Undo.RecordObject(brain.transform, "Eye out of the storage");
                    brain.transform.position = hit.position;
                    log.Add($"'{brain.name}' now starts in the Watcher corridor ({hit.position.x:0.0}, {hit.position.z:0.0}).");
                }
                if (brain.route == null) continue;
                var stops = brain.route.points.Count > 0 ? brain.route.points : brain.route.transform.Cast<Transform>().ToList();
                foreach (var pt in stops.Where(p => p != null && inside(p.position)))
                {
                    Undo.RecordObject(pt, "Route out of the storage");
                    pt.position = hit.position;
                    log.Add($"'{brain.name}' route stop '{pt.name}' moved to the Watcher corridor.");
                }
            }
        }

        // ---------- Sideboard ----------

        internal static void EnsureSideboard(Scene scene, List<string> log)
        {
            if (Object.FindObjectsByType<Drawer>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(d => d.gameObject.scene == scene))
                return;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(k_CabinetModel);
            var floorBounds = RoomFloor(scene, k_Dining);
            if (model == null || !floorBounds.HasValue) { log.Add("!! Sideboard: cabinet model or dining room not found."); return; }
            Bounds room = floorBounds.Value;

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.transform.localScale = Vector3.one * CharacterScale.Value;
            var baseT = inst.GetComponentsInChildren<Transform>().First(t => t.name.Contains("Base"));
            var drawers = inst.GetComponentsInChildren<Transform>().Where(t => t.name.Contains("Drawer") && t.GetComponent<Renderer>() != null)
                .OrderByDescending(t => SetupFixes.MeshBounds(t.gameObject).center.y).ToList();
            // The front is where the drawers (their knobs) stick out of the body; turn the model so it faces +Z.
            Bounds bb = SetupFixes.MeshBounds(baseT.gameObject);
            Bounds dbAll = SetupFixes.MeshBounds(drawers[0].gameObject);
            foreach (var d in drawers) dbAll.Encapsulate(SetupFixes.MeshBounds(d.gameObject));
            var sides = new (Vector3 dir, float overhang)[]
            {
                (Vector3.right, dbAll.max.x - bb.max.x), (Vector3.left, bb.min.x - dbAll.min.x),
                (Vector3.forward, dbAll.max.z - bb.max.z), (Vector3.back, bb.min.z - dbAll.min.z),
            };
            Vector3 frontDir = sides.OrderByDescending(s => s.overhang).First().dir;
            var modelTurn = Quaternion.FromToRotation(frontDir, Vector3.forward);
            inst.transform.rotation = modelTurn;
            bb = SetupFixes.MeshBounds(baseT.gameObject);
            float width = bb.size.x, depth = bb.size.z, height = bb.size.y;

            if (!FindWallSpot(room, width, depth, height, out Vector3 spot, out Quaternion facing))
            {
                Object.DestroyImmediate(inst);
                log.Add("!! Sideboard: no free stretch of wall in the dining room.");
                return;
            }

            var props = scene.GetRootGameObjects().FirstOrDefault(g => g.name == k_DiningProps);
            var root = new GameObject(k_SideboardName);
            root.transform.SetParent(props != null ? props.transform : null, false);
            if (props == null) SceneManager.MoveGameObjectToScene(root, scene);
            Undo.RegisterCreatedObjectUndo(root, "Sideboard");
            root.transform.SetPositionAndRotation(spot, facing);
            inst.transform.SetParent(root.transform, true);
            inst.transform.localRotation = modelTurn;
            inst.transform.localPosition = Vector3.zero;
            bb = SetupFixes.MeshBounds(baseT.gameObject);
            inst.transform.position += new Vector3(spot.x - bb.center.x, spot.y - bb.min.y, spot.z - bb.center.z);
            bb = SetupFixes.MeshBounds(baseT.gameObject);

            // Body: solid box, a hair short of the front so the drawer fronts are what the aim hits.
            Vector3 lc = root.transform.InverseTransformPoint(bb.center);
            float front = lc.z + depth / 2f;
            var body = root.AddComponent<BoxCollider>();
            body.center = new Vector3(lc.x, lc.y, lc.z - 0.015f);
            body.size = new Vector3(width, height, depth - 0.03f);

            string[] names = { "top drawer", "middle drawer", "bottom drawer" };
            var wrappers = new List<Drawer>();
            for (int i = 0; i < drawers.Count && i < 3; i++)
            {
                Bounds db = SetupFixes.MeshBounds(drawers[i].gameObject);
                var wrap = new GameObject($"Drawer ({names[i]})") { layer = GameLayers.Interactable };
                wrap.transform.SetParent(root.transform, false);
                drawers[i].SetParent(wrap.transform, true);
                Vector3 dc = root.transform.InverseTransformPoint(db.center);
                var col = wrap.AddComponent<BoxCollider>();
                col.center = new Vector3(dc.x, dc.y, front + 0.01f);
                col.size = new Vector3(db.size.x * 0.98f, db.size.y * 0.95f, 0.04f);
                var d = wrap.AddComponent<Drawer>();
                d.drawerName = names[i];
                d.openOffset = new Vector3(0f, 0f, depth * 0.8f);
                wrappers.Add(d);
            }

            // Contents, in the front half of each drawer (out in the open once it slides).
            Vector3 Inside(int i)
            {
                Bounds db = SetupFixes.MeshBounds(wrappers[i].transform.GetChild(0).gameObject);
                Vector3 c = root.transform.InverseTransformPoint(db.center);
                return root.transform.TransformPoint(new Vector3(c.x, c.y - db.size.y * 0.5f + 0.04f, front - depth * 0.3f));
            }

            var note = Object.FindObjectsByType<JournalPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(p => p.noteIndex == 2);
            if (note != null && wrappers.Count > 0)
            {
                Undo.SetTransformParent(note.transform, wrappers[0].transform, "Note 3 in the sideboard");
                note.transform.SetPositionAndRotation(Inside(0), facing * Quaternion.Euler(0f, 90f, 0f));
                log.Add("Note 3 moved into the sideboard's top drawer (\"hidden in the sideboard\").");
            }
            if (wrappers.Count > 1)
            {
                var key = SetupFixes.BuildKey(wrappers[1].transform, Inside(1), StorageKey, "storage key", k_StorageKeyModel, 0.22f);
                var glint = key.transform.Find("Glint");
                if (glint != null) Object.DestroyImmediate(glint.gameObject); // a light inside a shut drawer would glow through
                UrpMaterials.ConvertRenderers(key.gameObject);
            }
            if (wrappers.Count > 2)
            {
                var bottle = TestSceneBuilder.BuildBottle(Inside(2));
                bottle.transform.SetParent(wrappers[2].transform, true);
                bottle.transform.rotation = facing * Quaternion.Euler(90f, 90f, 0f); // lying in the drawer
                bottle.GetComponent<Rigidbody>().isKinematic = true;             // rides with the drawer until taken
            }
            Physics.SyncTransforms();
            log.Add($"Sideboard: dining room wall at ({spot.x:0.0}, {spot.z:0.0}), {width:0.00} x {height:0.00} m, drawers: Note 3 / storage key / bottle.");
        }

        /// <summary>
        /// Pickups are made easy to aim at (the note's zone is 0.7 m wide and 0.45 m tall); inside a drawer that zone
        /// stuck out of the shut cabinet. Shrinks every trigger in a drawer to the drawer's inside.
        /// </summary>
        internal static void FitDrawerContents(Scene scene, List<string> log)
        {
            int n = 0;
            foreach (var drawer in Object.FindObjectsByType<Drawer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (drawer.gameObject.scene != scene) continue;
                var shell = drawer.transform.Cast<Transform>().FirstOrDefault(t => t.GetComponent<Renderer>() != null);
                if (shell == null) continue;
                Bounds inside = SetupFixes.MeshBounds(shell.gameObject);
                // In the drawer's own frame (x across, z out): at most a third of the width and half the depth, over
                // its item across, in the middle of the depth (well behind the shut front, out once it slides).
                var frame = drawer.transform.parent;
                Vector3 lc = frame.InverseTransformPoint(inside.center);
                Vector3 ls = Abs(frame.InverseTransformVector(inside.size));
                foreach (var box in drawer.GetComponentsInChildren<BoxCollider>(true))
                {
                    if (box.gameObject == drawer.gameObject || !box.isTrigger) continue;
                    var t = box.transform;
                    Vector3 itemLocal = frame.InverseTransformPoint(box.transform.parent != null && box.transform.parent != drawer.transform ? box.transform.parent.position : box.bounds.center);
                    Vector3 lsz = Vector3.Min(Abs(frame.InverseTransformVector(box.bounds.size)), new Vector3(ls.x * 0.32f, ls.y * 0.7f, ls.z * 0.5f));
                    float x = Mathf.Clamp(itemLocal.x, lc.x - ls.x / 2f + lsz.x / 2f, lc.x + ls.x / 2f - lsz.x / 2f);
                    Vector3 centreLocal = new Vector3(x, lc.y - ls.y / 2f + lsz.y / 2f + 0.01f, lc.z);
                    Vector3 centre = frame.TransformPoint(centreLocal);
                    Vector3 want = Abs(frame.TransformVector(lsz));
                    Undo.RecordObject(box, "Fit drawer contents");
                    box.center = t.InverseTransformPoint(centre);
                    Vector3 local = t.InverseTransformVector(want);
                    box.size = new Vector3(Mathf.Abs(local.x), Mathf.Abs(local.y), Mathf.Abs(local.z));
                    n++;
                }
            }
            if (n > 0) log.Add($"Sideboard: {n} pickup zone(s) fitted inside their drawers.");
        }

        /// <summary>A stretch of solid wall in <paramref name="room"/>, free floor in front, no door near.</summary>
        static bool FindWallSpot(Bounds room, float width, float depth, float height, out Vector3 spot, out Quaternion facing)
        {
            spot = default;
            facing = Quaternion.identity;
            Physics.SyncTransforms();
            float floorY = room.max.y;
            float bestScore = float.MinValue;
            var doors = Object.FindObjectsByType<Door>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(d => d.transform.position).ToList();
            foreach (int side in new[] { 1, -1 })
            {
                Vector3 dir = new Vector3(0f, 0f, side);
                for (float x = room.min.x + 1.2f; x <= room.max.x - 1.2f; x += 0.4f)
                {
                    var probe = new Vector3(x, floorY + 1f, room.center.z);
                    if (!Physics.Raycast(probe, dir, out var wall, room.size.z, Solid, QueryTriggerInteraction.Ignore)) continue;
                    if (Vector3.Dot(wall.normal, -dir) < 0.9f) continue;
                    float wallZ = wall.point.z;
                    var c = new Vector3(x, floorY, wallZ - side * (depth / 2f + 0.04f));

                    // Wall behind the whole width, at knee and chest height (no doorway, no window gap).
                    bool backed = true;
                    foreach (float dx in new[] { -width / 2f + 0.05f, 0f, width / 2f - 0.05f })
                    foreach (float h in new[] { 0.4f, 1.1f })
                        if (!Physics.Raycast(new Vector3(c.x + dx, floorY + h, c.z), dir, depth / 2f + 0.3f, Solid, QueryTriggerInteraction.Ignore))
                            backed = false;
                    if (!backed) continue;

                    var rot = Quaternion.LookRotation(-dir);
                    var body = Physics.OverlapBox(new Vector3(c.x, floorY + 0.12f + height / 2f, c.z), new Vector3(width / 2f + 0.1f, height / 2f, depth / 2f), rot, Solid, QueryTriggerInteraction.Collide);
                    if (body.Length > 0) continue;
                    Vector3 frontPt = c - dir * (depth / 2f + 0.8f);
                    var clear = Physics.OverlapBox(new Vector3(frontPt.x, floorY + 0.7f, frontPt.z), new Vector3(width / 2f, 0.55f, 0.7f), rot, Solid, QueryTriggerInteraction.Ignore);
                    if (clear.Length > 0) continue;
                    if (!NavMesh.SamplePosition(frontPt, out _, 0.8f, NavMesh.AllAreas)) continue;
                    float nearestDoor = doors.Count > 0 ? doors.Min(d => Vector2.Distance(new Vector2(d.x, d.z), new Vector2(c.x, c.z))) : 99f;
                    if (nearestDoor < 2.5f) continue;

                    float score = -Mathf.Abs(x - room.center.x) + Mathf.Min(nearestDoor, 6f) * 0.3f;
                    if (score > bestScore) { bestScore = score; spot = c; facing = rot; }
                }
            }
            return bestScore > float.MinValue;
        }

        // ---------- Storage room contents ----------

        static readonly (string prefab, float scale)[] k_Crates =
        {
            ("SM_WoodBox_1", 1.3f), ("SM_WoodBox_9", 1.2f), ("SM_CardboardBox_1", 1.3f), ("SM_WoodBox_5", 1.3f),
            ("SM_WoodBox_3", 1.3f), ("SM_CardboardBox_3", 1.3f), ("SM_WoodBox_7", 1.3f),
        };

        /// <summary>Crates and cardboard boxes along the storage walls (clear of the door, the candle and the wardrobe), two bottles.</summary>
        internal static void EnsureStorageProps(Scene scene, List<string> log)
        {
            if (scene.GetRootGameObjects().Any(g => g.name == k_StorageProps)) return;
            var floor = RoomFloor(scene, StorageRoom);
            if (!floor.HasValue) { log.Add($"!! Storage: '{StorageRoom}' not found."); return; }
            Bounds room = floor.Value;
            float floorY = room.max.y;

            var keepClear = new List<(Vector3 p, float r)>();
            var marker = Object.FindObjectsByType<DoorwayMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(m => m.keyId == StorageKey);
            if (marker != null) keepClear.Add((marker.transform.position, 3f));
            foreach (var c in Object.FindObjectsByType<CandleLight>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (room.Contains(new Vector3(c.transform.position.x, room.center.y, c.transform.position.z))) keepClear.Add((c.transform.position, 2.2f));
            foreach (var h in Object.FindObjectsByType<HidingSpot>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (room.Contains(new Vector3(h.transform.position.x, room.center.y, h.transform.position.z)))
                {
                    keepClear.Add((h.transform.position, 1.6f));
                    keepClear.Add((h.ExitPose.position, 1.6f));
                }

            var parent = new GameObject(k_StorageProps);
            SceneManager.MoveGameObjectToScene(parent, scene);
            Undo.RegisterCreatedObjectUndo(parent, "Storage props");

            // Slots along the four walls, 1.4 m apart, filled in a fixed shuffled order.
            var slots = new List<(Vector3 pos, Quaternion rot, Vector3 wall, Vector3 dir)>();
            foreach (var (dir, along, from, to) in new[]
                     {
                         (Vector3.forward, Vector3.right, room.min.x, room.max.x), (Vector3.back, Vector3.right, room.min.x, room.max.x),
                         (Vector3.left, Vector3.forward, room.min.z, room.max.z), (Vector3.right, Vector3.forward, room.min.z, room.max.z),
                     })
            {
                for (float t = from + 1.1f; t <= to - 1.1f; t += 1.4f)
                {
                    Vector3 probe = along == Vector3.right ? new Vector3(t, floorY + 1f, room.center.z) : new Vector3(room.center.x, floorY + 1f, t);
                    if (!Physics.Raycast(probe, dir, out var wall, Mathf.Max(room.size.x, room.size.z), Solid, QueryTriggerInteraction.Ignore)) continue;
                    var w = new Vector3(wall.point.x, floorY, wall.point.z);
                    slots.Add((w - dir * 0.75f, Quaternion.LookRotation(-dir), w, dir));
                }
            }
            var rng = new System.Random(1893);
            slots = slots.OrderBy(_ => rng.Next()).ToList();

            int placed = 0;
            foreach (var (pos, rot, wallPt, dir) in slots)
            {
                if (placed >= k_Crates.Length) break;
                if (keepClear.Any(k => Vector2.Distance(new Vector2(k.p.x, k.p.z), new Vector2(pos.x, pos.z)) < k.r)) continue;
                var (name, scale) = k_Crates[placed];
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_BoxDir + name + ".prefab");
                if (prefab == null) continue;
                var box = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.transform);
                box.transform.localScale = Vector3.one * scale;
                box.transform.rotation = rot * Quaternion.Euler(0f, (float)(rng.NextDouble() * 16.0 - 8.0), 0f);
                box.transform.position = pos;
                Bounds b = SetupFixes.MeshBounds(box);
                // Back 6 cm off the wall, on the floor.
                float half = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(dir.x), 0f, Mathf.Abs(dir.z))));
                Vector3 want = wallPt - dir * (half + 0.06f);
                box.transform.position += new Vector3(want.x - b.center.x, floorY - b.min.y, want.z - b.center.z);
                b = SetupFixes.MeshBounds(box);
                if (Physics.OverlapBox(b.center + Vector3.up * 0.06f, b.extents * 0.98f, Quaternion.identity, Solid, QueryTriggerInteraction.Ignore)
                    .Any(c => c.transform.root != parent.transform))
                {
                    Object.DestroyImmediate(box);
                    continue;
                }
                AddBoxCollider(box);
                UrpMaterials.ConvertRenderers(box);
                Physics.SyncTransforms();
                placed++;

                // Every other crate gets a smaller one on top.
                if (placed % 2 == 1 && name.StartsWith("SM_WoodBox_1"))
                {
                    var top = AssetDatabase.LoadAssetAtPath<GameObject>(k_BoxDir + "SM_WoodBox_5.prefab");
                    if (top != null)
                    {
                        var t = (GameObject)PrefabUtility.InstantiatePrefab(top, parent.transform);
                        t.transform.localScale = Vector3.one * 1.3f;
                        t.transform.rotation = box.transform.rotation * Quaternion.Euler(0f, 12f, 0f);
                        t.transform.position = new Vector3(b.center.x, b.max.y, b.center.z);
                        Bounds tb = SetupFixes.MeshBounds(t);
                        t.transform.position += new Vector3(b.center.x - tb.center.x, b.max.y - tb.min.y, b.center.z - tb.center.z);
                        AddBoxCollider(t);
                        UrpMaterials.ConvertRenderers(t);
                    }
                }
            }

            // Two bottles on the floor between the crates: something to throw before the corridor.
            var story = SetupFixes.StoryRoot(scene);
            var bottles = new GameObject("Storage Bottles");
            bottles.transform.SetParent(story, false);
            Undo.RegisterCreatedObjectUndo(bottles, "Storage bottles");
            int nb = 0;
            foreach (var (pos, _, _, _) in slots)
            {
                if (nb >= 2) break;
                Vector3 p = new Vector3(pos.x, floorY, pos.z) + (room.center - new Vector3(pos.x, room.center.y, pos.z)).normalized * 1.1f;
                if (keepClear.Any(k => Vector2.Distance(new Vector2(k.p.x, k.p.z), new Vector2(p.x, p.z)) < 1.2f)) continue;
                if (Physics.CheckSphere(p + Vector3.up * 0.3f, 0.25f, Solid, QueryTriggerInteraction.Ignore)) continue;
                var bottle = TestSceneBuilder.BuildBottle(p);
                bottle.transform.SetParent(bottles.transform, true);
                nb++;
            }
            log.Add($"Storage: {placed} crate(s) / cardboard box(es) along the walls, {nb} bottle(s).");
        }

        // ---------- Cover in the corridors ----------

        static readonly string[] k_CoverRooms = { "Room 3 x 12", "Room 3 x 12 (1)", "Room 3 x 12 (2)", "Room 3 x 12 (3)", "Room 4 x 6", "Room 3 x 8" };
        const string k_CoverRoot = "Corridor Crates";

        /// <summary>
        /// Crate stacks along the corridors the Volac patrol (owner: "Trust the walls"): about 1.9 m of cover to
        /// break their line of sight. Against a solid stretch of wall, clear of doors, candles, notes, wardrobes,
        /// route stops and the Watcher; one per corridor, 8 m apart. Built once.
        /// </summary>
        internal static void EnsureCorridorCrates(Scene scene, List<string> log)
        {
            if (scene.GetRootGameObjects().Any(g => g.name == k_CoverRoot)) return;
            Physics.SyncTransforms();
            var keep = new List<(Vector3 p, float r)>();
            foreach (var d in Object.FindObjectsByType<Door>(FindObjectsInactive.Include, FindObjectsSortMode.None)) keep.Add((d.transform.position, 3.2f));
            foreach (var d in Object.FindObjectsByType<TransitionDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None)) keep.Add((d.transform.position, 3.5f));
            foreach (var d in Object.FindObjectsByType<ExitDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None)) keep.Add((d.transform.position, 3.5f));
            foreach (var d in Object.FindObjectsByType<DoorwayMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None)) keep.Add((d.transform.position, 3.2f));
            foreach (var j in Object.FindObjectsByType<JournalPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None)) keep.Add((j.transform.position, 2.5f));
            foreach (var c in Object.FindObjectsByType<CandleLight>(FindObjectsInactive.Include, FindObjectsSortMode.None)) keep.Add((c.transform.position, 2f));
            foreach (var h in Object.FindObjectsByType<HidingSpot>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { keep.Add((h.transform.position, 2f)); keep.Add((h.ExitPose.position, 2f)); }
            foreach (var g in Object.FindObjectsByType<Gargoyle>(FindObjectsInactive.Include, FindObjectsSortMode.None)) keep.Add((g.transform.position, 5f));
            foreach (var g in Object.FindObjectsByType<GhostBrain>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                keep.Add((g.transform.position, 2f));
                if (g.route == null) continue;
                var stops = g.route.points.Count > 0 ? g.route.points : g.route.transform.Cast<Transform>().ToList();
                foreach (var s in stops.Where(s => s != null)) keep.Add((s.position, 2f));
            }

            var root = new GameObject(k_CoverRoot);
            SceneManager.MoveGameObjectToScene(root, scene);
            Undo.RegisterCreatedObjectUndo(root, "Corridor crates");
            var rng = new System.Random(1871);
            int stacks = 0;
            var used = new List<Vector3>(); // corridors run into each other: keep stacks apart across rooms too
            foreach (var roomName in k_CoverRooms)
            {
                var floor = RoomFloor(scene, roomName);
                if (!floor.HasValue) continue;
                Bounds room = floor.Value;
                float floorY = room.max.y;
                bool alongX = room.size.x >= room.size.z;
                var walls = alongX ? new[] { Vector3.forward, Vector3.back } : new[] { Vector3.left, Vector3.right };
                var spots = new List<(Vector3 wall, Vector3 dir)>();
                float from = (alongX ? room.min.x : room.min.z) + 2f, to = (alongX ? room.max.x : room.max.z) - 2f;
                foreach (var dir in walls)
                    for (float t = from; t <= to; t += 1.5f)
                    {
                        Vector3 probe = alongX ? new Vector3(t, floorY + 1f, room.center.z) : new Vector3(room.center.x, floorY + 1f, t);
                        if (!Physics.Raycast(probe, dir, out var hit, 6f, Solid, QueryTriggerInteraction.Ignore)) continue;
                        if (Vector3.Dot(hit.normal, -dir) < 0.9f) continue;
                        // Solid wall for the stack's whole width (no doorway, no window), at knee and chest height.
                        Vector3 side = Vector3.Cross(Vector3.up, dir);
                        bool solid = new[] { -1f, 0f, 1f }.All(k => new[] { 0.4f, 1.4f }.All(h =>
                            Physics.Raycast(new Vector3(probe.x, floorY + h, probe.z) + side * k * 0.9f, dir, hit.distance + 0.3f, Solid, QueryTriggerInteraction.Ignore)));
                        if (!solid) continue;
                        spots.Add((new Vector3(hit.point.x, floorY, hit.point.z), dir));
                    }
                spots = spots.OrderBy(_ => rng.Next()).ToList();

                int placedHere = 0;
                foreach (var (wallPt, dir) in spots)
                {
                    if (placedHere >= 1) break;
                    if (keep.Any(k => Flat(k.p - wallPt) < k.r + 0.7f)) continue;
                    if (used.Any(u => Flat(u - wallPt) < 8f)) continue;
                    var stack = BuildStack(root.transform, wallPt, dir, floorY, rng);
                    if (stack == null) continue;
                    used.Add(wallPt);
                    placedHere++;
                    stacks++;
                }
            }
            log.Add($"Cover: {stacks} crate stack(s) along the patrolled corridors.");
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        /// <summary>A big crate against the wall, a smaller one on top, sometimes a cardboard box beside. Null if it doesn't fit.</summary>
        static GameObject BuildStack(Transform parent, Vector3 wallPt, Vector3 dir, float floorY, System.Random rng)
        {
            var stack = new GameObject("Crate Stack");
            stack.transform.SetParent(parent, false);
            Quaternion rot = Quaternion.LookRotation(-dir);
            GameObject Place(string prefab, float scale, Vector3 at, float yaw, bool onFloor)
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(k_BoxDir + prefab + ".prefab");
                if (asset == null) return null;
                var box = (GameObject)PrefabUtility.InstantiatePrefab(asset, stack.transform);
                box.transform.localScale = Vector3.one * scale;
                box.transform.rotation = rot * Quaternion.Euler(0f, yaw, 0f);
                box.transform.position = at;
                Bounds b = SetupFixes.MeshBounds(box);
                float half = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(dir.x), 0f, Mathf.Abs(dir.z))));
                Vector3 want = onFloor ? wallPt - dir * (half + 0.06f) + (at - wallPt) - dir * Vector3.Dot(at - wallPt, -dir) : at;
                box.transform.position += new Vector3(want.x - b.center.x, (onFloor ? floorY : at.y) - b.min.y, want.z - b.center.z);
                return box;
            }
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            var bottom = Place(rng.Next(2) == 0 ? "SM_WoodBox_1" : "SM_WoodBox_3", 1.3f, wallPt, (float)(rng.NextDouble() * 10 - 5), true);
            if (bottom == null) { Object.DestroyImmediate(stack); return null; }
            Bounds bb = SetupFixes.MeshBounds(bottom);
            if (Physics.OverlapBox(bb.center + Vector3.up * 0.06f, bb.extents * 0.97f, Quaternion.identity, Solid, QueryTriggerInteraction.Ignore)
                .Any(c => !c.transform.IsChildOf(stack.transform)))
            {
                Object.DestroyImmediate(stack);
                return null;
            }
            var top = Place("SM_WoodBox_5", 1.3f, new Vector3(bb.center.x, bb.max.y, bb.center.z), (float)(rng.NextDouble() * 30 - 15), false);
            if (rng.Next(2) == 0)
            {
                var card = Place("SM_CardboardBox_3", 1.2f, wallPt + side * (bb.extents.magnitude * 0.9f + 0.4f), (float)(rng.NextDouble() * 20 - 10), true);
                if (card != null)
                {
                    Bounds cb = SetupFixes.MeshBounds(card);
                    if (Physics.OverlapBox(cb.center + Vector3.up * 0.06f, cb.extents * 0.97f, Quaternion.identity, Solid, QueryTriggerInteraction.Ignore)
                        .Any(c => !c.transform.IsChildOf(stack.transform))) Object.DestroyImmediate(card);
                }
            }
            foreach (Transform t in stack.transform)
            {
                AddBoxCollider(t.gameObject);
                UrpMaterials.ConvertRenderers(t.gameObject);
            }
            Physics.SyncTransforms();
            return stack;
        }

        static void AddBoxCollider(GameObject go)
        {
            if (go.GetComponentInChildren<Collider>() != null) return;
            Bounds b = SetupFixes.MeshBounds(go);
            var col = go.AddComponent<BoxCollider>();
            col.center = go.transform.InverseTransformPoint(b.center);
            Vector3 local = go.transform.InverseTransformVector(b.size);
            col.size = new Vector3(Mathf.Abs(local.x), Mathf.Abs(local.y), Mathf.Abs(local.z));
        }

        // ---------- Keys: low-poly models, HUD icons ----------

        internal static void KeyModelsAndIcons(Scene scene, List<string> log)
        {
            foreach (var key in Object.FindObjectsByType<KeyItem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (key.gameObject.scene != scene) continue;
                string modelPath = key.keyId == StorageKey ? k_StorageKeyModel : k_BedroomKeyModel;
                ReplaceKeyModel(key, modelPath, log);
                var icon = RenderIcon(modelPath, key.keyId);
                if (icon != null)
                {
                    Undo.RecordObject(key, "Key icon");
                    key.icon = icon;
                }
            }
        }

        /// <summary>Swaps the old key model under a <see cref="KeyItem"/> for the low-poly one, same size and spot, lying flat.</summary>
        static void ReplaceKeyModel(KeyItem key, string modelPath, List<string> log)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (asset == null) return;
            var models = key.transform.Cast<Transform>().Where(t => t.GetComponentInChildren<Renderer>(true) != null && t.GetComponent<Light>() == null && t.name != "InteractZone").ToList();
            if (models.Any(m => PrefabUtility.GetCorrespondingObjectFromSource(m.gameObject) == asset)) return;
            Bounds old = models.Count > 0 ? SetupFixes.MeshBounds(models[0].gameObject) : new Bounds(key.transform.position, Vector3.one * 0.3f);
            float length = Mathf.Max(old.size.x, old.size.y, old.size.z);
            foreach (var m in models) Undo.DestroyObjectImmediate(m.gameObject);

            var mi = (GameObject)PrefabUtility.InstantiatePrefab(asset, key.transform);
            Undo.RegisterCreatedObjectUndo(mi, "Key model");
            mi.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // lying flat
            mi.transform.localPosition = Vector3.zero;
            Bounds nb = SetupFixes.MeshBounds(mi);
            float size = Mathf.Max(nb.size.x, nb.size.y, nb.size.z);
            if (size > 0.001f) mi.transform.localScale *= length / size;
            nb = SetupFixes.MeshBounds(mi);
            mi.transform.position += new Vector3(old.center.x - nb.center.x, old.min.y - nb.min.y, old.center.z - nb.center.z);
            UrpMaterials.ConvertRenderers(mi);
            foreach (var t in mi.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
            log.Add($"'{key.name}': low-poly key model ({Path.GetFileNameWithoutExtension(modelPath)}).");
        }

        /// <summary>A 128 px picture of the key for the HUD (transparent background).</summary>
        internal static Texture2D RenderIcon(string modelPath, string id, string dir = k_IconDir)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{id}.png");
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (asset == null) return null;
            DoorTools.EnsureFolder(dir);
            string path = $"{dir}/{id}.png";

            var preview = new PreviewRenderUtility();
            try
            {
                var go = Object.Instantiate(asset);
                foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterials = r.sharedMaterials.Select(UrpMaterials.Convert).ToArray();
                go.transform.rotation = Quaternion.Euler(0f, 0f, -35f);
                preview.AddSingleGO(go);
                Bounds b = SetupFixes.MeshBounds(go);
                var cam = preview.camera;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                cam.fieldOfView = 20f;
                float dist = b.extents.magnitude / Mathf.Tan(10f * Mathf.Deg2Rad) * 1.05f;
                cam.transform.position = b.center + new Vector3(0f, 0f, -dist);
                cam.transform.LookAt(b.center);
                cam.nearClipPlane = 0.01f;
                cam.farClipPlane = dist * 3f;
                preview.lights[0].intensity = 2.4f;
                preview.lights[0].transform.rotation = Quaternion.Euler(30f, 30f, 0f);
                preview.lights[1].intensity = 1.2f;
                preview.ambientColor = new Color(0.6f, 0.57f, 0.52f);
                preview.BeginStaticPreview(new Rect(0, 0, 128, 128));
                preview.Render(true);
                var tex = preview.EndStaticPreview();
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            finally
            {
                preview.Cleanup();
            }
            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                ti.textureType = TextureImporterType.Default;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = false;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ---------- Helpers ----------

        /// <summary>A room's floor (its flat, large colliders), by root name.</summary>
        internal static Bounds? RoomFloor(Scene scene, string roomName)
        {
            var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name.Trim() == roomName.Trim());
            if (root == null) return null;
            var floors = root.GetComponentsInChildren<Collider>().Where(c => c.bounds.size.y < 0.3f && c.bounds.size.x * c.bounds.size.z > 4f).ToArray();
            if (floors.Length == 0) return null;
            Bounds b = floors[0].bounds;
            foreach (var f in floors) b.Encapsulate(f.bounds);
            return b;
        }
    }
}
