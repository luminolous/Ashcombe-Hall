using System.Collections.Generic;
using System.Linq;
using Ashcombe.Core;
using Ashcombe.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace Ashcombe.Editor
{
    /// <summary>
    /// Diagnostic, changes nothing: where can the player get out of the house? Hiding spot exits, wall pieces that
    /// are seen but not solid, and openings at the NavMesh edge that look onto the void (no floor beyond).
    /// </summary>
    public static class CollisionAudit
    {
        static int Solid => ~(GameLayers.PlayerMask | GameLayers.EnemyMask | GameLayers.InteractableMask);

        public static void RunBatch()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            Physics.SyncTransforms();
            var lines = new List<string>();
            HidingSpots(lines);
            VisualWithoutCollider(lines);
            VoidOpenings(lines);
            Kitchen(lines);
            WhyNoCollider(lines);
            FurnitureWithoutCollider(lines);
            Debug.Log("[Ashcombe] Collision audit:\n" + string.Join("\n", lines));
        }

        static string Where(Vector3 p)
        {
            // Nearest room floor by name.
            var rooms = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name.StartsWith("Room_") || t.name.StartsWith("Room ")).Where(t => t.parent == null);
            var best = rooms.Select(t => (t, b: SetupFixes.MeshBounds(t.gameObject))).Where(x => x.b.size.sqrMagnitude > 0.1f)
                .OrderBy(x => x.b.Contains(new Vector3(p.x, x.b.center.y, p.z)) ? 0 : 1).ThenBy(x => Vector2.Distance(new Vector2(x.b.center.x, x.b.center.z), new Vector2(p.x, p.z))).FirstOrDefault();
            return best.t != null ? best.t.name : "?";
        }

        static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;

        static void HidingSpots(List<string> lines)
        {
            lines.Add("== Hiding spots (player r=0.5, h=2.7) ==");
            foreach (var h in Object.FindObjectsByType<HidingSpot>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Vector3 inside = h.InsidePosition, exit = h.ExitPose.position;
                Vector3 a = inside + Vector3.up * 1.2f, b = exit + Vector3.up * 1.2f;
                bool blocked = Physics.Linecast(a, b, out RaycastHit hit, Solid, QueryTriggerInteraction.Ignore);
                // The wardrobe's own collider is expected on the way out; anything else is a wall.
                var hits = Physics.RaycastAll(a, (b - a).normalized, Vector3.Distance(a, b), Solid, QueryTriggerInteraction.Ignore)
                    .Where(x => !Wardrobe(x.collider.transform, h)).Select(x => Path(x.collider.transform)).ToList();
                bool onNav = NavMesh.SamplePosition(exit, out NavMeshHit nh, 0.6f, NavMesh.AllAreas);
                bool floor = Physics.Raycast(exit + Vector3.up * 1f, Vector3.down, out RaycastHit fh, 3f, Solid, QueryTriggerInteraction.Ignore);
                bool roomForBody = !Physics.CheckCapsule(exit + Vector3.up * 0.55f, exit + Vector3.up * 2.15f, 0.45f, Solid, QueryTriggerInteraction.Ignore);
                string verdict = hits.Count > 0 || !floor || !onNav ? "!! BAD" : (!roomForBody ? "~ tight" : "ok");
                lines.Add($"{verdict} {h.name} in {Where(inside)} inside=({inside.x:0.0},{inside.z:0.0}) exit=({exit.x:0.0},{exit.z:0.0}) facing=({h.transform.forward.x:0.0},{h.transform.forward.z:0.0}) " +
                          $"wallsOnTheWayOut=[{string.Join(", ", hits)}] exitOnNavMesh={onNav} floorUnderExit={(floor ? fh.collider.name : "NONE")} bodyFits={roomForBody}");
            }
        }

        static bool Wardrobe(Transform t, HidingSpot h)
        {
            var b = SetupFixes.MeshBounds(h.gameObject);
            return t.name.Contains("Wardrobe") || t.root.name.Contains("Props") && Vector3.Distance(t.position, h.transform.position) < 1.5f;
        }

        static readonly string[] k_WallWords = { "Wall", "Post", "EndPost", "Corner", "Window", "Door", "Gap Wall" };

        static void VisualWithoutCollider(List<string> lines)
        {
            lines.Add("== Wall-like pieces you can see but not touch ==");
            int n = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !k_WallWords.Any(w => r.name.Contains(w))) continue;
                if (r.GetComponentInParent<Door>() != null || r.GetComponentInParent<TransitionDoor>() != null || r.GetComponentInParent<ExitDoor>() != null) continue;
                var b = r.bounds;
                if (b.size.y < 1.5f) continue;
                if (b.size.x < 0.05f && b.size.z < 0.05f) continue;
                if (Solidity.IsSolid(r)) continue;
                n++;
                if (n <= 60) lines.Add($"   {Path(r.transform)} at ({b.center.x:0.0},{b.center.z:0.0}) size=({b.size.x:0.00},{b.size.y:0.00},{b.size.z:0.00}) in {Where(b.center)}");
            }
            lines.Add($"   total: {n}");
        }

        /// <summary>From each NavMesh border, look outward: an opening with no floor behind it is a way into the void.</summary>
        static void VoidOpenings(List<string> lines)
        {
            lines.Add("== Openings onto the void (NavMesh border, no wall within 1.6 m, no floor beyond) ==");
            var tri = NavMesh.CalculateTriangulation();
            var edges = new Dictionary<(int, int), int>();
            var verts = tri.vertices;
            // Weld vertices (the triangulation duplicates them per tile).
            var weld = new Dictionary<Vector3Int, int>();
            int[] id = new int[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                var k = Vector3Int.RoundToInt(verts[i] * 50f);
                if (!weld.TryGetValue(k, out id[i])) { id[i] = weld.Count; weld[k] = id[i]; }
            }
            for (int t = 0; t < tri.indices.Length; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = id[tri.indices[t + e]], b = id[tri.indices[t + (e + 1) % 3]];
                    var key = a < b ? (a, b) : (b, a);
                    edges[key] = edges.TryGetValue(key, out int c) ? c + 1 : 1;
                }
            var pos = new Vector3[weld.Count];
            for (int i = 0; i < verts.Length; i++) pos[id[i]] = verts[i];

            var found = new List<(Vector3 at, Vector3 dir, float h)>();
            foreach (var kv in edges.Where(kv => kv.Value == 1))
            {
                Vector3 p0 = pos[kv.Key.Item1], p1 = pos[kv.Key.Item2];
                float len = Vector3.Distance(p0, p1);
                Vector3 along = (p1 - p0).normalized;
                Vector3 n = Vector3.Cross(Vector3.up, along).normalized;
                for (float s = 0.25f; s < len; s += 0.5f)
                {
                    Vector3 p = p0 + along * s;
                    // Outward = the side without NavMesh.
                    Vector3 dir = NavMesh.SamplePosition(p + n * 0.3f, out _, 0.1f, NavMesh.AllAreas) ? -n : n;
                    foreach (float h in new[] { 0.6f, 1.6f, 2.8f, 3.8f })
                    {
                        Vector3 o = p + Vector3.up * h;
                        if (Physics.Raycast(o, dir, 1.6f, Solid, QueryTriggerInteraction.Ignore)) continue;
                        Vector3 beyond = p + dir * 1.6f;
                        if (Physics.Raycast(beyond + Vector3.up * 1.5f, Vector3.down, 8f, Solid, QueryTriggerInteraction.Ignore)) continue;
                        found.Add((p, dir, h));
                        break;
                    }
                }
            }
            // Cluster.
            var clusters = new List<List<(Vector3 at, Vector3 dir, float h)>>();
            foreach (var f in found)
            {
                var c = clusters.FirstOrDefault(cl => cl.Any(x => Vector3.Distance(x.at, f.at) < 1.2f));
                if (c == null) clusters.Add(new List<(Vector3, Vector3, float)> { f }); else c.Add(f);
            }
            foreach (var c in clusters.OrderByDescending(c => c.Count))
            {
                var mid = c.Aggregate(Vector3.zero, (acc, x) => acc + x.at) / c.Count;
                var near = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.enabled && k_WallWords.Any(w => r.name.Contains(w)))
                    .OrderBy(r => Vector3.Distance(r.bounds.ClosestPoint(mid), mid)).Take(3).Select(r => r.name);
                lines.Add($"   ({mid.x:0.0},{mid.y:0.0},{mid.z:0.0}) {c.Count} pts, outward ({c[0].dir.x:0.0},{c[0].dir.z:0.0}), lowest open height {c.Min(x => x.h):0.0} m, in {Where(mid)}, near [{string.Join(", ", near)}]");
            }
            lines.Add($"   total clusters: {clusters.Count}");
        }

        static void Kitchen(List<string> lines)
        {
            lines.Add("== Kitchen props: colliders ==");
            var props = GameObject.Find("Room_Kitchen Props");
            if (props == null) { lines.Add("   no Room_Kitchen Props"); return; }
            foreach (Transform t in props.transform)
            {
                var r = t.GetComponentsInChildren<Renderer>().Where(x => x.enabled).ToArray();
                if (r.Length == 0) continue;
                var b = r.Aggregate(r[0].bounds, (acc, x) => { acc.Encapsulate(x.bounds); return acc; });
                var cols = t.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger).ToArray();
                string cb = cols.Length > 0 ? string.Join(" ", cols.Select(c => $"{c.GetType().Name}[{c.bounds.min.y:0.00}..{c.bounds.max.y:0.00}]")) : "NONE";
                lines.Add($"   {t.name} visual y {b.min.y:0.00}..{b.max.y:0.00} at ({b.center.x:0.0},{b.center.z:0.0}) colliders: {cb}");
            }
        }

        static void WhyNoCollider(List<string> lines)
        {
            lines.Add("== Kitchen wall pieces: components, layer, prefab state ==");
            var kitchen = GameObject.Find("Room_Kitchen");
            if (kitchen == null) return;
            foreach (var r in kitchen.GetComponentsInChildren<MeshRenderer>(true).Where(r => k_WallWords.Any(w => r.name.Contains(w))).Take(12))
            {
                var t = r.transform;
                var all = t.GetComponents<Component>().Select(c => c == null ? "MISSING" : c.GetType().Name + (c is Collider col ? (col.enabled ? "" : "(off)") + (col.isTrigger ? "(trigger)" : "") : ""));
                var src = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
                var srcCols = src != null ? src.GetComponents<Collider>().Length : -1;
                var removed = PrefabUtility.GetRemovedComponents(PrefabUtility.GetOutermostPrefabInstanceRoot(t.gameObject) ?? t.gameObject)
                    .Count(rc => rc.containingInstanceGameObject == t.gameObject);
                lines.Add($"   {Path(t)} layer={LayerMask.LayerToName(t.gameObject.layer)} comps=[{string.Join(",", all)}] sourceColliders={srcCols} removedOverrides={removed} prefab={(src != null ? AssetDatabase.GetAssetPath(src) : "-")}");
            }
            // Compare with a room that works.
            var corridor = GameObject.Find("Room_Corridor");
            if (corridor != null)
            {
                var r = corridor.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(x => x.name.StartsWith("Wall_Straight"));
                if (r != null) lines.Add($"   (reference) {Path(r.transform)} comps=[{string.Join(",", r.GetComponents<Component>().Select(c => c == null ? "MISSING" : c.GetType().Name))}]");
            }
        }

        static void FurnitureWithoutCollider(List<string> lines)
        {
            lines.Add("== Furniture (>= 0.6 m tall, on the floor) you can walk through, all rooms ==");
            int n = 0;
            foreach (var root in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.parent == null && t.name.EndsWith("Props")))
                foreach (Transform t in root)
                {
                    var r = t.GetComponentsInChildren<MeshRenderer>().Where(x => x.enabled).ToArray();
                    if (r.Length == 0) continue;
                    var b = r.Aggregate(r[0].bounds, (acc, x) => { acc.Encapsulate(x.bounds); return acc; });
                    if (b.size.y < 0.6f || b.min.y > 0.5f) continue;
                    if (t.GetComponentsInChildren<Collider>().Any(c => c.enabled && !c.isTrigger)) continue;
                    if (Physics.OverlapBox(b.center, b.extents * 0.5f, Quaternion.identity, Solid, QueryTriggerInteraction.Ignore).Length > 0) continue;
                    n++;
                    lines.Add($"   {root.name}/{t.name} ({b.size.x:0.0}x{b.size.y:0.0}x{b.size.z:0.0}) at ({b.center.x:0.0},{b.center.z:0.0})");
                }
            lines.Add($"   total: {n}");
        }
    }
}
