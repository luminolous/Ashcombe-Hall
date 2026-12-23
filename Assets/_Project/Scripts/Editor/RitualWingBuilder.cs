using System.Collections.Generic;
using Ashcombe.Core;
using Ashcombe.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ashcombe.Editor
{
    /// <summary>
    /// Generates the Ritual Wing in the open scene from <see cref="RitualWingSettings"/>:
    /// floor/ceiling tiles, tutorial modular walls on the outline, posts at corners, proximity candles
    /// down the corridor, a placeholder sigil circle + altar, and two linked TransitionDoors
    /// (main map ↔ wing). Rebuilding replaces the previous wing and keeps the main-map door.
    /// </summary>
    public static class RitualWingBuilder
    {
        const string k_RootName = "Ritual Wing (Generated)";
        const string k_MainDoorName = "Door_ToRitualWing";
        const string k_ReturnDoorName = "Door_ReturnToHall";
        const string k_SettingsPath = "Assets/_Project/Data/RitualWingSettings.asset";
        const string k_GeneratedMaterials = "Assets/_Project/Art/Materials/Generated";
        const string k_GeneratedMeshes = "Assets/_Project/Art/Meshes/Generated";

        const string k_WallDir = "Assets/_3DStealthGame/Prefabs/Environment/Walls/";
        static readonly string[] k_WallVariants = { "Wall_Straight_A", "Wall_Straight_B", "Wall_Straight_C", "Wall_Straight_D" };
        const string k_Post = k_WallDir + "Post.prefab";
        const string k_Candle = "Assets/_3DStealthGame/Prefabs/Environment/Decorations/Diningroom/Candlestick.prefab";
        const string k_MatDir = "Assets/_3DStealthGame/Art/Materials/";

        static readonly Vector2Int[] k_Dirs = { Vector2Int.down, Vector2Int.up, Vector2Int.left, Vector2Int.right };

        // ---------- Menu ----------

        [MenuItem("Ashcombe/Ritual Wing/Select Settings")]
        static void SelectSettings()
        {
            Selection.activeObject = LoadOrCreateSettings();
            EditorGUIUtility.PingObject(Selection.activeObject);
        }

        [MenuItem("Ashcombe/Ritual Wing/Build or Rebuild In Open Scene")]
        public static void Build()
        {
            var settings = LoadOrCreateSettings();
            Scene scene = SceneManager.GetActiveScene();

            if (!EditorUtility.DisplayDialog("Build Ritual Wing",
                    $"Generate the Ritual Wing in '{scene.name}' at {settings.origin}?\n\n" +
                    "A previous generated wing is replaced. The main-map door (if placed) is kept and relinked.",
                    "Build", "Cancel"))
                return;

            BuildInScene(scene);
        }

        /// <summary>Builds (or rebuilds) the wing without asking. Used by batch setup.</summary>
        internal static void BuildInScene(Scene scene)
        {
            var settings = LoadOrCreateSettings();
            Undo.SetCurrentGroupName("Build Ritual Wing");
            int group = Undo.GetCurrentGroup();

            foreach (var go in scene.GetRootGameObjects())
                if (go.name == k_RootName) Undo.DestroyObjectImmediate(go);

            var root = new GameObject(k_RootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            Undo.RegisterCreatedObjectUndo(root, "Create Ritual Wing");
            root.transform.position = settings.origin;
            root.transform.localScale = Vector3.one * settings.scale; // whole wing at the 1.5x character scale

            var corridorCells = Cells(settings.corridor);
            var ritualCells = Cells(new List<RectInt> { settings.ritualRoom });
            var allCells = new HashSet<Vector2Int>(corridorCells);
            allCells.UnionWith(ritualCells);

            WallMetrics wall = MeasureWall();
            float wallHeight = wall.height;

            BuildFloorAndCeiling(root.transform, settings, allCells, ritualCells, wallHeight);
            BuildWalls(root.transform, settings, allCells, ritualCells);
            BuildPosts(root.transform, allCells);
            BuildCorridorCandles(root.transform, settings);
            BuildRitualRoom(root.transform, settings);
            BuildReturnDoor(root.transform, settings, wall);
            bool linked = LinkDoors(scene, root.transform);

            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = root;
            Debug.Log($"[Ashcombe] Ritual Wing built at {settings.origin} ({allCells.Count} cells, wall height {wallHeight:0.00} m, " +
                      $"wall face {wall.innerFace:0.00} m).");
            if (!linked)
                Debug.LogWarning($"[Ashcombe] No '{k_MainDoorName}' in the main map yet. Select a wall piece at the end of the main " +
                                 "corridor (room side) and run Ashcombe > Ritual Wing > Place Main-Map Door On Selected Wall.");
        }

        // ---------- Settings ----------

        static RitualWingSettings LoadOrCreateSettings()
        {
            var s = AssetDatabase.LoadAssetAtPath<RitualWingSettings>(k_SettingsPath);
            if (s != null) return s;

            s = ScriptableObject.CreateInstance<RitualWingSettings>();
            s.corridorFloor = Mat("Floors/Floor_WoodPlanks.mat");
            s.ritualFloor = Mat("Floors/Floor_Bathroom.mat");
            s.ceiling = Mat("Wallls/Black.mat");
            s.ritualWallOverride = Mat("Wallls/Grey.mat");
            s.sigilMaterial = Mat("Wallls/Black.mat");
            s.altarMaterial = Mat("Wallls/Grey.mat");

            DoorTools.EnsureFolder("Assets/_Project/Data");
            AssetDatabase.CreateAsset(s, k_SettingsPath);
            AssetDatabase.SaveAssets();
            return s;
        }

        static Material Mat(string relative) => AssetDatabase.LoadAssetAtPath<Material>(k_MatDir + relative);

        // ---------- Geometry ----------

        static HashSet<Vector2Int> Cells(List<RectInt> rects)
        {
            var set = new HashSet<Vector2Int>();
            foreach (var r in rects)
                for (int x = r.xMin; x < r.xMax; x++)
                for (int y = r.yMin; y < r.yMax; y++)
                    set.Add(new Vector2Int(x, y));
            return set;
        }

        internal struct WallMetrics
        {
            public float height;
            /// <summary>Distance from a wall piece's pivot line to its room-side face (local +Z).</summary>
            public float innerFace;
        }

        internal static WallMetrics MeasureWall()
        {
            var result = new WallMetrics { height = 2.6f, innerFace = 0.15f };
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_WallDir + k_WallVariants[0] + ".prefab");
            if (prefab == null) return result;

            var temp = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            try
            {
                temp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var rs = temp.GetComponentsInChildren<Renderer>();
                if (rs.Length == 0) return result;
                Bounds b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                result.height = b.max.y;
                result.innerFace = Mathf.Max(0f, b.max.z); // yaw 0 faces +Z, into the room
                return result;
            }
            finally
            {
                Object.DestroyImmediate(temp);
            }
        }

        static void BuildFloorAndCeiling(Transform root, RitualWingSettings s, HashSet<Vector2Int> cells,
            HashSet<Vector2Int> ritual, float height)
        {
            var floors = Child(root, "Floor");

            var corridorOnly = new HashSet<Vector2Int>(cells);
            corridorOnly.ExceptWith(ritual);

            // UVs are in world metres / floorTextureMeters, so the base materials are copied with tiling reset to 1.
            float uvScale = 1f / Mathf.Max(0.1f, s.floorTextureMeters);
            Surface(floors, "CorridorFloor", corridorOnly, 0f, false, Tiled(s.corridorFloor, "Wing_CorridorFloor"), uvScale);
            Surface(floors, "RitualFloor", ritual, 0f, false, Tiled(s.ritualFloor, "Wing_RitualFloor"), uvScale);
            Surface(root, "Ceiling", cells, height, true, Tiled(s.ceiling, "Wing_Ceiling"), uvScale);

            // One thin box per rect for walking on.
            var rects = new List<RectInt>(s.corridor) { s.ritualRoom };
            foreach (var r in rects)
            {
                var col = new GameObject("FloorCollider");
                col.transform.SetParent(floors, false);
                col.transform.localPosition = new Vector3(r.center.x, -0.05f, r.center.y);
                col.isStatic = true;
                col.AddComponent<BoxCollider>().size = new Vector3(r.width, 0.1f, r.height);
            }
        }

        /// <summary>One mesh (one quad per cell) saved as an asset, so the hierarchy stays clean.</summary>
        static void Surface(Transform parent, string name, HashSet<Vector2Int> cells, float y, bool facingDown,
            Material mat, float uvScale)
        {
            if (cells.Count == 0) return;

            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            foreach (var c in cells)
            {
                int i = verts.Count;
                verts.Add(new Vector3(c.x, y, c.y));
                verts.Add(new Vector3(c.x, y, c.y + 1));
                verts.Add(new Vector3(c.x + 1, y, c.y + 1));
                verts.Add(new Vector3(c.x + 1, y, c.y));
                foreach (var v in verts.GetRange(i, 4)) uvs.Add(new Vector2(v.x, v.z) * uvScale);

                if (facingDown) tris.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
                else tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }

            var mesh = new Mesh { name = $"RitualWing_{name}" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();

            DoorTools.EnsureFolder(k_GeneratedMeshes);
            string path = $"{k_GeneratedMeshes}/{mesh.name}.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.isStatic = true;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            if (mat != null) mr.sharedMaterial = mat;
            if (facingDown) go.AddComponent<MeshCollider>().sharedMesh = mesh; // ceiling: stops a jump (floors have box colliders)
        }

        /// <summary>Copy of <paramref name="src"/> with tiling reset (UVs carry the scale), saved under Generated/.</summary>
        internal static Material Tiled(Material src, string name)
        {
            if (src == null) return null;
            DoorTools.EnsureFolder(k_GeneratedMaterials);
            string path = $"{k_GeneratedMaterials}/{name}.mat";

            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(src) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.CopyPropertiesFromMaterial(src);
            }

            mat.mainTextureScale = Vector2.one;
            mat.mainTextureOffset = Vector2.zero;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void BuildWalls(Transform root, RitualWingSettings s, HashSet<Vector2Int> cells, HashSet<Vector2Int> ritual)
        {
            var parent = Child(root, "Walls");
            var variants = new List<GameObject>();
            foreach (var v in k_WallVariants)
            {
                var p = AssetDatabase.LoadAssetAtPath<GameObject>(k_WallDir + v + ".prefab");
                if (p != null) variants.Add(p);
            }
            if (variants.Count == 0)
            {
                Debug.LogError("[Ashcombe] Tutorial wall prefabs not found.");
                return;
            }

            var rng = new System.Random(s.seed);
            foreach (var c in cells)
            {
                foreach (var d in k_Dirs)
                {
                    if (cells.Contains(c + d)) continue;

                    // Tutorial convention (from Room Blanks): forward faces into the room, and the pivot is at one END
                    // of the 1 m piece, which extends along its local -X. So the pivot goes on the far edge vertex.
                    Vector3 pos;
                    float yaw;
                    if (d == Vector2Int.down) { pos = new Vector3(c.x + 1f, 0f, c.y); yaw = 0f; }            // spans -x
                    else if (d == Vector2Int.up) { pos = new Vector3(c.x, 0f, c.y + 1f); yaw = 180f; }       // spans +x
                    else if (d == Vector2Int.left) { pos = new Vector3(c.x, 0f, c.y); yaw = 90f; }           // spans +z
                    else { pos = new Vector3(c.x + 1f, 0f, c.y + 1f); yaw = 270f; }                          // spans -z

                    var prefab = variants[rng.Next(variants.Count)];
                    var wall = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                    wall.transform.localPosition = pos;
                    wall.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);

                    Material over = ritual.Contains(c) ? s.ritualWallOverride : s.corridorWallOverride;
                    if (over != null)
                        foreach (var r in wall.GetComponentsInChildren<Renderer>())
                        {
                            var mats = r.sharedMaterials;
                            for (int i = 0; i < mats.Length; i++) mats[i] = over;
                            r.sharedMaterials = mats;
                        }
                }
            }
        }

        static void BuildPosts(Transform root, HashSet<Vector2Int> cells)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_Post);
            if (prefab == null) return;
            var parent = Child(root, "Posts");

            // Collect outline edges per vertex; a vertex touching both a horizontal and a vertical edge is a corner.
            var horizontal = new HashSet<Vector2Int>();
            var vertical = new HashSet<Vector2Int>();
            foreach (var c in cells)
            {
                if (!cells.Contains(c + Vector2Int.down)) { horizontal.Add(c); horizontal.Add(c + Vector2Int.right); }
                if (!cells.Contains(c + Vector2Int.up)) { horizontal.Add(c + Vector2Int.up); horizontal.Add(c + Vector2Int.one); }
                if (!cells.Contains(c + Vector2Int.left)) { vertical.Add(c); vertical.Add(c + Vector2Int.up); }
                if (!cells.Contains(c + Vector2Int.right)) { vertical.Add(c + Vector2Int.right); vertical.Add(c + Vector2Int.one); }
            }

            foreach (var v in horizontal)
            {
                if (!vertical.Contains(v)) continue;
                var post = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                post.transform.localPosition = new Vector3(v.x, 0f, v.y);
            }
        }

        // ---------- Candles ----------

        static void BuildCorridorCandles(Transform root, RitualWingSettings s)
        {
            var parent = Child(root, "Corridor Candles");
            bool left = true;

            for (int i = 0; i < s.corridor.Count; i++)
            {
                RectInt r = s.corridor[i];
                bool northSouth = r.height >= r.width;
                float start = (northSouth ? r.yMin : r.xMin) + 1.5f;
                float end = (northSouth ? r.yMax : r.xMax) - 0.5f;

                for (float t = start; t < end; t += s.candleSpacing)
                {
                    Vector2 p = northSouth
                        ? new Vector2(left ? r.xMin + 0.45f : r.xMax - 0.45f, t)
                        : new Vector2(t, left ? r.yMin + 0.45f : r.yMax - 0.45f);
                    left = !left;

                    // Skip the overlap with other rects (bends), where the sides are open.
                    if (InOtherRect(s, i, p)) continue;

                    Candle(parent, new Vector3(p.x, 0f, p.y), s, proximity: true);
                }
            }
        }

        static bool InOtherRect(RitualWingSettings s, int self, Vector2 p)
        {
            for (int j = 0; j < s.corridor.Count; j++)
            {
                if (j == self) continue;
                var r = s.corridor[j];
                if (p.x >= r.xMin && p.x <= r.xMax && p.y >= r.yMin && p.y <= r.yMax) return true;
            }
            return false;
        }

        static GameObject Candle(Transform parent, Vector3 localPos, RitualWingSettings s, bool proximity)
        {
            var root = new GameObject(proximity ? "ProximityCandle" : "Candle");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_Candle);
            if (prefab != null) PrefabUtility.InstantiatePrefab(prefab, root.transform);

            var light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(root.transform, false);
            light.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            light.type = LightType.Point;
            light.color = new Color(1f, 0.65f, 0.35f);
            light.range = s.candleLightRange * s.scale; // light range ignores transform scale
            light.intensity = s.candleLightIntensity;
            // Many shadowed point lights overflow URP's shadow atlas; only the steady altar candles cast shadows.
            light.shadows = proximity ? LightShadows.None : LightShadows.Soft;

            if (proximity) root.AddComponent<ProximityCandle>();
            return root;
        }

        // ---------- Ritual Room ----------

        static void BuildRitualRoom(Transform root, RitualWingSettings s)
        {
            var room = Child(root, "Ritual Room");
            RectInt r = s.ritualRoom;
            Vector3 centre = new Vector3(r.center.x, 0f, r.center.y);

            // Sigil circle: 7 plaques (4 true, 3 decoys — assigned in Tahap 5).
            var circle = Child(room, "Sigil Circle");
            circle.localPosition = centre;
            const float radius = 2.2f;
            for (int i = 0; i < 7; i++)
            {
                float a = i * Mathf.PI * 2f / 7f;
                var plaque = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Object.DestroyImmediate(plaque.GetComponent<Collider>());
                plaque.name = $"Sigil_{i}";
                plaque.transform.SetParent(circle, false);
                plaque.transform.localPosition = new Vector3(Mathf.Sin(a) * radius, 0.01f, Mathf.Cos(a) * radius);
                plaque.transform.localScale = new Vector3(0.7f, 0.01f, 0.7f);
                if (s.sigilMaterial != null) plaque.GetComponent<Renderer>().sharedMaterial = s.sigilMaterial;
            }

            // Altar against the far (north) wall, with the Book on it.
            var altar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            altar.name = "Altar";
            altar.transform.SetParent(room, false);
            altar.transform.localPosition = new Vector3(centre.x, 0.45f, r.yMax - 1.3f);
            altar.transform.localScale = new Vector3(1.6f, 0.9f, 0.8f);
            altar.isStatic = true;
            if (s.altarMaterial != null) altar.GetComponent<Renderer>().sharedMaterial = s.altarMaterial;

            var book = GameObject.CreatePrimitive(PrimitiveType.Cube);
            book.name = "Liber Vinculorum (placeholder)";
            book.transform.SetParent(room, false);
            book.transform.localPosition = altar.transform.localPosition + Vector3.up * 0.49f;
            book.transform.localScale = new Vector3(0.35f, 0.08f, 0.26f);
            if (s.sigilMaterial != null) book.GetComponent<Renderer>().sharedMaterial = s.sigilMaterial;

            // Two steady candles flank the altar; a ring of proximity candles wakes as the player nears the circle.
            Candle(room, altar.transform.localPosition + new Vector3(-1.2f, -0.45f, 0f), s, proximity: false).AddComponent<CandleLight>();
            Candle(room, altar.transform.localPosition + new Vector3(1.2f, -0.45f, 0f), s, proximity: false).AddComponent<CandleLight>();
            for (int i = 0; i < s.ritualRingCandles; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / s.ritualRingCandles;
                Candle(room, centre + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 3.4f, s, proximity: true);
            }

            var spawn = Child(room, "EyeGhostSpawn");
            spawn.localPosition = new Vector3(r.xMax - 1.5f, 0f, r.yMax - 1.5f);
            spawn.localRotation = Quaternion.Euler(0f, 225f, 0f);

            var arrival = Child(root, "ArrivalPoint");
            arrival.localPosition = new Vector3(s.arrivalCell.x + 0.5f, 0f, s.arrivalCell.y + 0.8f);
            arrival.localRotation = Quaternion.identity;
        }

        // ---------- Doors ----------

        /// <summary>Door on the wall behind the arrival point, leading back to the main map.</summary>
        static void BuildReturnDoor(Transform root, RitualWingSettings s, WallMetrics wall)
        {
            var back = BuildTransitionDoor(root, k_ReturnDoorName);
            // Root sits on the wall's room-side face; the visual is pushed forward so it never sinks into the wall.
            back.transform.localPosition = new Vector3(s.arrivalCell.x + 0.5f, 0f, s.arrivalCell.y + wall.innerFace);
            back.transform.localRotation = Quaternion.identity; // facing north, into the corridor
            back.prompt = "Go back";
        }

        /// <summary>Links the main-map door and the return door both ways. False if the main-map door isn't placed yet.</summary>
        static bool LinkDoors(Scene scene, Transform wingRoot)
        {
            var mainDoor = FindInScene<TransitionDoor>(scene, k_MainDoorName);
            var backT = FindDeep(wingRoot, k_ReturnDoorName);
            var arrival = FindDeep(wingRoot, "ArrivalPoint");
            if (mainDoor == null || backT == null || arrival == null) return false;

            var back = backT.GetComponent<TransitionDoor>();
            var returnPoint = EnsureReturnPoint(mainDoor);

            Undo.RecordObject(mainDoor, "Link doors");
            Undo.RecordObject(back, "Link doors");
            mainDoor.destination = arrival;
            mainDoor.prompt = "Enter";
            back.destination = returnPoint;
            EditorUtility.SetDirty(mainDoor);
            EditorUtility.SetDirty(back);
            return true;
        }

        /// <summary>
        /// Puts the main-map door flat against the selected tutorial wall piece (centred on it, facing the room),
        /// or at the selected object's pose if it isn't a wall. Moves the existing door if there is one.
        /// </summary>
        [MenuItem("Ashcombe/Ritual Wing/Place Main-Map Door On Selected Wall")]
        static void PlaceMainDoor()
        {
            var selected = Selection.activeGameObject;
            Scene scene = selected.scene;

            if (selected.GetComponentInParent<TransitionDoor>() != null)
            {
                EditorUtility.DisplayDialog("Place main-map door",
                    "The door itself is selected. Select the WALL piece where the door should go " +
                    "(click the wall in the Scene view), then run this menu again.", "OK");
                return;
            }

            WallMetrics wall = MeasureWall();

            Vector3 pos;
            Quaternion rot;
            var wallRoot = FindWallPiece(selected.transform);
            if (wallRoot != null)
            {
                // Tutorial wall: pivot at one end, 1 m along local -X, room side is local +Z.
                pos = wallRoot.TransformPoint(new Vector3(-0.5f, 0f, wall.innerFace));
                pos.y = wallRoot.position.y;
                rot = Quaternion.Euler(0f, wallRoot.eulerAngles.y, 0f);
            }
            else
            {
                pos = selected.transform.position;
                rot = Quaternion.Euler(0f, selected.transform.eulerAngles.y, 0f);
                Debug.LogWarning("[Ashcombe] Selection is not a tutorial wall piece; placed the door at its position/rotation. " +
                                 "The door's blue (Z) axis must point into the room the player stands in.");
            }

            Undo.SetCurrentGroupName("Place main-map door");
            int group = Undo.GetCurrentGroup();
            var door = PlaceMainDoorAt(scene, pos, rot);
            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = door.gameObject;
        }

        /// <summary>Creates or moves the main-map door to a pose (root on the wall face, forward into the room) and links it.</summary>
        static TransitionDoor PlaceMainDoorAt(Scene scene, Vector3 pos, Quaternion rot)
        {
            var door = FindInScene<TransitionDoor>(scene, k_MainDoorName);
            if (door == null)
            {
                door = BuildTransitionDoor(null, k_MainDoorName, CharacterScale.Value);
                SceneManager.MoveGameObjectToScene(door.gameObject, scene);
                Undo.RegisterCreatedObjectUndo(door.gameObject, "Create main-map door");
            }
            else
            {
                Undo.RecordObject(door.transform, "Move main-map door");
                // A hand-moved visual would leave the root (and ReturnPoint) behind; snap it back onto the root.
                var visual = FindDeep(door.transform, "Visual");
                var box = visual != null ? visual.GetComponentInChildren<BoxCollider>() : null;
                if (box != null)
                {
                    Undo.RecordObject(visual, "Reset door visual");
                    float k = CharacterScale.Value;
                    visual.localScale = Vector3.one * k;
                    visual.localPosition = new Vector3(-box.size.x / 2f * k, 0f, box.size.z / 2f * k + 0.02f);
                    visual.localRotation = Quaternion.identity;
                }
            }

            door.transform.SetPositionAndRotation(pos, rot);
            EnsureReturnPoint(door);

            GameObject wing = null;
            foreach (var go in scene.GetRootGameObjects())
                if (go.name == k_RootName) wing = go;
            bool linked = wing != null && LinkDoors(scene, wing.transform);

            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log(linked
                ? "[Ashcombe] Main-map door placed and linked to the Ritual Wing."
                : "[Ashcombe] Main-map door placed. Build the Ritual Wing to link it.");
            return door;
        }

        /// <summary>
        /// Select the two posts on either side of an open doorway: fills the gap with tutorial wall pieces
        /// (room side = the side with floor under it). Wall only; the Ritual Wing door is placed separately with
        /// Place Main-Map Door On Selected Wall.
        /// </summary>
        [MenuItem("Ashcombe/Walls/Close Gap Between 2 Selected Posts")]
        static void CloseGap()
        {
            var sel = Selection.gameObjects;
            Scene scene = sel[0].scene;
            Vector3 a = FloorCentre(sel[0]);
            Vector3 b = FloorCentre(sel[1]);

            Vector3 along = b - a;
            along.y = 0f;
            float length = along.magnitude;
            if (length < 0.5f || length > 6f)
            {
                EditorUtility.DisplayDialog("Close gap",
                    $"The two selected objects are {length:0.0} m apart. Select the two posts on either side of the opening.", "OK");
                return;
            }
            Vector3 dir = along / length;

            // Room side: the side with floor under it (the removed room's side is empty).
            Vector3 mid = (a + b) / 2f;
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            bool floorA = HasFloor(mid + side * 0.8f);
            bool floorB = HasFloor(mid - side * 0.8f);
            Vector3 roomNormal;
            if (floorA != floorB) roomNormal = floorA ? side : -side;
            else
            {
                // Both or neither: fall back to the side the Scene view camera is looking from.
                var view = SceneView.lastActiveSceneView;
                Vector3 cam = view != null ? view.camera.transform.position : mid + side;
                roomNormal = Vector3.Dot(cam - mid, side) >= 0f ? side : -side;
                Debug.LogWarning("[Ashcombe] Couldn't tell the room side from the floor; used the Scene view camera side.");
            }

            Undo.SetCurrentGroupName("Close gap");
            int group = Undo.GetCurrentGroup();

            // Wall pieces: forward = room side; each spans 1 unit along its local -X from its pivot.
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_WallDir + k_WallVariants[0] + ".prefab");
            int count = Mathf.Max(1, Mathf.RoundToInt(length));
            float piece = length / count;
            Quaternion rot = Quaternion.LookRotation(roomNormal, Vector3.up);
            Vector3 minusX = rot * Vector3.left;

            // Match the neighbouring walls' height (rooms may be scaled up).
            float postHeight = Mathf.Max(GetHeight(sel[0]), GetHeight(sel[1]));
            float wallH = MeasureWall().height;
            float yScale = wallH > 0.01f ? Mathf.Clamp(postHeight / wallH, 0.5f, 3f) : 1f;

            var parent = new GameObject("Gap Wall");
            SceneManager.MoveGameObjectToScene(parent, scene);
            Undo.RegisterCreatedObjectUndo(parent, "Create gap wall");
            parent.transform.position = mid;

            for (int i = 0; i < count; i++)
            {
                Vector3 start = a + dir * (piece * i);
                Vector3 end = start + dir * piece;
                Vector3 pivot = Vector3.Dot(minusX, dir) > 0f ? start : end;

                var wall = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.transform);
                wall.transform.SetPositionAndRotation(pivot, rot);
                wall.transform.localScale = new Vector3(piece, yScale, 1f);
                wall.isStatic = true;
            }

            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = parent;
        }

        /// <summary>
        /// Rebuilds the main-map door flat on a gap wall's room face (centred, facing the side with floor), sized to
        /// the opening between the posts at its ends. Any previous main-map door is replaced.
        /// </summary>
        internal static TransitionDoor PlaceMainDoorOnGapWall(Scene scene, GameObject gapWall, float wallTopInset = 0f)
        {
            var old = FindInScene<TransitionDoor>(scene, k_MainDoorName);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

            Bounds gb = SetupFixes.MeshBounds(gapWall);
            Vector3 n = gapWall.transform.childCount > 0 ? gapWall.transform.GetChild(0).forward : Vector3.forward;
            n.y = 0f;
            n.Normalize();
            if (!HasFloor(new Vector3(gb.center.x, 0f, gb.center.z) + n * 0.8f)) n = -n;
            Vector3 absN = new Vector3(Mathf.Abs(n.x), 0f, Mathf.Abs(n.z));
            Vector3 pos = new Vector3(gb.center.x, gb.min.y, gb.center.z) + n * Vector3.Dot(gb.extents, absN);

            // Opening = between the inner faces of the posts at either end of the gap wall.
            Vector3 along = Vector3.Cross(Vector3.up, n);
            float half = Vector3.Dot(gb.extents, new Vector3(Mathf.Abs(along.x), 0f, Mathf.Abs(along.z)));
            float opening = half * 2f;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!r.name.StartsWith("Post") || r.transform.IsChildOf(gapWall.transform)) continue;
                Vector3 d = r.bounds.center - gb.center;
                d.y = 0f;
                float s = Vector3.Dot(d, along), off = Vector3.Dot(d, n);
                if (Mathf.Abs(off) > 0.8f || Mathf.Abs(Mathf.Abs(s) - half) > 0.8f) continue;
                float postHalf = Vector3.Dot(r.bounds.extents, new Vector3(Mathf.Abs(along.x), 0f, Mathf.Abs(along.z)));
                opening = Mathf.Min(opening, 2f * (Mathf.Abs(s) - postHalf));
            }

            var door = PlaceMainDoorAt(scene, pos, Quaternion.LookRotation(n, Vector3.up));

            // Fill the opening: width between the posts, height up to the top of the wall.
            var visual = FindDeep(door.transform, "Visual");
            var box = visual != null ? visual.GetComponentInChildren<BoxCollider>() : null;
            if (box != null && opening > 0.5f)
            {
                float k = CharacterScale.Value;
                float sx = (opening + 0.12f) / box.size.x;
                float sy = (gb.size.y - wallTopInset) / box.size.y;
                visual.localScale = new Vector3(sx, sy, k);
                visual.localPosition = new Vector3(-box.size.x / 2f * sx, 0f, box.size.z / 2f * k + 0.02f);
            }
            door.gameObject.SetActive(true);
            return door;
        }

        /// <summary>Batch: puts the Ritual Wing door on "Gap Wall (corridor end)" in the main scene and saves.</summary>
        public static void PlaceMainDoorOnCorridorGapBatch()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            GameObject gap = null;
            foreach (var go in scene.GetRootGameObjects())
                if (go.name == "Gap Wall (corridor end)") gap = go;
            if (gap == null) { Debug.LogError("[Ashcombe] Gap Wall (corridor end) not found."); return; }

            var previous = FindInScene<TransitionDoor>(scene, k_MainDoorName);
            if (previous != null)
                foreach (var t in previous.GetComponentsInChildren<Transform>(true))
                    Debug.Log($"[Ashcombe] old door part {t.name} parent={t.parent?.name} lpos={t.localPosition} lrot={t.localEulerAngles} lscale={t.localScale}");

            var door = PlaceMainDoorOnGapWall(scene, gap);
            Bounds b = SetupFixes.MeshBounds(door.gameObject);
            Debug.Log($"[Ashcombe] Ritual Wing door placed at {door.transform.position}, yaw {door.transform.eulerAngles.y:0}, " +
                      $"visual {b.size.x:0.00} x {b.size.y:0.00} x {b.size.z:0.00}, destination {(door.destination != null ? door.destination.name : "none")}.");
            EditorSceneManager.SaveScene(scene);
        }

        [MenuItem("Ashcombe/Walls/Close Gap Between 2 Selected Posts", true)]
        static bool CloseGapValidate() => Selection.gameObjects.Length == 2;

        static float GetHeight(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return 0f;
            Bounds bb = rs[0].bounds;
            foreach (var r in rs) bb.Encapsulate(r.bounds);
            return bb.size.y;
        }

        /// <summary>Centre of an object's renderers, at its floor level.</summary>
        static Vector3 FloorCentre(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return go.transform.position;
            Bounds bb = rs[0].bounds;
            foreach (var r in rs) bb.Encapsulate(r.bounds);
            return new Vector3(bb.center.x, bb.min.y, bb.center.z);
        }

        static bool HasFloor(Vector3 p)
        {
            Vector3 from = p + Vector3.up * 1.5f;
            return Physics.Raycast(from, Vector3.down, out _, 2.5f, ~(GameLayers.PlayerMask | GameLayers.EnemyMask | GameLayers.InteractableMask),
                       QueryTriggerInteraction.Ignore)
                   || AnyRendererBelow(from);
        }

        /// <summary>Floors without colliders (decorative planes) still count: look for a renderer under the point.</summary>
        static bool AnyRendererBelow(Vector3 from)
        {
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                Bounds bb = r.bounds;
                if (bb.size.y > 0.3f) continue; // floors are thin
                if (from.x >= bb.min.x && from.x <= bb.max.x && from.z >= bb.min.z && from.z <= bb.max.z &&
                    bb.max.y <= from.y && bb.max.y > from.y - 2.5f)
                    return true;
            }
            return false;
        }

        [MenuItem("Ashcombe/Ritual Wing/Place Main-Map Door On Selected Wall", true)]
        static bool PlaceMainDoorValidate() =>
            Selection.activeGameObject != null && Selection.activeGameObject.scene.IsValid();

        /// <summary>Nearest tutorial straight-wall prefab instance at or above <paramref name="t"/>.</summary>
        static Transform FindWallPiece(Transform t)
        {
            while (t != null)
            {
                var root = PrefabUtility.GetNearestPrefabInstanceRoot(t.gameObject);
                if (root == null) return null;

                var source = PrefabUtility.GetCorrespondingObjectFromSource(root);
                string path = source != null ? AssetDatabase.GetAssetPath(source) : "";
                if (path.StartsWith(k_WallDir + "Wall_Straight")) return root.transform;

                t = root.transform.parent; // keep climbing past this (outer) prefab instance
            }
            return null;
        }

        static Transform EnsureReturnPoint(TransitionDoor door)
        {
            var rp = FindDeep(door.transform, "ReturnPoint");
            if (rp == null)
            {
                rp = new GameObject("ReturnPoint").transform;
                rp.SetParent(door.transform, false);
                Undo.RegisterCreatedObjectUndo(rp.gameObject, "Create return point");
            }
            else
            {
                Undo.RecordObject(rp, "Reset return point");
            }

            // One step out from the door, facing away from it (door forward = into the room).
            rp.localPosition = new Vector3(0f, 0f, 0.9f * CharacterScale.Value);
            rp.localRotation = Quaternion.identity;
            return rp;
        }

        /// <summary>
        /// Double-sided door visual for a door standing flat against a wall. The root is the point on the wall face
        /// (floor level) and its forward points into the room; the visual is centred and pushed forward by half its depth.
        /// </summary>
        static TransitionDoor BuildTransitionDoor(Transform parent, string name, float visualScale = 1f)
        {
            var root = new GameObject(name);
            if (parent != null) root.transform.SetParent(parent, false);

            var prefab = DoorTools.LoadOrCreateDoorPrefab();
            if (prefab != null)
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
                PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                visual.name = "Visual";
                Object.DestroyImmediate(visual.GetComponent<Door>());

                // The door prefab pivots on its hinge edge and is centred in depth.
                var box = visual.GetComponentInChildren<BoxCollider>();
                float width = box != null ? box.size.x : 1f;
                float depth = box != null ? box.size.z : 0.1f;
                visual.transform.localScale = Vector3.one * visualScale;
                visual.transform.localPosition = new Vector3(-width / 2f * visualScale, 0f, depth / 2f * visualScale + 0.02f);
                TestSceneBuilder.SetLayerRecursive(visual, GameLayers.Interactable);
            }

            return root.AddComponent<TransitionDoor>();
        }

        static T FindInScene<T>(Scene scene, string name) where T : Component
        {
            foreach (var go in scene.GetRootGameObjects())
            {
                var t = FindDeep(go.transform, name);
                if (t != null && t.GetComponent<T>() != null) return t.GetComponent<T>();
            }
            return null;
        }

        // ---------- Helpers ----------

        static Transform Child(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                var found = FindDeep(c, name);
                if (found != null) return found;
            }
            return null;
        }
    }
}
