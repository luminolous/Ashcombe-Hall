using System.Collections.Generic;
using System.Linq;
using Ashcombe.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ashcombe.Editor
{
    /// <summary>
    /// The team enlarged rooms by scaling whole room prefabs non-uniformly (e.g. 2.31 x 1.94 x 1.28), which also
    /// stretched every prop inside. This keeps the enlarged shell (walls, floor, posts) and moves the props out into
    /// an unscaled "&lt;Room&gt; Props" container at a uniform <see cref="CharacterScale.Value"/>:
    /// - props on the floor spread with the room (pieces against a wall stay against it),
    /// - props resting on another prop (candle on a table) move with that prop,
    /// - everything else (wall pictures, hanging lamps) keeps its spot, height scaled uniformly.
    /// Only the room level is unpacked, so each prop stays a prefab instance (setup still recognises them).
    /// </summary>
    public static class RoomPropRescaler
    {
        const string k_RoomsDir = "Assets/_3DStealthGame/Prefabs/Environment/Rooms/";
        const string k_WallsDir = "Assets/_3DStealthGame/Prefabs/Environment/Walls/";
        const float k_WallSnap = 0.8f;   // a prop this close to a wall stays against it
        const float k_FloorY = 0.15f;    // below this (room space) a prop stands on the floor

        static readonly string[] k_ShellNames = { "wall", "plane", "floor", "post", "corner", "ceiling" };

        class Unit
        {
            public Transform t;
            public Vector3 p;            // pivot in room space (unscaled prefab coordinates)
            public Bounds b;             // renderer bounds in room space
            public Quaternion rot;       // rotation relative to the room
            public Vector3 chainScale;   // product of local scales between unit and room
            public Unit support;         // prop it rests on
            public Vector3 newP;
            public bool placed;
        }

        [MenuItem("Ashcombe/Rescale Props In Scaled Rooms (open scene)")]
        static void Menu()
        {
            var log = new List<string>();
            Undo.SetCurrentGroupName("Rescale room props");
            int group = Undo.GetCurrentGroup();
            Run(SceneManager.GetActiveScene(), log);
            Undo.CollapseUndoOperations(group);
            Debug.Log("[Ashcombe] " + string.Join("\n  ", log));
        }

        public static void Run(Scene scene, List<string> log)
        {
            int rooms = 0, props = 0;
            foreach (var room in scene.GetRootGameObjects())
            {
                if (!room.name.StartsWith("Room")) continue;
                Vector3 s = room.transform.localScale;
                if ((s - Vector3.one).sqrMagnitude < 0.0001f) continue;

                var units = new List<Unit>();
                Collect(room.transform, room.transform, units);
                if (units.Count == 0) continue; // empty room blank: nothing to fix

                props += Rescale(room.transform, units);
                rooms++;
                log.Add($"{room.name}: {units.Count} prop(s) → {CharacterScale.Value}x uniform.");
            }
            log.Add(rooms == 0 ? "Props: no scaled room with props found (already done?)." : $"Props: {props} rescaled in {rooms} room(s).");
        }

        // ---------- Classification ----------

        static void Collect(Transform room, Transform node, List<Unit> units)
        {
            foreach (Transform child in node)
            {
                string path = SourcePath(child.gameObject);
                if (IsShell(child.name) || path.StartsWith(k_WallsDir)) continue;

                if (path.StartsWith(k_RoomsDir) && child != room)
                {
                    Collect(room, child, units); // nested room blank: its walls are shell, look for props inside
                    continue;
                }

                bool isProp = PrefabUtility.IsAnyPrefabInstanceRoot(child.gameObject)
                              || child.GetComponent<Renderer>() != null
                              || child.GetComponent<Light>() != null;
                if (isProp) units.Add(Measure(room, child));
                else Collect(room, child, units); // plain group ("Props", "Cooker Side"...)
            }
        }

        static bool IsShell(string name)
        {
            string n = name.ToLowerInvariant();
            return k_ShellNames.Any(n.Contains);
        }

        static string SourcePath(GameObject go)
        {
            if (!PrefabUtility.IsAnyPrefabInstanceRoot(go)) return "";
            var src = PrefabUtility.GetCorrespondingObjectFromOriginalSource(go);
            return src != null ? AssetDatabase.GetAssetPath(src) : "";
        }

        static Unit Measure(Transform room, Transform t)
        {
            var u = new Unit
            {
                t = t,
                p = room.InverseTransformPoint(t.position),
                rot = Quaternion.Inverse(room.rotation) * t.rotation,
                chainScale = Vector3.one,
            };
            for (var x = t; x != null && x != room; x = x.parent) u.chainScale = Vector3.Scale(u.chainScale, x.localScale);

            var rs = t.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) { u.b = new Bounds(u.p, Vector3.zero); return u; }
            bool has = false;
            foreach (var r in rs)
            {
                if (r is ParticleSystemRenderer) continue; // idle particle bounds sit at the world origin
                Bounds wb = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var c = wb.center + Vector3.Scale(wb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var lp = room.InverseTransformPoint(c);
                    if (!has) { u.b = new Bounds(lp, Vector3.zero); has = true; }
                    else u.b.Encapsulate(lp);
                }
            }
            return u;
        }

        // ---------- Placement ----------

        static int Rescale(Transform room, List<Unit> units)
        {
            float k = CharacterScale.Value;
            Vector3 s = room.localScale;
            Bounds shell = ShellBounds(room, units);

            // Find what each raised prop rests on: the highest floor-standing prop under its pivot.
            var bases = units.Where(u => u.b.min.y < k_FloorY).ToList();
            foreach (var u in units)
            {
                if (u.b.min.y < k_FloorY) continue;
                u.support = bases
                    .Where(b => b != u && b.b.max.y <= u.b.min.y + 0.15f &&
                                u.p.x >= b.b.min.x && u.p.x <= b.b.max.x && u.p.z >= b.b.min.z && u.p.z <= b.b.max.z)
                    .OrderByDescending(b => b.b.max.y)
                    .FirstOrDefault();
            }

            foreach (var u in units)
            {
                if (u.support != null) continue;
                u.newP = new Vector3(
                    Axis(u.p.x, u.b.min.x, u.b.max.x, shell.min.x, shell.max.x, s.x, k),
                    u.p.y * k,
                    Axis(u.p.z, u.b.min.z, u.b.max.z, shell.min.z, shell.max.z, s.z, k));
                u.placed = true;
            }
            foreach (var u in units)
            {
                if (u.placed) continue;
                u.newP = u.support.newP + (u.p - u.support.p) * k;
                u.placed = true;
            }

            // Container in the room's place, unscaled.
            var container = new GameObject($"{room.name} Props");
            SceneManager.MoveGameObjectToScene(container, room.gameObject.scene);
            Undo.RegisterCreatedObjectUndo(container, "Create props container");
            container.transform.SetPositionAndRotation(room.position, room.rotation);

            foreach (var u in units)
            {
                // Unpack only the instances wrapping this prop (room, nested room blank), never the prop itself.
                for (var outer = PrefabUtility.GetOutermostPrefabInstanceRoot(u.t.gameObject);
                     outer != null && outer != u.t.gameObject;
                     outer = PrefabUtility.GetOutermostPrefabInstanceRoot(u.t.gameObject))
                    PrefabUtility.UnpackPrefabInstance(outer, PrefabUnpackMode.OutermostRoot, InteractionMode.UserAction);

                Undo.SetTransformParent(u.t, container.transform, "Move prop");
                Undo.RecordObject(u.t, "Rescale prop");
                u.t.localPosition = u.newP;
                u.t.localRotation = u.rot;
                u.t.localScale = u.chainScale * k;

                foreach (var l in u.t.GetComponentsInChildren<Light>(true))
                {
                    Undo.RecordObject(l, "Scale light range");
                    l.range *= k;
                }
                foreach (var ps in u.t.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var main = ps.main;
                    main.scalingMode = ParticleSystemScalingMode.Hierarchy; // flames follow the prop's size
                }
            }
            return units.Count;
        }

        /// <summary>
        /// New coordinate on one horizontal axis. Props touching a wall keep touching it (distance scaled like the
        /// prop); the rest spread with the room.
        /// </summary>
        static float Axis(float p, float bMin, float bMax, float shellMin, float shellMax, float roomScale, float k)
        {
            if (bMin - shellMin < k_WallSnap) return shellMin * roomScale + (p - shellMin) * k;
            if (shellMax - bMax < k_WallSnap) return shellMax * roomScale - (shellMax - p) * k;
            return p * roomScale;
        }

        static Bounds ShellBounds(Transform room, List<Unit> units)
        {
            var propRenderers = new HashSet<Renderer>(units.SelectMany(u => u.t.GetComponentsInChildren<Renderer>(true)));
            bool has = false;
            Bounds result = default;
            foreach (var r in room.GetComponentsInChildren<Renderer>(true))
            {
                if (propRenderers.Contains(r) || r is ParticleSystemRenderer) continue;
                Bounds wb = r.bounds;
                foreach (var c in new[] { wb.min, wb.max })
                {
                    var lp = room.InverseTransformPoint(c);
                    if (!has) { result = new Bounds(lp, Vector3.zero); has = true; }
                    else result.Encapsulate(lp);
                }
            }
            return has ? result : new Bounds(Vector3.zero, Vector3.one * 10f);
        }
    }
}
