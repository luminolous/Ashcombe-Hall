using System.Collections.Generic;
using System.Linq;
using Ashcombe.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Ashcombe.Editor
{
    /// <summary>Diagnostic, changes nothing: candles (lightable or not) and lamps (lights, flicker) in Ashcombe.unity.</summary>
    public static class SceneInspector
    {
        public static void CandlesAndLampsBatch()
        {
            EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            var lines = new List<string>();
            var controllers = Object.FindObjectsByType<CandleLight>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var gargoyle = Object.FindAnyObjectByType<Ashcombe.AI.Gargoyle>(FindObjectsInactive.Include);
            if (gargoyle != null) lines.Add($"Gargoyle at {gargoyle.transform.position}");

            lines.Add("== Candle-like objects (not generated) ==");
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (t.name.IndexOf("candle", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (t.root.name.StartsWith("_Ashcombe Systems") || t.root.name.StartsWith("Ritual Wing")) continue;
                if (t.parent != null && t.parent.name.IndexOf("candle", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                var src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(t.gameObject);
                var p = t.position;
                var near = controllers.OrderBy(c => Vector2.Distance(new Vector2(c.transform.position.x, c.transform.position.z), new Vector2(p.x, p.z))).FirstOrDefault();
                float d = near != null ? Vector2.Distance(new Vector2(near.transform.position.x, near.transform.position.z), new Vector2(p.x, p.z)) : 99f;
                lines.Add($"{Path(t)} active={t.gameObject.activeInHierarchy} pos=({p.x:0.0},{p.y:0.0},{p.z:0.0}) prefab={(src != null ? AssetDatabase.GetAssetPath(src) : "-")} nearestCandleLight={d:0.00}m" +
                          (gargoyle != null ? $" toGargoyle={Vector3.Distance(p, gargoyle.transform.position):0.0}m" : ""));
            }

            lines.Add("== Lamps ==");
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (t.name.IndexOf("lamp", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (t.parent != null && t.parent.name.IndexOf("lamp", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                var lights = t.GetComponentsInChildren<Light>(true);
                var scripts = t.GetComponentsInChildren<MonoBehaviour>(true).Where(m => m != null).Select(m => m.GetType().Name).Distinct();
                var lightsNear = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => !l.transform.IsChildOf(t) && Vector3.Distance(l.transform.position, t.position) < 1.2f);
                lines.Add($"{Path(t)} active={t.gameObject.activeInHierarchy} lights={lights.Length} [{string.Join(",", lights.Select(l => $"{l.type}/{l.intensity:0.0}/{l.range:0.0}"))}] scripts=[{string.Join(",", scripts)}] lightsWithin1.2m=[{string.Join(",", lightsNear.Select(l => Path(l.transform)))}]");
            }
            Debug.Log("[Ashcombe] Inspect:\n" + string.Join("\n", lines));
        }

        static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;

        /// <summary>Everything around a point: renderers, colliders (layer, trigger), for "can I walk through here?".</summary>
        public static void AroundPointBatch()
        {
            EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-at");
            var xyz = (i >= 0 ? args[i + 1] : "12.4,1,-12.8").Split(',').Select(float.Parse).ToArray();
            Vector3 c = new Vector3(xyz[0], xyz[1], xyz[2]);
            float radius = i >= 0 && args.Length > i + 2 && float.TryParse(args[i + 2], out var rr) ? rr : 4f;
            var lines = new List<string> { $"Around {c} (r {radius}):" };
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r => r.enabled && Vector3.Distance(r.bounds.ClosestPoint(c), c) < radius).OrderBy(r => Vector3.Distance(r.bounds.center, c)))
            {
                var b = r.bounds;
                var cols = r.GetComponentsInParent<Collider>(true).Concat(r.GetComponentsInChildren<Collider>(true)).Distinct()
                    .Select(col => $"{col.GetType().Name}{(col.enabled ? "" : "(off)")}{(col.isTrigger ? "(trig)" : "")}@{LayerMask.LayerToName(col.gameObject.layer)}");
                lines.Add($"  R {Path(r.transform)} [{LayerMask.LayerToName(r.gameObject.layer)}] min({b.min.x:0.00},{b.min.y:0.00},{b.min.z:0.00}) max({b.max.x:0.00},{b.max.y:0.00},{b.max.z:0.00}) cols=[{string.Join(" ", cols)}]");
            }
            foreach (var col in Physics.OverlapSphere(c, radius, ~0, QueryTriggerInteraction.Collide))
                lines.Add($"  C {Path(col.transform)} {col.GetType().Name} trig={col.isTrigger} layer={LayerMask.LayerToName(col.gameObject.layer)} min({col.bounds.min.x:0.00},{col.bounds.min.z:0.00}) max({col.bounds.max.x:0.00},{col.bounds.max.z:0.00}) y {col.bounds.min.y:0.00}..{col.bounds.max.y:0.00}");
            Debug.Log("[Ashcombe] " + string.Join(System.Environment.NewLine, lines));
        }

        /// <summary>Read-only: can each eye hear the music box from each point of its route? (straight line, walls)</summary>
        public static void NoiseReachBatch()
        {
            EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            Physics.SyncTransforms();
            var lines = new List<string>();
            var box = Object.FindAnyObjectByType<Ashcombe.Puzzles.MusicBox>(FindObjectsInactive.Include);
            Vector3 src = box.transform.position;
            lines.Add($"Music box at ({src.x:0.0},{src.y:0.0},{src.z:0.0}) radius {box.noiseRadius} m, every {box.noiseInterval} s for {box.playSeconds} s");

            // Size of the house for scale.
            var floors = Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None).Where(c => c.bounds.size.y < 0.2f && c.bounds.size.x > 4f).ToArray();
            var house = floors.Where(f => f.bounds.center.x < 120f).Aggregate(new Bounds(src, Vector3.zero), (b, f) => { b.Encapsulate(f.bounds); return b; });
            lines.Add($"House floor bounds x {house.min.x:0}..{house.max.x:0} ({house.size.x:0} m), z {house.min.z:0}..{house.max.z:0} ({house.size.z:0} m)");

            foreach (var brain in Object.FindObjectsByType<Ashcombe.AI.GhostBrain>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var per = brain.GetComponent<Ashcombe.AI.GhostPerception>();
                var sus = brain.GetComponent<Ashcombe.AI.SuspicionMeter>();
                lines.Add($"== {brain.name}: hearing x{per.hearingMultiplier}, wallMuffling {per.wallMuffling}, eye height {per.eyeHeight}, puzzleGain {sus.puzzleGain}, noiseCap {sus.noiseCap}, suspicious at {brain.suspiciousThreshold}, roam={brain.roam}");
                var pts = new List<(string, Vector3)> { ("start", brain.transform.position) };
                if (brain.route != null)
                    for (int i = 0; i < brain.route.Count; i++) pts.Add(($"route {i}", brain.route.GetPosition(i)));
                foreach (var (label, at) in pts)
                {
                    Vector3 ear = at + Vector3.up * per.eyeHeight;
                    float dist = Vector3.Distance(at, src);
                    bool clear = !Physics.Linecast(ear, src + Vector3.up * 0.3f, Ashcombe.Core.GameLayers.SightBlockerMask, QueryTriggerInteraction.Ignore);
                    float radius = box.noiseRadius * per.hearingMultiplier;
                    var path0 = new UnityEngine.AI.NavMeshPath();
                    UnityEngine.AI.NavMesh.SamplePosition(at, out var a0, 3f, UnityEngine.AI.NavMesh.AllAreas);
                    UnityEngine.AI.NavMesh.SamplePosition(src, out var b0, 3f, UnityEngine.AI.NavMesh.AllAreas);
                    UnityEngine.AI.NavMesh.CalculatePath(a0.position, b0.position, UnityEngine.AI.NavMesh.AllAreas, path0);
                    float walk0 = path0.status == UnityEngine.AI.NavMeshPathStatus.PathComplete ? 0f : float.PositiveInfinity;
                    for (int k = 1; k < path0.corners.Length; k++) walk0 += Vector3.Distance(path0.corners[k - 1], path0.corners[k]);
                    float heardAt = clear ? dist : Mathf.Min(dist / per.wallMuffling, walk0);
                    float loud = heardAt <= radius ? 1f - heardAt / radius : 0f;
                    float gain = loud > 0f ? sus.puzzleGain * Mathf.Lerp(0.35f, 1f, loud) : 0f;
                    var path = new UnityEngine.AI.NavMeshPath();
                    UnityEngine.AI.NavMesh.SamplePosition(at, out var a, 3f, UnityEngine.AI.NavMesh.AllAreas);
                    UnityEngine.AI.NavMesh.SamplePosition(src, out var b, 3f, UnityEngine.AI.NavMesh.AllAreas);
                    UnityEngine.AI.NavMesh.CalculatePath(a.position, b.position, UnityEngine.AI.NavMesh.AllAreas, path);
                    float walk = 0f;
                    for (int k = 1; k < path.corners.Length; k++) walk += Vector3.Distance(path.corners[k - 1], path.corners[k]);
                    lines.Add($"   {label,-8} ({at.x:0.0},{at.z:0.0}) in {Room(at)}: straight {dist:0.0} m, {(clear ? "open line" : "through walls")}, sound travels {heardAt:0.0} of {radius:0.0} m -> " +
                              (loud > 0f ? $"HEARS (loudness {loud:0.00}, +{gain:0} suspicion per beat)" : "DOES NOT HEAR") + $", walking distance {walk:0.0} m");
                }
            }

            // Mirror + cipher.
            var cipher = Object.FindAnyObjectByType<Ashcombe.Puzzles.CandleCipher>(FindObjectsInactive.Include);
            if (cipher != null)
            {
                var so = new SerializedObject(cipher);
                var mirror = so.FindProperty("mirror")?.objectReferenceValue as Transform;
                var code = so.FindProperty("code")?.objectReferenceValue as Component;
                lines.Add($"== Candle cipher at {cipher.transform.position}; mirror = {(mirror != null ? Path(mirror) + " " + mirror.position : "none")}; code text at {(code != null ? code.transform.position.ToString() : "none")}");
                var mr = mirror != null ? mirror.GetComponentInChildren<Renderer>() : null;
                if (mr != null) lines.Add($"   mirror renderer active={mr.gameObject.activeInHierarchy} enabled={mr.enabled} bounds {mr.bounds.min} .. {mr.bounds.max}");
            }
            Debug.Log("[Ashcombe] Noise reach:" + System.Environment.NewLine + string.Join(System.Environment.NewLine, lines));
        }

        static string Room(Vector3 p)
        {
            var best = Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None)
                .Where(c => c.bounds.size.y < 0.2f && c.bounds.size.x > 3f && c.bounds.Contains(new Vector3(p.x, c.bounds.center.y, p.z)))
                .OrderBy(c => c.bounds.size.x * c.bounds.size.z).FirstOrDefault();
            if (best == null) return "?";
            var t = best.transform;
            while (t.parent != null && !t.name.StartsWith("Room")) t = t.parent;
            return t.name;
        }
        /// <summary>Read-only: every room's floor bounds, its doorways' neighbours, and its distance to the Watcher.</summary>
        public static void RoomsBatch()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            var watcher = Object.FindAnyObjectByType<Ashcombe.AI.Gargoyle>();
            Vector3 w = watcher != null ? watcher.transform.position : Vector3.zero;
            var lines = new List<string> { $"Watcher at {w}" };
            foreach (var root in scene.GetRootGameObjects().Where(g => g.name.StartsWith("Room") && !g.name.EndsWith("Props")))
            {
                var floors = root.GetComponentsInChildren<Collider>().Where(c => c.bounds.size.y < 0.3f && c.bounds.size.x * c.bounds.size.z > 4f).ToArray();
                if (floors.Length == 0) { lines.Add($"{root.name}: no floor"); continue; }
                Bounds b = floors[0].bounds; foreach (var f in floors) b.Encapsulate(f.bounds);
                Vector3 closest = b.ClosestPoint(new Vector3(w.x, b.center.y, w.z));
                var props = scene.GetRootGameObjects().FirstOrDefault(g => g.name == root.name + " Props");
                string inside = string.Join(", ", Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                    .Where(t => t.parent != null && (t.parent.name.EndsWith("Props") || t.parent.parent == null) && b.Contains(new Vector3(t.position.x, b.center.y, t.position.z))
                                && t.GetComponentInChildren<Renderer>() != null && !t.name.StartsWith("Wall") && !t.name.StartsWith("Post") && !t.name.StartsWith("Floor") && t.root != root.transform)
                    .Select(t => t.name).Distinct().Take(14));
                lines.Add($"{root.name}: x {b.min.x:0.0}..{b.max.x:0.0} z {b.min.z:0.0}..{b.max.z:0.0} ({b.size.x:0.0} x {b.size.z:0.0} m), {Vector3.Distance(closest, new Vector3(w.x, b.center.y, w.z)):0.0} m from the Watcher | {inside}");
            }
            foreach (var g in Object.FindObjectsByType<Ashcombe.AI.GhostBrain>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                lines.Add($"enemy {g.name} at {g.transform.position}" + (g.route != null ? $" route {string.Join(" ", Enumerable.Range(0, g.route.Count).Select(i => { var p = g.route.GetPosition(i); return $"({p.x:0},{p.z:0})"; }))}" : ""));
            foreach (var h in Object.FindObjectsByType<HidingSpot>(FindObjectsSortMode.None)) lines.Add($"hiding spot {h.name} at {h.transform.position}");
            foreach (var c in Object.FindObjectsByType<CandleLight>(FindObjectsInactive.Include, FindObjectsSortMode.None)) lines.Add($"candle {c.name} at {c.transform.position}");
            Debug.Log("[Ashcombe] Rooms:\n  " + string.Join("\n  ", lines));
        }

        /// <summary>Read-only: where the walk from the Watcher corridor enters the storage room, and what stands there.</summary>
        public static void StorageEntranceBatch()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            var lines = new List<string>();
            var from = new Vector3(-8.5f, 0f, -31f);  // Watcher corridor
            var to = new Vector3(-10.8f, 0f, -38.5f); // storage room middle
            UnityEngine.AI.NavMesh.SamplePosition(from, out var a, 3f, UnityEngine.AI.NavMesh.AllAreas);
            UnityEngine.AI.NavMesh.SamplePosition(to, out var b, 3f, UnityEngine.AI.NavMesh.AllAreas);
            var path = new UnityEngine.AI.NavMeshPath();
            UnityEngine.AI.NavMesh.CalculatePath(a.position, b.position, UnityEngine.AI.NavMesh.AllAreas, path);
            lines.Add($"path {path.status}: " + string.Join(" ", path.corners.Select(c => $"({c.x:0.0},{c.z:0.0})")));
            // Where the path crosses z = -34.2 (the shared wall line).
            Vector3 cross = Vector3.zero;
            for (int i = 1; i < path.corners.Length; i++)
            {
                var p = path.corners[i - 1]; var q = path.corners[i];
                if ((p.z + 34.2f) * (q.z + 34.2f) <= 0f) { float t = (-34.2f - p.z) / (q.z - p.z); cross = Vector3.Lerp(p, q, t); }
            }
            lines.Add($"crossing at ({cross.x:0.00}, {cross.z:0.00})");
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                         .Where(t => t.GetComponent<Renderer>() != null || t.GetComponent<Ashcombe.World.Door>() != null)
                         .Where(t => Vector2.Distance(new Vector2(t.position.x, t.position.z), new Vector2(cross.x, cross.z)) < 4f)
                         .OrderBy(t => Vector2.Distance(new Vector2(t.position.x, t.position.z), new Vector2(cross.x, cross.z))))
            {
                var r = t.GetComponent<Renderer>();
                string bounds = r != null ? $" bounds x {r.bounds.min.x:0.00}..{r.bounds.max.x:0.00} z {r.bounds.min.z:0.00}..{r.bounds.max.z:0.00} y {r.bounds.min.y:0.00}..{r.bounds.max.y:0.00}" : "";
                lines.Add($"  {t.name} (root {t.root.name}, parent {t.parent?.name}) at ({t.position.x:0.00},{t.position.z:0.00}){bounds} door {t.GetComponent<Ashcombe.World.Door>() != null}");
            }
            Debug.Log("[Ashcombe] Storage entrance:\n  " + string.Join("\n  ", lines));
        }

        /// <summary>Read-only: the Monster Mutant model (size, bones, clips) and the Kitchen Cabinet / boxes / keys sizes.</summary>
        public static void AssetProbeBatch()
        {
            var lines = new List<string>();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/MonsterMutant 7/Prefab/Base mesh MonsterMutant7 skin1.prefab");
            if (model != null)
            {
                var go = (GameObject)Object.Instantiate(model);
                var rs = go.GetComponentsInChildren<Renderer>();
                Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                lines.Add($"Mutant: bounds {b.size} centre {b.center}, renderers {rs.Length}, animator {(go.GetComponentInChildren<Animator>() != null)}, ctrl {go.GetComponentInChildren<Animator>()?.runtimeAnimatorController?.name}");
                foreach (var r in rs) lines.Add($"  renderer {r.name} {r.GetType().Name} mats {string.Join(",", r.sharedMaterials.Select(m => m != null ? m.name + "/" + m.shader.name : "null"))}");
                foreach (var t in go.GetComponentsInChildren<Transform>().Where(t => t.name.ToLower().Contains("head") || t.name.ToLower().Contains("hip") || t.name.ToLower().Contains("pelvis") || t.parent == go.transform || (t.parent != null && t.parent.parent == go.transform)))
                    lines.Add($"  bone {t.name} parent {t.parent?.name} pos {t.position}");
                Object.DestroyImmediate(go);
            }
            foreach (var name in new[] { "idle1", "walk2", "run1", "run2", "attack1", "attack2", "rage", "gethit1" })
            {
                string path = $"Assets/MonsterMutant 7/Animations/MutantMonster2@{name}.fbx";
                var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (clip == null) { lines.Add($"clip {name}: none"); continue; }
                var bindings = AnimationUtility.GetCurveBindings(clip);
                var rootPos = bindings.Where(c => c.propertyName == "m_LocalPosition.z" && c.path.Split('/').Length <= 2).ToList();
                string drift = string.Join(" ", rootPos.Select(c => { var cv = AnimationUtility.GetEditorCurve(clip, c); return $"{c.path}:z {cv.keys.First().value:0.00}->{cv.keys.Last().value:0.00}"; }));
                lines.Add($"clip {name}: {clip.length:0.00}s loop {clip.isLooping} motionNode '{imp?.motionNodeName}' avgSpeed {clip.averageSpeed} drift {drift}");
            }
            foreach (var path in new[] { "Assets/Kitchen Cabinet/Prefabs/Kitchen_Cabinet_02.fbx", "Assets/Gabies_Assets/Keys/Prefabs/Simple_02.prefab", "Assets/Gabies_Assets/Keys/Prefabs/SImple_03.prefab",
                         "Assets/Abandoned World/Wood Box Free/Prefabs/SM_WoodBox_1.prefab", "Assets/Abandoned World/Wood Box Free/Prefabs/SM_WoodBox_5.prefab", "Assets/Abandoned World/Wood Box Free/Prefabs/SM_WoodBox_9.prefab",
                         "Assets/Abandoned World/Wood Box Free/Prefabs/SM_CardboardBox_1.prefab", "Assets/MonsterMutant 7/Stand/Stand.obj" })
            {
                var a = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (a == null) { lines.Add($"{path}: missing"); continue; }
                var go = (GameObject)Object.Instantiate(a);
                var rs = go.GetComponentsInChildren<Renderer>();
                Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                lines.Add($"{System.IO.Path.GetFileName(path)}: size {b.size} min.y {b.min.y:0.00} colliders {go.GetComponentsInChildren<Collider>().Length} mats {string.Join(",", rs.SelectMany(r => r.sharedMaterials).Select(m => m != null ? m.name + "/" + m.shader.name : "null").Distinct())}");
                Object.DestroyImmediate(go);
            }
            Debug.Log("[Ashcombe] Asset probe:\n  " + string.Join("\n  ", lines));
        }
        /// <summary>Read-only: can each Watcher see a crouching player behind the boxes and crates near it?</summary>
        public static void WatcherCoverBatch()
        {
            EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            Physics.SyncTransforms();
            var lines = new List<string>();
            var player = Object.FindAnyObjectByType<Ashcombe.Player.PlayerController>();
            float chestY = player.crouchHeight * 0.6f, eyeY = player.crouchEyeHeight;
            foreach (var g in Object.FindObjectsByType<Ashcombe.AI.Gargoyle>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var per = g.GetComponent<Ashcombe.AI.GhostPerception>();
                Vector3 eye = per.EyePosition;
                lines.Add($"Watcher {g.name} at {g.transform.position} eye {eye} fwd {g.transform.forward} dark {per.darkViewDistance} lit {per.litViewDistance} fov {per.fieldOfView} prox {per.proximityRadius}");
                foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                {
                    string n = r.name.ToLower();
                    if (!(n.Contains("box") || n.Contains("crate") || n.Contains("barrel"))) continue;
                    Bounds b = r.bounds;
                    if (Vector3.Distance(b.center, eye) > 24f) continue;
                    Vector3 dir = b.center - eye; dir.y = 0f; dir.Normalize();
                    Vector3 behind = b.center + dir * (Mathf.Max(b.extents.x, b.extents.z) + 0.6f);
                    float floor = b.min.y;
                    string Test(float h)
                    {
                        Vector3 to = new Vector3(behind.x, floor + h, behind.z);
                        return Physics.Linecast(eye, to, out var hit, Ashcombe.Core.GameLayers.SightBlockerMask, QueryTriggerInteraction.Ignore)
                            ? "blocked by " + hit.collider.name : "SEEN";
                    }
                    var cols = r.GetComponentsInParent<Collider>(true).Concat(r.GetComponentsInChildren<Collider>(true)).Distinct()
                        .Select(c => $"{c.GetType().Name}{(c.enabled ? "" : "(off)")}{(c.isTrigger ? "(trigger)" : "")} L{c.gameObject.layer} on {c.name}");
                    string path = r.transform.parent != null ? r.transform.parent.name + "/" + r.name : r.name;
                    lines.Add($"  {path} size {b.size} top {b.max.y:0.00} dist {Vector3.Distance(b.center, eye):0.0}: chest {Test(chestY)}, eyes {Test(eyeY)} | colliders [{string.Join("; ", cols)}]");
                }
            }
            Debug.Log("[Ashcombe] Watcher cover:\n" + string.Join("\n", lines));
        }
    }
}
