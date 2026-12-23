using System.Collections.Generic;
using System.Linq;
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
    /// The house must hold the player in (2026-10-20 audit): walls placed from raw FBX models (the whole kitchen) and
    /// furniture models had no colliders, and a wardrobe's exit pointed through a wall. This gives every visible
    /// wall piece a MeshCollider (exact shape, so L-shaped corners don't fill the room), floor-standing furniture a
    /// BoxCollider, and re-aims hiding spots whose exit is blocked. Only adds; nothing is moved but those exits.
    /// </summary>
    public static class HouseSolidity
    {
        static readonly string[] k_WallWords = { "Wall", "Post", "EndPost", "Corner", "Window", "Gap Wall" };
        static int Solid => ~(GameLayers.PlayerMask | GameLayers.EnemyMask | GameLayers.InteractableMask);

        /// <summary>Batch: colliders, NavMesh re-bake, hiding spot exits (keeps the owner's scene edits).</summary>
        public static void FixBatch()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            var log = new List<string>();
            Solidify(scene, log);
            MainSceneSetup.RebakeNavMesh(scene, log);
            FixHidingSpots(log);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Ashcombe] House solidity:\n  " + string.Join("\n  ", log));
        }

        internal static void Solidify(Scene scene, List<string> log)
        {
            Physics.SyncTransforms();
            int walls = 0, furniture = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (r.gameObject.scene != scene || !r.enabled || !IsWall(r)) continue;
                var b = r.bounds;
                if (b.size.y < 1.5f) continue;
                if (b.size.x < 0.05f && b.size.z < 0.05f) continue; // degenerate piece
                if (Solidity.IsSolid(r)) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var mc = Undo.AddComponent<MeshCollider>(r.gameObject);
                mc.sharedMesh = mf.sharedMesh;
                walls++;
                Physics.SyncTransforms();
            }

            // Window walls are straight: a full box keeps the window opening shut (an exact mesh collider has the hole).
            int windows = 0;
            foreach (var mc in Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None))
            {
                if (mc.gameObject.scene != scene || !mc.name.Contains("Window") || mc.GetComponent<MeshRenderer>() == null) continue;
                var go = mc.gameObject;
                var mesh = mc.sharedMesh;
                Undo.DestroyObjectImmediate(mc);
                var box = Undo.AddComponent<BoxCollider>(go);
                if (mesh != null) { box.center = mesh.bounds.center; box.size = mesh.bounds.size; }
                windows++;
            }
            // Every window wall frame has its own full box (its glass having one is not enough: the frame's lower part).
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (r.gameObject.scene != scene || !r.enabled || !r.name.StartsWith("Wall_Window") || !IsWall(r)) continue;
                if (r.GetComponent<Collider>() != null || r.GetComponentInParent<Collider>() != null && r.GetComponentInParent<Collider>().transform != r.transform && !r.GetComponentInParent<Collider>().isTrigger) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var box = Undo.AddComponent<BoxCollider>(r.gameObject);
                box.center = mf.sharedMesh.bounds.center;
                box.size = mf.sharedMesh.bounds.size;
                windows++;
            }
            Physics.SyncTransforms();

            foreach (var root in scene.GetRootGameObjects().Where(g => g.name.EndsWith("Props")))
                foreach (Transform t in root.transform)
                {
                    var rs = t.GetComponentsInChildren<MeshRenderer>().Where(x => x.enabled).ToArray();
                    if (rs.Length == 0) continue;
                    var b = rs.Aggregate(rs[0].bounds, (acc, x) => { acc.Encapsulate(x.bounds); return acc; });
                    if (b.size.y < 0.6f || b.min.y > 0.5f) continue; // floor-standing furniture only
                    if (t.GetComponentsInChildren<Collider>(true).Any(c => !c.isTrigger)) continue;
                    if (t.GetComponentsInChildren<MonoBehaviour>(true).Any(m => m is IInteractable)) continue; // prompts need the trigger alone
                    if (Physics.OverlapBox(b.center, b.extents * 0.5f, Quaternion.identity, Solid, QueryTriggerInteraction.Ignore).Length > 0) continue;
                    var box = Undo.AddComponent<BoxCollider>(t.gameObject);
                    // World bounds → the object's local space (rotated chairs too).
                    var local = new Bounds(t.InverseTransformPoint(b.center), Vector3.zero);
                    foreach (var c in Corners(b)) local.Encapsulate(t.InverseTransformPoint(c));
                    box.center = local.center;
                    box.size = local.size;
                    furniture++;
                }
            Physics.SyncTransforms();
            log.Add($"Colliders: {walls} wall piece(s) (MeshCollider, exact shape), {windows} window wall(s) (BoxCollider), {furniture} furniture model(s) (BoxCollider).");
            CeilingColliders(scene, log);
            UnmirrorBoxColliders(scene, log);
        }

        /// <summary>
        /// The ceilings (main map + Ritual Wing) were render-only: a jump from a table put the head through them.
        /// Their faces point down, so a MeshCollider stops whatever comes from below.
        /// </summary>
        internal static void CeilingColliders(Scene scene, List<string> log)
        {
            int n = 0;
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mf.gameObject.scene != scene || mf.name != "Ceiling" || mf.sharedMesh == null) continue;
                if (mf.GetComponent<MeshCollider>() != null) continue;
                Undo.AddComponent<MeshCollider>(mf.gameObject).sharedMesh = mf.sharedMesh;
                n++;
            }
            Physics.SyncTransforms();
            log.Add($"Ceilings: {n} given a MeshCollider.");
        }

        /// <summary>
        /// A BoxCollider under a mirrored (negative) scale warns on every load and gets a forced-positive shape. Moves
        /// it to a child whose scale undoes the mirror (same box in the world); the original is disabled, not removed.
        /// </summary>
        internal static void UnmirrorBoxColliders(Scene scene, List<string> log)
        {
            var names = new List<string>();
            foreach (var box in Object.FindObjectsByType<BoxCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (box.gameObject.scene != scene || !box.enabled) continue;
                Vector3 s = box.transform.lossyScale;
                if (s.x >= 0f && s.y >= 0f && s.z >= 0f) continue;
                var sign = new Vector3(Mathf.Sign(s.x), Mathf.Sign(s.y), Mathf.Sign(s.z));
                var go = new GameObject("Collider (unmirrored)") { layer = box.gameObject.layer };
                Undo.RegisterCreatedObjectUndo(go, "Unmirror collider");
                GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(box.gameObject));
                go.transform.SetParent(box.transform, false);
                go.transform.localScale = sign;
                var c = go.AddComponent<BoxCollider>();
                c.center = Vector3.Scale(box.center, sign);
                c.size = box.size;
                c.isTrigger = box.isTrigger;
                c.sharedMaterial = box.sharedMaterial;
                Undo.RecordObject(box, "Unmirror collider");
                box.enabled = false;
                names.Add(box.name);
            }
            Physics.SyncTransforms();
            log.Add($"Mirrored BoxColliders moved to an unmirrored child: {names.Count}" + (names.Count > 0 ? $" ({string.Join(", ", names)})" : ""));
        }

        static bool IsWall(MeshRenderer r)
        {
            if (!k_WallWords.Any(w => r.name.Contains(w))) return false;
            return r.GetComponentInParent<Door>(true) == null && r.GetComponentInParent<TransitionDoor>(true) == null
                   && r.GetComponentInParent<ExitDoor>(true) == null && r.GetComponentInParent<HidingSpot>(true) == null;
        }

        static IEnumerable<Vector3> Corners(Bounds b)
        {
            for (int i = 0; i < 8; i++)
                yield return new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
        }

        // ---------- Hiding spots ----------

        /// <summary>A good exit: floor under it, on the NavMesh, room for the body, and no wall from the inside.</summary>
        internal static bool GoodExit(HidingSpot h, Vector3 exit)
        {
            if (!Physics.Raycast(exit + Vector3.up * 1f, Vector3.down, 2.5f, Solid, QueryTriggerInteraction.Ignore)) return false;
            if (!NavMesh.SamplePosition(exit, out _, 0.6f, NavMesh.AllAreas)) return false;
            if (Physics.CheckCapsule(exit + Vector3.up * 0.55f, exit + Vector3.up * 2.15f, 0.45f, Solid, QueryTriggerInteraction.Ignore)) return false;
            Vector3 a = h.InsidePosition + Vector3.up * 1.2f, b = exit + Vector3.up * 1.2f;
            var own = WardrobeColliders(h);
            return !Physics.RaycastAll(a, (b - a).normalized, Vector3.Distance(a, b), Solid, QueryTriggerInteraction.Ignore)
                .Any(x => !own.Contains(x.collider));
        }

        static HashSet<Collider> WardrobeColliders(HidingSpot h)
        {
            // The wardrobe model's own collider sits right around the inside point.
            var set = new HashSet<Collider>(Physics.OverlapSphere(h.InsidePosition + Vector3.up * 1.2f, 0.4f, Solid, QueryTriggerInteraction.Ignore));
            return set;
        }

        internal static void FixHidingSpots(List<string> log)
        {
            Physics.SyncTransforms();
            int ok = 0, fixedN = 0;
            foreach (var h in Object.FindObjectsByType<HidingSpot>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (h.exitPoint == null) continue;
                if (GoodExit(h, h.ExitPose.position)) { ok++; continue; }
                float dist = Vector3.Distance(Flat(h.exitPoint.position), Flat(h.InsidePosition));
                Vector3 best = Vector3.zero;
                float bestScore = -1f;
                foreach (var dir in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                    foreach (float extra in new[] { 0f, 0.3f, 0.6f })
                    {
                        Vector3 p = h.InsidePosition + dir * (dist + extra);
                        if (!GoodExit(h, p)) continue;
                        float score = Physics.Raycast(p + Vector3.up * 1.2f, dir, out RaycastHit hit, 4f, Solid, QueryTriggerInteraction.Ignore) ? hit.distance : 4f;
                        score -= extra; // closer to the wardrobe is better
                        if (score > bestScore) { bestScore = score; best = dir * (dist + extra); }
                    }
                if (bestScore < 0f) { log.Add($"!! {h.name}: no free side found; exit left as it was."); continue; }
                // Only the exit moves (the spot and its interact zone stay as they are).
                Undo.RecordObject(h.exitPoint, "Exit");
                h.exitPoint.position = new Vector3(h.InsidePosition.x, h.exitPoint.position.y, h.InsidePosition.z) + best;
                h.exitPoint.rotation = Quaternion.LookRotation(best.normalized);
                Physics.SyncTransforms();
                fixedN++;
                log.Add($"Hiding spot '{h.name}': exit was blocked; now steps out toward ({best.normalized.x:0},{best.normalized.z:0}).");
            }
            log.Add($"Hiding spots: {ok} fine, {fixedN} re-aimed.");
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
