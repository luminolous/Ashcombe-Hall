using System.Collections.Generic;
using System.Linq;
using Ashcombe.AI;
using Ashcombe.Core;
using Ashcombe.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ashcombe.Editor
{
    /// <summary>
    /// Setup Main Scene steps added on 2026-10-20: locked doorways + keys, Eleanor's confinement, ghost models,
    /// candles resting on their furniture, URP material for the zombies.
    /// </summary>
    static class SetupFixes
    {
        const string k_DoorPrefab = "Assets/_Project/Prefabs/Door.prefab";
        const string k_KeyModel = "Assets/_3DStealthGame/Art/Models/Key.FBX";
        const string k_GhostModel = "Assets/_3DStealthGame/Art/Models/Characters/Enemies/RegularGhost_Model.fbx";
        const string k_GhostController = "Assets/_3DStealthGame/Tutorial_Demo/Demo_Animators/Demo_Ghost.controller";
        const string k_ZombieMat = "Assets/Zombie/Materials/Zombie.mat";
        const string k_ZombieUrpMat = "Assets/_Project/Art/Materials/Zombie_URP.mat";
        const string k_Eleanor = "Eye_Bedroom";
        const float k_DoorOverlap = 0.16f;
        const string k_EyeModel = "Assets/_3DStealthGame/Art/Models/Characters/Enemies/EyeGhost_Model.fbx";
        const float k_EyeSize = 1.5f;   // largest dimension of the eye model, metres
        const float k_EyeHover = 1.9f;  // eye centre above the floor
        const float k_EyeRespawn = 40f; // owner's call (2026-10-20)
        const string k_SpiritMat = "Assets/_Project/Art/Materials/HealingSpirit.mat";
        const string k_HudUxml = "Assets/_Project/UI/GameHUD.uxml";
        const string k_PanelSettings = "Assets/_Project/UI/GamePanelSettings.asset";
        const string k_Theme = "Assets/_3DStealthGame/Settings/UI Toolkit/UnityThemes/UnityDefaultRuntimeTheme.tss";

        // ---------- Bounds that ignore particle systems ----------

        /// <summary>Renderer bounds without particle systems (their bounds sit at the world origin when idle).</summary>
        internal static Bounds MeshBounds(GameObject go)
        {
            bool has = false;
            Bounds b = new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r.bounds.size == Vector3.zero) continue;
                if (!has) { b = r.bounds; has = true; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }

        // ---------- Candles resting on furniture ----------

        static readonly string[] k_Surfaces = { "Table", "Desk", "Bedside", "Dresser", "Counter", "Cabinet", "Shelf", "Fireplace", "Chest" };

        static bool IsSurface(string name) => k_Surfaces.Any(w => name.IndexOf(w, System.StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>
        /// A candlestick that floats (nothing right under it, or sunk into a bed) is put on the nearest furniture top
        /// below it: tables, bedside tables, fireplaces... within 8 m, other furniture within 3 m, else the floor.
        /// </summary>
        internal static bool SettleCandle(GameObject candle, List<string> log)
        {
            Bounds b = MeshBounds(candle);
            var own = new HashSet<Collider>(candle.GetComponentsInChildren<Collider>());
            int mask = ~(GameLayers.PlayerMask | GameLayers.EnemyMask | GameLayers.InteractableMask | (1 << 2));

            Vector3 from = new Vector3(b.center.x, b.min.y + 0.05f, b.center.z);
            var hits = Physics.RaycastAll(from, Vector3.down, 6f, mask, QueryTriggerInteraction.Ignore)
                .Where(h => !own.Contains(h.collider)).OrderBy(h => h.distance).ToList();
            if (hits.Count > 0 && hits[0].distance < 0.12f) return false; // resting already

            Bounds best = default;
            string bestName = null;
            float bestScore = float.MaxValue;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (r.transform.IsChildOf(candle.transform) || r.transform.root.name.StartsWith("_Ashcombe")) continue;
                Bounds fb = r.bounds;
                if (fb.size.y < 0.3f || fb.size.y > 2.5f || fb.size.x * fb.size.z < 0.12f) continue;
                if (fb.max.y < 0.4f || fb.max.y > b.min.y + 0.3f) continue; // a top below the candle
                Vector3 c = fb.ClosestPoint(new Vector3(b.center.x, fb.max.y, b.center.z));
                float d = new Vector2(c.x - b.center.x, c.z - b.center.z).magnitude;
                string name = r.transform.parent != null ? r.name + " " + r.transform.parent.name : r.name;
                bool surface = IsSurface(name);
                if (d > (surface ? 8f : 3f)) continue;
                float score = d - (surface ? 1.5f : 0f);
                if (score < bestScore) { bestScore = score; best = fb; bestName = r.name; }
            }

            Vector3 target;
            string onto;
            if (bestName != null)
            {
                float mx = Mathf.Min(b.extents.x, best.extents.x * 0.8f), mz = Mathf.Min(b.extents.z, best.extents.z * 0.8f);
                target = new Vector3(Mathf.Clamp(b.center.x, best.min.x + mx, best.max.x - mx), best.max.y,
                    Mathf.Clamp(b.center.z, best.min.z + mz, best.max.z - mz));
                onto = $"'{bestName}'";
            }
            else if (hits.Count > 0)
            {
                target = new Vector3(b.center.x, hits[0].point.y, b.center.z);
                onto = "the floor";
            }
            else return false;

            Undo.RecordObject(candle.transform, "Settle candle");
            candle.transform.position += target - new Vector3(b.center.x, b.min.y, b.center.z);
            log.Add($"Candle '{candle.name}' ({candle.transform.root.name}) was floating; set down on {onto}.");
            return true;
        }

        // ---------- Ghost models ----------

        /// <summary>
        /// Every patrol enemy is a floating eye (2026-10-20 redesign): RegularGhost bodies are swapped for the
        /// EyeGhost model hovering at eye height, and a <see cref="KamikazeEye"/> bursts for damage instead of catching.
        /// </summary>
        internal static void EnsureEyes(GameObject enemies, List<string> log)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(k_EyeModel);
            if (asset == null) { log.Add($"!! Eye model missing: {k_EyeModel}"); return; }

            foreach (var g in enemies.GetComponentsInChildren<GhostBrain>(true))
            {
                if (g.GetComponentInParent<EffigyAwakener>(true) != null) continue;
                var eye = g.GetComponent<KamikazeEye>();
                if (eye != null && eye.model != null && eye.model.GetComponentInChildren<Renderer>(true) != null)
                {
                    if (!Mathf.Approximately(eye.respawnSeconds, k_EyeRespawn))
                    {
                        Undo.RecordObject(eye, "Eye respawn");
                        eye.respawnSeconds = k_EyeRespawn;
                        log.Add($"'{g.name}': respawn {k_EyeRespawn:0} s.");
                    }
                    continue;
                }

                // Old body (RegularGhost) out.
                foreach (Transform child in g.transform.Cast<Transform>().ToList())
                    if (child.GetComponentInChildren<Renderer>(true) != null) Undo.DestroyObjectImmediate(child.gameObject);

                var holder = new GameObject("Eye Model").transform;
                Undo.RegisterCreatedObjectUndo(holder.gameObject, "Eye model");
                holder.SetParent(g.transform, false);
                holder.SetAsFirstSibling();
                var model = (GameObject)PrefabUtility.InstantiatePrefab(asset, holder);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one;
                Bounds mb = MeshBounds(model);
                float size = Mathf.Max(mb.size.x, mb.size.y, mb.size.z);
                float scale = size > 0.01f ? k_EyeSize / size : 1f;
                model.transform.localScale = Vector3.one * scale;
                mb = MeshBounds(model);
                model.transform.position += new Vector3(g.transform.position.x - mb.center.x, 0f, g.transform.position.z - mb.center.z);
                holder.localPosition = Vector3.up * (k_EyeHover - (mb.center.y - g.transform.position.y));
                holder.gameObject.AddComponent<FloatBob>();
                TestSceneBuilder.SetLayerRecursive(holder.gameObject, GameLayers.Enemy);
                foreach (var a in holder.GetComponentsInChildren<Animator>(true)) a.applyRootMotion = false;

                if (eye == null) eye = Undo.AddComponent<KamikazeEye>(g.gameObject);
                eye.model = holder;
                eye.respawnSeconds = k_EyeRespawn;
                Undo.RecordObject(g, "Eye");
                g.catchDistance = 1.8f;
                var perception = g.GetComponent<GhostPerception>();
                Undo.RecordObject(perception, "Eye");
                perception.eyeHeight = k_EyeHover;
                log.Add($"'{g.name}' is a floating eye now (bursts for {eye.damageFraction:P0}, back after {eye.respawnSeconds:0} s).");
            }
        }

        /// <summary>
        /// Tutorial LightFlicker with no renderer assigned throws every frame (a wall lamp whose model was removed):
        /// switch the flicker off, the light itself stays on.
        /// </summary>
        internal static void DisableBrokenFlickers(Scene scene, List<string> log)
        {
            foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mb == null || mb.gameObject.scene != scene || mb.GetType().Name != "LightFlicker" || !mb.enabled) continue;
                var so = new SerializedObject(mb);
                if (so.FindProperty("flickeringRenderer")?.objectReferenceValue != null &&
                    so.FindProperty("flickeringLight")?.objectReferenceValue != null) continue;
                Undo.RecordObject(mb, "Disable broken flicker");
                mb.enabled = false;
                log.Add($"'{mb.transform.parent?.name}/{mb.name}': LightFlicker has no lamp/light assigned (threw every frame); flicker off, light stays.");
            }
        }

        // ---------- Watchers (gargoyles) ----------

        /// <summary>
        /// Gargoyles: sensor back on the statue (the model alone had been moved 3 m, leaving the eyes in a wall
        /// corner), sight that works in the dark house, and a gaze spot light the player can read and avoid
        /// (it also lights them up, so stepping into it is what gets them seen).
        /// </summary>
        internal static void EnsureWatchers(GameObject enemies, List<string> log)
        {
            foreach (var g in enemies.GetComponentsInChildren<Gargoyle>(true))
            {
                var model = g.transform.Cast<Transform>().FirstOrDefault(t => t.GetComponentInChildren<Renderer>(true) != null && t.GetComponent<Light>() == null);
                if (model != null) AlignWatcherToStatue(g, model, log);

                var p = g.GetComponent<GhostPerception>();
                Undo.RecordObject(p, "Watcher sight");
                p.litViewDistance = 20f;
                p.darkViewDistance = 6f;
                p.fieldOfView = 80f;
                p.proximityRadius = 2f;
                if (g.eyeLight != null) p.eyeHeight = g.eyeLight.transform.position.y - g.transform.position.y;

                Undo.RecordObject(g, "Watcher");
                g.callSearchSeconds = 8f;
                if (g.gazeLight == null)
                {
                    var gaze = new GameObject("Gaze").AddComponent<Light>();
                    Undo.RegisterCreatedObjectUndo(gaze.gameObject, "Gaze light");
                    gaze.transform.SetParent(g.transform, false);
                    gaze.transform.localPosition = g.eyeLight != null ? g.eyeLight.transform.localPosition : Vector3.up * p.eyeHeight;
                    gaze.transform.localRotation = Quaternion.Euler(12f, 0f, 0f); // a little down, onto the floor ahead
                    gaze.type = LightType.Spot;
                    gaze.spotAngle = p.fieldOfView;
                    gaze.innerSpotAngle = p.fieldOfView * 0.6f;
                    gaze.range = 16f;
                    gaze.intensity = 6f;
                    gaze.color = g.calmColor;
                    gaze.shadows = LightShadows.None;
                    g.gazeLight = gaze;
                }
                log.Add($"'{g.name}': sight {p.darkViewDistance:0}-{p.litViewDistance:0} m, FOV {p.fieldOfView:0}, gaze light; scream = free Volac search round it {g.callSearchSeconds:0} s.");
            }
        }

        /// <summary>
        /// The owner turns / moves the statue model by hand; the sensor (root: collider, sight direction, sweep pivot)
        /// must follow it, or the collider stands beside the statue, the gaze looks off to the side and the sweep
        /// swings the statue round a point next to it. Root → the model's centre and facing; the model and lights keep
        /// their world pose (an eye light outside the statue goes onto its face); the capsule wraps the statue.
        /// </summary>
        internal static void AlignWatcherToStatue(Gargoyle g, Transform model, List<string> log)
        {
            var rs = model.GetComponentsInChildren<Renderer>(true).Where(r => !(r is ParticleSystemRenderer)).ToArray();
            if (rs.Length == 0) return;
            Bounds b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);

            Transform root = g.transform;
            float yaw = model.eulerAngles.y;
            var centre = new Vector3(b.center.x, root.position.y, b.center.z);
            bool moved = Vector3.Distance(root.position, centre) > 0.1f || Mathf.Abs(Mathf.DeltaAngle(root.eulerAngles.y, yaw)) > 1f;
            if (moved)
            {
                var children = root.Cast<Transform>().ToList();
                var poses = children.ToDictionary(c => c, c => (c.position, c.rotation));
                Undo.RecordObject(root, "Align watcher");
                foreach (var c in children) Undo.RecordObject(c, "Align watcher");
                root.SetPositionAndRotation(centre, Quaternion.Euler(0f, yaw, 0f));
                foreach (var kv in poses) kv.Key.SetPositionAndRotation(kv.Value.position, kv.Value.rotation);
            }

            // Eye light on the face (front, upper part of the statue) unless it already sits inside it.
            if (g.eyeLight != null)
            {
                var inside = new Bounds(b.center, b.size + Vector3.one * 0.3f);
                if (!inside.Contains(g.eyeLight.transform.position))
                {
                    Undo.RecordObject(g.eyeLight.transform, "Align watcher");
                    Vector3 fwd = root.forward;
                    float reach = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(fwd.x), 0f, Mathf.Abs(fwd.z))));
                    g.eyeLight.transform.position = new Vector3(b.center.x, b.min.y + b.size.y * 0.8f, b.center.z) + fwd * reach * 0.7f;
                }
                if (g.gazeLight != null)
                {
                    Undo.RecordObject(g.gazeLight.transform, "Align watcher");
                    g.gazeLight.transform.SetPositionAndRotation(g.eyeLight.transform.position, root.rotation * Quaternion.Euler(12f, 0f, 0f));
                }
            }

            var cap = root.GetComponent<CapsuleCollider>();
            if (cap != null)
            {
                Undo.RecordObject(cap, "Align watcher");
                cap.direction = 1;
                cap.radius = Mathf.Clamp(Mathf.Min(b.extents.x, b.extents.z), 0.3f, 1f);
                cap.height = Mathf.Max(b.size.y, cap.radius * 2f);
                cap.center = new Vector3(0f, b.center.y - root.position.y, 0f);
            }
            log.Add($"'{g.name}': sensor on its statue ({centre.x:0.0}, {centre.z:0.0}), facing {yaw:0}°" + (moved ? " (moved)" : "") +
                    $", collider r {cap?.radius:0.00} h {cap?.height:0.00}.");
        }

        /// <summary>Batch: re-align every Watcher's sensor with its statue (keeps the owner's scene edits).</summary>
        public static void AlignWatchersBatch()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            var log = new List<string>();
            var enemies = scene.GetRootGameObjects().FirstOrDefault(r => r.name == "_Ashcombe Enemies");
            if (enemies != null) EnsureWatchers(enemies, log);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log("[Ashcombe] Watchers:\n  " + string.Join("\n  ", log));
        }

        [MenuItem("Ashcombe/Enemies/Align Watcher To Its Statue")]
        static void AlignWatchersMenu()
        {
            var scene = SceneManager.GetActiveScene();
            var log = new List<string>();
            var enemies = scene.GetRootGameObjects().FirstOrDefault(r => r.name == "_Ashcombe Enemies");
            if (enemies != null) EnsureWatchers(enemies, log);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[Ashcombe] Watchers:\n  " + string.Join("\n  ", log));
        }

        // ---------- Sunken rooms ----------

        /// <summary>
        /// A room whose floor sits a few cm below the others (Room 3 x 4 was at -0.11) leaves a step at its
        /// doorway; the NavMesh slopes under the neighbouring floor there. Lift such rooms to 0 together with
        /// everything standing on their floor (props, statues).
        /// </summary>
        internal static void LiftSunkenRooms(Scene scene, List<Transform> excluded, List<string> log)
        {
            foreach (var room in scene.GetRootGameObjects().Where(g => g.name.StartsWith("Room") && !g.name.EndsWith(" Props")))
            {
                var floor = room.GetComponentsInChildren<MeshCollider>()
                    .Where(c => c.bounds.size.y < 0.05f && c.bounds.size.x * c.bounds.size.z > 4f && c.bounds.max.y < 0.3f)
                    .OrderByDescending(c => c.bounds.size.x * c.bounds.size.z).FirstOrDefault();
                if (floor == null) continue;
                float y = floor.bounds.max.y;
                if (y > -0.02f || y < -0.25f) continue;
                Bounds fb = floor.bounds;

                var movers = new List<Transform> { room.transform };
                var stack = new Stack<Transform>(scene.GetRootGameObjects().Where(g => g != room).Select(g => g.transform));
                while (stack.Count > 0)
                {
                    var t = stack.Pop();
                    if (excluded.Any(e => t.IsChildOf(e)) || (t.parent == null && t.name.StartsWith("Room") && !t.name.EndsWith(" Props"))) continue;
                    Bounds b = MeshBounds(t.gameObject);
                    bool onFloor = Mathf.Abs(b.min.y - y) < 0.04f || Mathf.Abs(t.position.y - y) < 0.02f; // pivot at the feet (skinned bounds dip lower)
                    if (b.size != Vector3.zero && onFloor &&
                        b.center.x > fb.min.x && b.center.x < fb.max.x && b.center.z > fb.min.z && b.center.z < fb.max.z)
                    {
                        movers.Add(t);
                        continue;
                    }
                    foreach (Transform c in t) stack.Push(c);
                }
                foreach (var t in movers)
                {
                    Undo.RecordObject(t, "Lift sunken room");
                    t.position += Vector3.up * -y;
                }
                log.Add($"'{room.name}' floor was at {y:0.00} m: lifted to 0 with {movers.Count - 1} object(s) on it (no step / NavMesh dip at its doors).");
            }
        }

        // ---------- Mood lighting ----------

        /// <summary>
        /// Dim house (owner: "remang, masih terlihat"): darker ambient, a weak blue moon that only gets in through
        /// windows now that there is a ceiling, less sky reflection. Candles and lamps are what light a room.
        /// </summary>
        internal static void ApplyMood(Scene scene, List<string> log)
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.13f, 0.135f, 0.165f);
            RenderSettings.ambientEquatorColor = new Color(0.085f, 0.085f, 0.10f);
            RenderSettings.ambientGroundColor = new Color(0.045f, 0.042f, 0.04f);
            RenderSettings.reflectionIntensity = 0.35f;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.type != LightType.Directional || l.gameObject.scene != scene) continue;
                Undo.RecordObject(l, "Moonlight");
                l.intensity = 0.25f;
                l.color = new Color(0.55f, 0.65f, 1f);
                l.shadows = LightShadows.Soft;
            }
            log.Add("Lighting: dim (ambient ~60%, moonlight 0.25 blue through windows, candles 2.4 / 5.5 m).");
        }

        // ---------- Story items (Rules for the Keeper, Eleanor's notes) ----------

        const string k_StoryRoot = "_Ashcombe Story";

        /// <summary>Persistent root for story pickups: built once, then hand placement is kept.</summary>
        internal static Transform StoryRoot(Scene scene)
        {
            var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == k_StoryRoot);
            if (root == null)
            {
                root = new GameObject(k_StoryRoot);
                SceneManager.MoveGameObjectToScene(root, scene);
                Undo.RegisterCreatedObjectUndo(root, "Story root");
            }
            return root.transform;
        }

        /// <summary>
        /// Story Bible placements: the Rules on a lectern in the Foyer; notes under the Watcher, in the kitchen
        /// pantry, at the head of the dining table, on the bedroom desk, on the rim of the bath. Missing ones only.
        /// </summary>
        internal static void EnsureStoryItems(Scene scene, Transform story, GameObject enemies, GameObject player, List<string> log)
        {
            var paper = GetOrCreateLit("Assets/_Project/Art/Materials/Paper.mat", new Color(0.93f, 0.89f, 0.78f), new Color(0.10f, 0.09f, 0.07f));
            var book = GetOrCreateLit("Assets/_Project/Art/Materials/RulesBook.mat", new Color(0.33f, 0.05f, 0.05f), Color.black);
            var wood = GetOrCreateLit("Assets/_Project/Art/Materials/DarkWood.mat", new Color(0.22f, 0.13f, 0.07f), Color.black);

            // Rules for the Keeper on a lectern a few steps in front of the player's start.
            if (story.Find("Rules for the Keeper") == null && player != null)
            {
                Vector3 p = player.transform.position + player.transform.forward * 2.2f + Vector3.Cross(player.transform.forward, Vector3.down) * 1.6f;
                p = Floor(p);
                var lectern = GameObject.CreatePrimitive(PrimitiveType.Cube);
                lectern.name = "Lectern";
                lectern.transform.SetParent(story, false);
                lectern.transform.position = p + Vector3.up * 0.6f;
                lectern.transform.rotation = Quaternion.LookRotation(Flat(player.transform.position - p));
                lectern.transform.localScale = new Vector3(0.7f, 1.2f, 0.55f);
                lectern.GetComponent<MeshRenderer>().sharedMaterial = wood;
                Undo.RegisterCreatedObjectUndo(lectern, "Lectern");
                MakePickup(story, "Rules for the Keeper", -1, p + Vector3.up * 1.2f, lectern.transform.rotation, book, new Vector3(0.45f, 0.1f, 0.6f), log);
            }

            var watcher = enemies != null ? enemies.GetComponentInChildren<Gargoyle>(true) : null;
            var specs = new (int note, System.Func<(bool ok, Vector3 p, Quaternion r)> where)[]
            {
                (0, () => watcher != null
                    ? (true, Floor(watcher.transform.position + Flat(watcher.transform.forward) * 1.4f), watcher.transform.rotation)
                    : (false, default, default)),
                (1, () => TopOf(scene, "Room_Kitchen Props", "Cabinate_A (1)", 0f)),
                (2, () => TopOf(scene, "Room_Dinning Props", "Dining_Table", 0.45f)),
                (3, () => TopOf(scene, "Room_Bedroom Props", "Bedside_Table (2)", 0f)),
                (4, () => RimOf(scene, "Room_Bathroom Props", "BathTub", "Room_Bathroom")),
            };
            foreach (var (note, where) in specs)
            {
                string name = $"Note {note + 1}";
                if (story.Find(name) != null || Object.FindObjectsByType<JournalPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                        .Any(p => p.gameObject.scene == scene && p.noteIndex == note)) continue;
                var (ok, pos, rot) = where();
                if (!ok) { log.Add($"!! {name}: its spot was not found; place it by hand under {k_StoryRoot}."); continue; }
                rot *= Quaternion.Euler(0f, Random.Range(-25f, 25f), 0f);
                MakePickup(story, name, note, pos, rot, paper, new Vector3(0.33f, 0.012f, 0.45f), log);
            }
        }

        static void MakePickup(Transform parent, string name, int noteIndex, Vector3 pos, Quaternion rot, Material mat, Vector3 size, List<string> log)
        {
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Story pickup");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);

            var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = "Visual";
            Object.DestroyImmediate(visual.GetComponent<Collider>());
            visual.transform.SetParent(go.transform, false);
            visual.transform.localPosition = Vector3.up * (size.y / 2f + 0.005f);
            visual.transform.localScale = size;
            visual.GetComponent<MeshRenderer>().sharedMaterial = mat;

            var zone = new GameObject("InteractZone");
            zone.layer = GameLayers.Interactable;
            zone.transform.SetParent(go.transform, false);
            zone.transform.localPosition = Vector3.up * 0.2f;
            var col = zone.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = new Vector3(Mathf.Max(0.7f, size.x + 0.3f), 0.45f, Mathf.Max(0.7f, size.z + 0.3f));

            // No glint on pages (owner, 2026-10-26): the flashlight finds them.
            go.AddComponent<JournalPickup>().noteIndex = noteIndex;
            log.Add($"Story: '{name}' placed at ({pos.x:0.0}, {pos.y:0.00}, {pos.z:0.0}).");
        }

        internal static (bool, Vector3, Quaternion) TopOf(Scene scene, string container, string prop, float endInset)
        {
            var t = FindProp(scene, container, prop);
            if (t == null) return (false, default, default);
            Bounds b = MeshBounds(t.gameObject);
            Vector3 p = new Vector3(b.center.x, b.max.y, b.center.z);
            if (endInset > 0f) // head of a long table: towards the end of its long axis
            {
                if (b.size.x >= b.size.z) p.x = b.max.x - endInset; else p.z = b.max.z - endInset;
            }
            return (true, p, Quaternion.Euler(0f, t.eulerAngles.y, 0f));
        }

        static (bool, Vector3, Quaternion) RimOf(Scene scene, string container, string prop, string room)
        {
            var t = FindProp(scene, container, prop);
            var r = scene.GetRootGameObjects().FirstOrDefault(g => g.name == room);
            if (t == null || r == null) return (false, default, default);
            Bounds b = MeshBounds(t.gameObject);
            Vector3 c = MeshBounds(r).center, d = c - b.center;
            Vector3 p = Mathf.Abs(d.x) / b.extents.x >= Mathf.Abs(d.z) / b.extents.z
                ? new Vector3(b.center.x + Mathf.Sign(d.x) * (b.extents.x - 0.15f), b.max.y, b.center.z)
                : new Vector3(b.center.x, b.max.y, b.center.z + Mathf.Sign(d.z) * (b.extents.z - 0.15f));
            return (true, p, Quaternion.Euler(0f, t.eulerAngles.y, 0f));
        }

        static Transform FindProp(Scene scene, string container, string prop)
        {
            var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == container);
            return root != null ? root.transform.Cast<Transform>().FirstOrDefault(t => t.name == prop && t.gameObject.activeInHierarchy) : null;
        }

        static Vector3 Floor(Vector3 p)
        {
            int mask = ~(GameLayers.PlayerMask | GameLayers.EnemyMask | GameLayers.InteractableMask | (1 << 2));
            return Physics.Raycast(new Vector3(p.x, 2.5f, p.z), Vector3.down, out RaycastHit hit, 5f, mask, QueryTriggerInteraction.Ignore)
                ? hit.point : new Vector3(p.x, 0f, p.z);
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward;
        }

        internal static Material GetOrCreateLit(string path, Color color, Color emission)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = System.IO.Path.GetFileNameWithoutExtension(path) };
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", 0.2f);
            if (emission.maxColorComponent > 0f)
            {
                m.SetColor("_EmissionColor", emission);
                m.EnableKeyword("_EMISSION");
            }
            DoorTools.EnsureFolder("Assets/_Project/Art/Materials");
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        // ---------- Healing spirit ----------

        /// <summary>One kind ghost somewhere in the house (random reachable spot, 50% heal, back 60 s after use).</summary>
        internal static void BuildHealingSpirit(Scene scene, Transform root, List<string> log)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(k_GhostModel);
            if (asset == null) return;

            // Main house only (the Ritual Wing lives far away at x 150).
            Bounds area = default;
            bool has = false;
            foreach (var g in scene.GetRootGameObjects())
            {
                if (!g.name.StartsWith("Room")) continue;
                Bounds b = MeshBounds(g);
                if (b.size == Vector3.zero) continue;
                if (!has) { area = b; has = true; } else area.Encapsulate(b);
            }
            if (!has) { log.Add("!! Healing spirit: no rooms found."); return; }

            var spawner = new GameObject("Healing Spirit").AddComponent<HealingSpiritSpawner>();
            spawner.transform.SetParent(root, false);
            spawner.area = area;

            var spirit = new GameObject("Spirit");
            spirit.transform.SetParent(spawner.transform, false);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(asset, spirit.transform);
            model.transform.localScale = Vector3.one * (1.1f * CharacterScale.Value);
            var animator = model.GetComponent<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(k_GhostController);
            var mat = GetOrCreateSpiritMaterial(model);
            if (mat != null)
                foreach (var r in model.GetComponentsInChildren<Renderer>())
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                    r.sharedMaterials = mats;
                }
            model.AddComponent<FloatBob>().amplitude = 0.12f;

            var glow = new GameObject("Glow").AddComponent<Light>();
            glow.transform.SetParent(spirit.transform, false);
            glow.transform.localPosition = Vector3.up * 1.8f;
            glow.type = LightType.Point;
            glow.color = new Color(0.45f, 1f, 0.6f);
            glow.range = 5f;
            glow.intensity = 2f;
            glow.shadows = LightShadows.None;

            spirit.AddComponent<HealingSpirit>();
            spawner.spirit = spirit.GetComponent<HealingSpirit>();
            log.Add($"Healing spirit: 1 at a time, random reachable spot in the house ({area.size.x:0} x {area.size.z:0} m), 50% heal, back 60 s after use.");
        }

        /// <summary>
        /// The ghost's own shader graph exposes no colour, so the spirit gets a URP Lit copy of its textures, tinted
        /// green and glowing, to read as friendly next to the eyes.
        /// </summary>
        static Material GetOrCreateSpiritMaterial(GameObject model)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(k_SpiritMat);
            if (existing != null) return existing;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return null;
            const string tex = "Assets/_3DStealthGame/Art/Textures/Characters/";
            var m = new Material(shader) { name = "HealingSpirit" };
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture>(tex + "Ghost_Albedo.tif"));
            m.SetColor("_BaseColor", new Color(0.45f, 1f, 0.6f, 1f));
            var normal = AssetDatabase.LoadAssetAtPath<Texture>(tex + "Ghost_Normal.tif");
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); }
            var occlusion = AssetDatabase.LoadAssetAtPath<Texture>(tex + "Ghost_Occlusion.tif");
            if (occlusion != null) { m.SetTexture("_OcclusionMap", occlusion); m.EnableKeyword("_OCCLUSIONMAP"); }
            m.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture>(tex + "Ghost_Albedo.tif"));
            m.SetColor("_EmissionColor", new Color(0.15f, 0.55f, 0.25f));
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.SetFloat("_Smoothness", 0.6f);
            DoorTools.EnsureFolder("Assets/_Project/Art/Materials");
            AssetDatabase.CreateAsset(m, k_SpiritMat);
            return m;
        }

        // ---------- HUD ----------

        /// <summary>UI Toolkit HUD (health, stamina, game over) for the main scene.</summary>
        internal static void BuildHUD(Transform root, List<string> log)
        {
            var tree = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.VisualTreeAsset>(k_HudUxml);
            var panel = GetOrCreatePanelSettings();
            if (tree == null || panel == null) { log.Add("!! HUD: UXML or PanelSettings missing."); return; }
            var go = new GameObject("HUD");
            go.transform.SetParent(root, false);
            var doc = go.AddComponent<UnityEngine.UIElements.UIDocument>();
            doc.panelSettings = panel;
            doc.visualTreeAsset = tree;
            go.AddComponent<Ashcombe.UI.GameHUD>();
            go.AddComponent<Ashcombe.UI.JournalScreen>();
            go.AddComponent<Ashcombe.UI.KeypadScreen>();
            go.AddComponent<Ashcombe.UI.AltarChoiceScreen>();
            go.AddComponent<Ashcombe.UI.EndingScreen>();
            go.AddComponent<Ashcombe.UI.PauseMenu>();
            new GameObject("Game State").AddComponent<GameState>().transform.SetParent(root, false);
            log.Add("HUD: health + stamina bars, toasts, journal [Tab], game over (Retry from checkpoint / Quit). GameState in the scene.");
        }

        // ---------- Monster lamps: some flicker, some burn steady ----------

        /// <summary>
        /// Owner: of all monster lamps, 6 in 10 keep flickering and 4 in 10 burn steady. Lamps are ordered through
        /// the house (by 8 m area, then position) and dealt out F S F F S, so every area gets a mix. Steady lamps keep
        /// their light at the middle of their flicker range. Re-runnable: new lamps join the pattern.
        /// </summary>
        internal static void MixLampFlicker(Scene scene, List<string> log)
        {
            var lamps = new List<(Transform lamp, MonoBehaviour flicker)>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (!t.name.StartsWith("Monster_Lamp")) continue;
                    var f = t.GetComponentsInChildren<MonoBehaviour>(true).FirstOrDefault(m => m != null && m.GetType().Name == "LightFlicker");
                    if (f != null) lamps.Add((t, f));
                }
            if (lamps.Count == 0) { log.Add("Lamps: no Monster_Lamp with a LightFlicker found."); return; }

            var ordered = lamps.OrderBy(l => Mathf.FloorToInt(l.lamp.position.x / 8f))
                               .ThenBy(l => Mathf.FloorToInt(l.lamp.position.z / 8f))
                               .ThenBy(l => l.lamp.position.x).ThenBy(l => l.lamp.position.z).ToList();
            bool[] pattern = { true, false, true, true, false }; // true = flickers (3 : 2 = 6 : 4)
            int flickering = 0, steady = 0;
            for (int i = 0; i < ordered.Count; i++)
            {
                var (lamp, flicker) = ordered[i];
                bool flick = pattern[i % pattern.Length];
                var so = new SerializedObject(flicker);
                var light = so.FindProperty("flickeringLight").objectReferenceValue as Light;
                float min = so.FindProperty("lightIntensityMin").floatValue, max = so.FindProperty("lightIntensityMax").floatValue;
                Undo.RecordObject(flicker, "Lamp flicker mix");
                flicker.enabled = flick;
                EditorUtility.SetDirty(flicker);
                if (!flick && light != null)
                {
                    Undo.RecordObject(light, "Steady lamp");
                    light.intensity = (min + max) * 0.5f;
                    EditorUtility.SetDirty(light);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(light);
                }
                PrefabUtility.RecordPrefabInstancePropertyModifications(flicker);
                if (flick) flickering++; else steady++;
            }
            log.Add($"Lamps: {lamps.Count} monster lamps, {flickering} flicker / {steady} steady (owner 6 : 4), mixed through every area.");
        }

        /// <summary>Batch: the flicker mix only (keeps the owner's scene edits).</summary>
        public static void MixLampFlickerBatch()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            var log = new List<string>();
            MixLampFlicker(scene, log);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log("[Ashcombe] Lamp batch:" + System.Environment.NewLine + "  " + string.Join(System.Environment.NewLine + "  ", log));
        }

        // ---------- Things that move must not be Static ----------

        /// <summary>
        /// Tutorial props come marked Static (incl. batching): a static-batched mesh stays drawn where it stood even
        /// when its object moves (the picked-up bottle stayed on the table). Clear the flags on everything that
        /// moves, swings, opens, floats or vanishes.
        /// </summary>
        internal static void UnstaticMovers(Scene scene, List<string> log)
        {
            var movers = new List<Component>();
            movers.AddRange(Object.FindObjectsByType<Throwable>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            movers.AddRange(Object.FindObjectsByType<Door>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            movers.AddRange(Object.FindObjectsByType<TransitionDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            movers.AddRange(Object.FindObjectsByType<ExitDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            movers.AddRange(Object.FindObjectsByType<KeyItem>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            movers.AddRange(Object.FindObjectsByType<JournalPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            movers.AddRange(Object.FindObjectsByType<HealingSpirit>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            movers.AddRange(Object.FindObjectsByType<Ashcombe.AI.GhostBrain>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            movers.AddRange(Object.FindObjectsByType<Ashcombe.AI.Gargoyle>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            movers.AddRange(Object.FindObjectsByType<Ashcombe.Puzzles.MusicBox>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            movers.AddRange(Object.FindObjectsByType<Ashcombe.Puzzles.SigilPlaque>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            movers.AddRange(Object.FindObjectsByType<Ashcombe.Puzzles.LiberPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            int n = 0;
            foreach (var m in movers)
            {
                if (m == null || m.gameObject.scene != scene) continue;
                foreach (var t in m.GetComponentsInChildren<Transform>(true))
                {
                    if (GameObjectUtility.GetStaticEditorFlags(t.gameObject) == 0) continue;
                    Undo.RecordObject(t.gameObject, "Not static");
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
                    n++;
                }
            }
            log.Add($"Static flags cleared on {n} moving object(s) (thrown bottles, doors, pickups, enemies...).");
        }

        // ---------- Hearing tuned for the scaled map (2026-10-21) ----------

        internal static void TuneHearing(Scene scene, List<string> log)
        {
            foreach (var m in Object.FindObjectsByType<Ashcombe.Puzzles.MusicBox>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            { Undo.RecordObject(m, "Hearing"); m.noiseRadius = 35f; EditorUtility.SetDirty(m); }
            int bottles = 0;
            foreach (var t in Object.FindObjectsByType<Throwable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            { Undo.RecordObject(t, "Hearing"); t.impactNoiseRadius = 18f; EditorUtility.SetDirty(t); bottles++; }
            foreach (var s in Object.FindObjectsByType<Ashcombe.Puzzles.SigilCircle>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            { Undo.RecordObject(s, "Hearing"); s.gongNoiseRadius = 30f; EditorUtility.SetDirty(s); }
            foreach (var a in Object.FindObjectsByType<EffigyAwakener>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (a.effigy == null) continue;
                var p = a.effigy.GetComponent<GhostPerception>();
                Undo.RecordObject(p, "Hearing");
                p.hearingMultiplier = 2f;
                EditorUtility.SetDirty(p);
                Undo.RecordObject(a.effigy, "Hearing");
                a.effigy.investigateSpeed = a.effigy.alertRunSpeed;
                EditorUtility.SetDirty(a.effigy);
            }
            log.Add($"Hearing: music box 35 m, {bottles} bottle(s) 18 m, gong 30 m (walking distance through doorways); Effigy hears x2 and runs to what it hears.");
        }

        public static void TuneHearingBatch()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            var log = new List<string>();
            TuneHearing(scene, log);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log("[Ashcombe] Hearing batch:" + System.Environment.NewLine + "  " + string.Join(System.Environment.NewLine + "  ", log));
        }

        /// <summary>Batch: only the static-flag fix (keeps the owner's scene edits).</summary>
        public static void UnstaticMoversBatch()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            var log = new List<string>();
            UnstaticMovers(scene, log);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log("[Ashcombe] Movers:" + System.Environment.NewLine + "  " + string.Join(System.Environment.NewLine + "  ", log));
        }

        /// <summary>Batch: the pause menu on the existing HUD (keeps the owner's scene edits).</summary>
        public static void AddPauseBatch()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            int n = 0;
            foreach (var hud in Object.FindObjectsByType<Ashcombe.UI.GameHUD>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (hud.GetComponent<Ashcombe.UI.PauseMenu>() == null)
                {
                    hud.gameObject.AddComponent<Ashcombe.UI.PauseMenu>();
                    n++;
                }
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log($"[Ashcombe] Pause menu added to {n} HUD(s).");
        }

        internal static UnityEngine.UIElements.PanelSettings GetOrCreatePanelSettings()
        {
            var existing = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(k_PanelSettings);
            if (existing != null) return existing;
            var ps = ScriptableObject.CreateInstance<UnityEngine.UIElements.PanelSettings>();
            ps.themeStyleSheet = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.ThemeStyleSheet>(k_Theme);
            ps.scaleMode = UnityEngine.UIElements.PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = new Vector2Int(1920, 1080);
            ps.match = 0.5f;
            AssetDatabase.CreateAsset(ps, k_PanelSettings);
            return ps;
        }

        // ---------- Locked doorways ----------

        /// <summary>
        /// The "Gap Wall (Ritual door)" closing the corridor's dead end (void behind it) stays as a plain wall; the
        /// Ritual Wing door the old tool dropped there is parked until it gets its own place.
        /// </summary>
        internal static void TidyCorridorGapWall(Scene scene, List<string> log)
        {
            var gap = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Gap Wall (Ritual door)");
            if (gap == null) return;
            Undo.RecordObject(gap, "Rename gap wall");
            gap.name = "Gap Wall (corridor end)";
            log.Add("Corridor dead end: kept the filler wall (renamed 'Gap Wall (corridor end)').");

            var ritual = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Door_ToRitualWing");
            if (ritual != null && ritual.activeSelf && (ritual.transform.position - gap.transform.position).magnitude < 4f)
            {
                Undo.RecordObject(ritual, "Park ritual door");
                ritual.SetActive(false);
                log.Add("!! Door_ToRitualWing had been dropped on that wall (oversized): disabled until it gets its own place.");
            }
        }

        /// <summary>
        /// One-time: a <see cref="DoorwayMarker"/> in the opening between two posts of <paramref name="room"/>
        /// (Eleanor's bedroom entrance), door as tall as the wall.
        /// </summary>
        internal static void EnsureDoorwayBetweenPosts(Scene scene, string room, string postA, string postB, List<string> log)
        {
            if (Object.FindObjectsByType<DoorwayMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(m => m.gameObject.scene == scene))
                return;
            var roomGo = scene.GetRootGameObjects().FirstOrDefault(g => g.name == room);
            var a = roomGo != null ? roomGo.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == postA) : null;
            var b = roomGo != null ? roomGo.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == postB) : null;
            if (a == null || b == null)
            {
                log.Add($"!! Bedroom doorway: posts '{postA}'/'{postB}' not found in {room}; no locked door.");
                return;
            }

            Bounds ba = MeshBounds(a.gameObject), bb = MeshBounds(b.gameObject);
            bool alongX = Mathf.Abs(ba.center.x - bb.center.x) > Mathf.Abs(ba.center.z - bb.center.z);
            if ((alongX ? ba.center.x : ba.center.z) > (alongX ? bb.center.x : bb.center.z)) { var t = ba; ba = bb; bb = t; }
            float lo = alongX ? ba.max.x : ba.max.z, hi = alongX ? bb.min.x : bb.min.z;
            float width = hi - lo, mid = (lo + hi) / 2f;
            float floor = Mathf.Min(ba.min.y, bb.min.y), top = Mathf.Min(ba.max.y, bb.max.y);
            float across = alongX ? (ba.center.z + bb.center.z) / 2f : (ba.center.x + bb.center.x) / 2f;
            float depth = alongX ? Mathf.Min(ba.size.z, bb.size.z) : Mathf.Min(ba.size.x, bb.size.x);
            Vector3 axis = alongX ? Vector3.right : Vector3.forward;
            Vector3 centre = alongX ? new Vector3(mid, floor, across) : new Vector3(across, floor, mid);

            var marker = new GameObject("Doorway_Bedroom (locked)");
            SceneManager.MoveGameObjectToScene(marker, scene);
            Undo.RegisterCreatedObjectUndo(marker, "Doorway marker");
            marker.transform.SetPositionAndRotation(centre, Quaternion.LookRotation(Vector3.Cross(axis, Vector3.up)));
            var m = marker.AddComponent<DoorwayMarker>();
            m.width = width;
            m.height = top - floor; // up to the top of the wall, like the Ritual Wing door
            m.insideRoom = room;
            log.Add($"Bedroom doorway ({postA}-{postB}): locked door marker {width:0.00} x {m.height:0.00} m at ({centre.x:0.00}, {centre.z:0.00}).");
        }

        /// <summary>
        /// Locked doors used to be rebuilt under the generated root every run (hand edits were lost). Before the
        /// generated root is cleared, move them under their marker so they persist from now on.
        /// </summary>
        internal static void AdoptLockedDoors(Scene scene, string generatedRoot, List<string> log)
        {
            var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == generatedRoot);
            var holder = root != null ? root.transform.Find("Locked Doors") : null;
            if (holder == null) return;
            foreach (var m in Object.FindObjectsByType<DoorwayMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var door = holder.Find($"Door ({m.name})");
                if (door == null || m.GetComponentInChildren<Door>(true) != null) continue;
                Undo.SetTransformParent(door, m.transform, "Keep locked door");
                log.Add($"'{door.name}' now lives under its marker; your size/position edits are kept on every setup run.");
            }
        }

        /// <summary>Older markers carried a wooden beam over a 3.2 m door: drop it, the door now reaches the wall top.</summary>
        static void MigrateLintel(DoorwayMarker m, List<string> log)
        {
            var lintel = m.transform.Find("Lintel");
            if (lintel == null) return;
            Undo.RecordObject(m, "Full-height door");
            m.height = MeshBounds(lintel.gameObject).max.y - m.transform.position.y;
            Undo.DestroyObjectImmediate(lintel.gameObject);
            log.Add($"'{m.name}': beam removed, door now {m.height:0.00} m tall (up to the wall top).");
        }

        /// <summary>Builds a locked door at every marker, plus its key. Returns marker → door.</summary>
        internal static Dictionary<DoorwayMarker, Door> BuildLockedDoors(Scene scene, Transform root, System.Func<Vector3, (bool ok, Vector3 p)> snap,
            List<string> log)
        {
            var result = new Dictionary<DoorwayMarker, Door>();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_DoorPrefab);
            if (prefab == null) prefab = DoorTools.LoadOrCreateDoorPrefab();
            var parent = new GameObject("Keys").transform;
            parent.SetParent(root, false);

            foreach (var m in Object.FindObjectsByType<DoorwayMarker>(FindObjectsSortMode.None))
            {
                if (m.gameObject.scene != scene) continue;
                MigrateLintel(m, log);

                // The door lives under its marker and is built once: hand edits (size, position) are kept.
                var existing = m.GetComponentInChildren<Door>(true);
                if (existing != null)
                {
                    Undo.RecordObject(existing, "Locked door");
                    existing.locked = true;
                    existing.requiredKey = m.keyId;
                    existing.vanishOnUnlock = m.vanishOnUnlock;
                    result[m] = existing;
                    if (!KeyComesFromMusicBox(m.keyId)) PlaceKey(scene, parent, m, snap, log);
                    log.Add($"Locked door '{m.name}' kept as placed (needs '{m.keyId}'" + (m.vanishOnUnlock ? ", vanishes when unlocked)." : ")."));
                    continue;
                }

                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, m.transform);
                Undo.RegisterCreatedObjectUndo(inst, "Locked door");
                inst.name = $"Door ({m.name})";

                // Front of the door (the side with the handle) faces away from the locked room, toward the player.
                Quaternion rot = m.transform.rotation;
                var inside = scene.GetRootGameObjects().FirstOrDefault(g => g.name == m.insideRoom);
                if (inside != null && Vector3.Dot(MeshBounds(inside).center - m.transform.position, rot * Vector3.forward) > 0f)
                    rot = Quaternion.LookRotation(-(rot * Vector3.forward), Vector3.up);
                Vector3 right = rot * Vector3.right;
                float w = m.width + k_DoorOverlap; // tuck the edges into the posts (their flared bases set the measured gap)
                inst.transform.SetPositionAndRotation(m.transform.position - right * (w / 2f), rot);

                var door = inst.GetComponent<Door>();
                var box = inst.GetComponentInChildren<BoxCollider>();
                if (door.hinge != null && box != null)
                    door.hinge.localScale = new Vector3(w / Mathf.Max(0.01f, box.size.x), m.height / Mathf.Max(0.01f, box.size.y), 1f);
                door.locked = true;
                door.requiredKey = m.keyId;
                door.vanishOnUnlock = m.vanishOnUnlock;
                door.lockedPrompt = "Locked";
                result[m] = door;

                if (!KeyComesFromMusicBox(m.keyId)) PlaceKey(scene, parent, m, snap, log);
                log.Add($"Locked door '{m.name}' ({w:0.00} m) needs '{m.keyId}'" + (m.vanishOnUnlock ? ", vanishes when unlocked." : "."));
            }
            return result;
        }

        static void PlaceKey(Scene scene, Transform parent, DoorwayMarker m, System.Func<Vector3, (bool ok, Vector3 p)> snap, List<string> log)
        {
            var room = scene.GetRootGameObjects().FirstOrDefault(g => g.name.Trim() == m.keyRoom.Trim());
            if (room == null) { log.Add($"!! Key room '{m.keyRoom}' not found; no key for '{m.name}'."); return; }
            Bounds rb = MeshBounds(room);

            // On the largest table-height surface in the room, else on the floor in the middle.
            Bounds best = default;
            float bestArea = 0f;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (r.transform.root.name.StartsWith("_Ashcombe")) continue;
                Bounds fb = r.bounds;
                if (!rb.Contains(new Vector3(fb.center.x, rb.center.y, fb.center.z))) continue;
                if (fb.max.y < 0.8f || fb.max.y > 1.6f || fb.size.y > 1.6f) continue;
                float area = fb.size.x * fb.size.z * (IsSurface(r.name) ? 4f : 1f); // tables first
                if (area > bestArea && fb.size.x * fb.size.z < 12f) { bestArea = area; best = fb; }
            }
            Vector3 pos;
            if (bestArea > 0.3f) pos = new Vector3(best.center.x, best.max.y, best.center.z);
            else
            {
                var s = snap(rb.center);
                if (!s.ok) { log.Add($"!! No spot for the key in '{m.keyRoom}'."); return; }
                pos = s.p;
            }

            var key = BuildKey(parent, pos, m.keyId, m.keyName);
            log.Add($"Key '{m.keyName}' placed in {m.keyRoom} at ({pos.x:0.0}, {pos.y:0.00}, {pos.z:0.0}) (placeholder for the music box).");
        }

        static bool KeyComesFromMusicBox(string keyId) =>
            Object.FindObjectsByType<Ashcombe.Puzzles.MusicBox>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Any(b => b.key != null && b.key.keyId == keyId)
            || Object.FindObjectsByType<KeyItem>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Any(k => k.keyId == keyId && k.GetComponentInParent<Drawer>(true) != null); // the storage key: sideboard drawer

        /// <summary>A key lying flat at <paramref name="pos"/>, with a glint and its interact trigger.</summary>
        internal static KeyItem BuildKey(Transform parent, Vector3 pos, string keyId, string keyName, string modelPath = null, float length = 0.35f)
        {
            var go = new GameObject($"Key ({keyName})");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath ?? k_KeyModel);
            if (model != null)
            {
                var mi = (GameObject)PrefabUtility.InstantiatePrefab(model, go.transform);
                mi.transform.localPosition = Vector3.zero;
                mi.transform.localRotation = modelPath == null ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.Euler(90f, 0f, 0f); // lying flat
                Bounds kb = MeshBounds(mi);
                float s = kb.size.magnitude > 0.01f ? length * CharacterScale.Value / kb.size.magnitude : 1f;
                mi.transform.localScale = Vector3.one * s;
                kb = MeshBounds(mi);
                mi.transform.position += new Vector3(0f, pos.y - kb.min.y + 0.01f, 0f);
            }

            var glint = new GameObject("Glint").AddComponent<Light>();
            glint.transform.SetParent(go.transform, false);
            glint.transform.localPosition = Vector3.up * 0.3f;
            glint.type = LightType.Point;
            glint.color = new Color(1f, 0.85f, 0.5f);
            glint.range = 1.2f;
            glint.intensity = 0.8f;
            glint.shadows = LightShadows.None;

            var zone = new GameObject("InteractZone");
            zone.layer = GameLayers.Interactable;
            zone.transform.SetParent(go.transform, false);
            zone.transform.localPosition = Vector3.up * 0.15f;
            var col = zone.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = new Vector3(0.6f, 0.3f, 0.6f);

            var key = go.AddComponent<KeyItem>();
            key.keyId = keyId;
            key.displayName = keyName;
            return key;
        }

        // ---------- Music box (Kitchen) ----------

        /// <summary>
        /// Ada Finch's music box holding the bedroom key, on a kitchen counter. Persistent under the story root
        /// (built once; hand placement kept). Replaces the loose placeholder key.
        /// </summary>
        internal static void EnsureMusicBox(Scene scene, Transform story, List<string> log)
        {
            if (story.Find("Music Box") != null) return;
            var (ok, pos, rot) = TopOf(scene, "Room_Kitchen Props", "Cabinate_A (2)", 0f);
            if (!ok) { log.Add("!! Music box: Kitchen counter not found; place it by hand."); return; }
            pos = FreeSpotOnTop(FindProp(scene, "Room_Kitchen Props", "Cabinate_A (2)"), 0.35f, pos);

            var wood = GetOrCreateLit("Assets/_Project/Art/Materials/MusicBoxWood.mat", new Color(0.6f, 0.24f, 0.12f), new Color(0.1f, 0.035f, 0.012f));
            var gold = GetOrCreateLit("Assets/_Project/Art/Materials/Brass.mat", new Color(0.75f, 0.58f, 0.25f), new Color(0.08f, 0.06f, 0.02f));
            var velvet = GetOrCreateLit("Assets/_Project/Art/Materials/Velvet.mat", new Color(0.35f, 0.05f, 0.08f), Color.black);

            var root = new GameObject("Music Box");
            Undo.RegisterCreatedObjectUndo(root, "Music box");
            root.transform.SetParent(story, false);
            // Front (and the opening lid's view) faces the middle of the kitchen; the hinge is on the wall side.
            var kitchen = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Room_Kitchen");
            Vector3 toRoom = kitchen != null ? Flat(MeshBounds(kitchen).center - pos) : Flat(rot * Vector3.forward);
            root.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(toRoom, Vector3.up));

            const float w = 0.5f, h = 0.24f, d = 0.34f;
            Cube(root.transform, "Box", new Vector3(0f, h / 2f, 0f), new Vector3(w, h, d), wood);
            Cube(root.transform, "Lining", new Vector3(0f, h + 0.001f, 0f), new Vector3(w - 0.06f, 0.002f, d - 0.06f), velvet);
            var lid = new GameObject("Lid").transform; // pivot on the back edge
            lid.SetParent(root.transform, false);
            lid.localPosition = new Vector3(0f, h, -d / 2f);
            Cube(lid, "LidPanel", new Vector3(0f, 0.02f, d / 2f), new Vector3(w, 0.04f, d), wood);
            Cube(lid, "Clasp", new Vector3(0f, 0.0f, d + 0.005f), new Vector3(0.06f, 0.05f, 0.02f), gold);
            var dancer = Cylinder(root.transform, "Dancer", new Vector3(-0.15f, h + 0.06f, 0f), new Vector3(0.04f, 0.06f, 0.04f), gold);

            var zone = new GameObject("InteractZone");
            zone.layer = GameLayers.Interactable;
            zone.transform.SetParent(root.transform, false);
            zone.transform.localPosition = Vector3.up * (h / 2f + 0.05f);
            var col = zone.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = new Vector3(w + 0.25f, h + 0.25f, d + 0.25f);

            var glint = new GameObject("Glint").AddComponent<Light>();
            glint.transform.SetParent(root.transform, false);
            glint.transform.localPosition = new Vector3(0f, 0.55f, 0.45f); // in front, so the box face is lit
            glint.type = LightType.Point;
            glint.color = new Color(1f, 0.8f, 0.55f);
            glint.range = 2f;
            glint.intensity = 1.1f;
            glint.shadows = LightShadows.None;

            var key = BuildKey(root.transform, root.transform.TransformPoint(new Vector3(0.08f, h + 0.005f, 0f)), "BedroomKey", "bedroom key");
            key.transform.localRotation = Quaternion.identity;
            var keyZone = key.transform.Find("InteractZone");
            if (keyZone != null) keyZone.localPosition = Vector3.up * 0.12f;
            key.gameObject.SetActive(false);

            var box = root.AddComponent<Ashcombe.Puzzles.MusicBox>();
            box.key = key;
            box.lid = lid;
            box.dancer = dancer;
            box.interactZone = col;
            log.Add($"Music box placed on the kitchen counter at ({pos.x:0.0}, {pos.y:0.00}, {pos.z:0.0}); the bedroom key is inside.");
        }

        /// <summary>
        /// Point on the top of <paramref name="surface"/> farthest from the small props already standing on it
        /// (jars, pots), at least <paramref name="clearance"/> in from the edges.
        /// </summary>
        static Vector3 FreeSpotOnTop(Transform surface, float clearance, Vector3 fallback)
        {
            if (surface == null) return fallback;
            Bounds top = MeshBounds(surface.gameObject);
            var others = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                .Where(r => !r.transform.IsChildOf(surface) && r.bounds.size.y < 1f && r.bounds.min.y > top.max.y - 0.15f &&
                            r.bounds.min.y < top.max.y + 0.3f && top.Contains(new Vector3(r.bounds.center.x, top.center.y, r.bounds.center.z)))
                .Select(r => r.bounds).ToList();
            Vector3 best = fallback;
            float bestScore = -1f;
            for (float x = top.min.x + clearance; x <= top.max.x - clearance + 0.001f; x += 0.05f)
            for (float z = top.min.z + clearance; z <= top.max.z - clearance + 0.001f; z += 0.05f)
            {
                var p = new Vector3(x, top.max.y, z);
                float score = others.Count == 0 ? 1f : others.Min(o => Vector2.Distance(new Vector2(o.ClosestPoint(p).x, o.ClosestPoint(p).z), new Vector2(x, z)));
                if (score > bestScore) { bestScore = score; best = p; }
            }
            return best;
        }

        // ---------- Candle cipher (Bedroom) + Ritual Wing lock ----------

        const string k_CandlePrefab = "Assets/_3DStealthGame/Prefabs/Environment/Decorations/Diningroom/Candlestick.prefab";

        /// <summary>
        /// Three unlit candles on the bedroom mantelpiece under the mirror, and the code text on the mirror (shown
        /// only while all three burn). Persistent under the story root, built once.
        /// </summary>
        internal static void EnsureCandleCipher(Scene scene, Transform story, List<string> log)
        {
            if (story.Find("Candle Cipher") != null) return;
            var mirror = FindProp(scene, "Room_Bedroom Props", "Mirror");
            var mantel = FindProp(scene, "Room_Bedroom Props", "Fireplace");
            var room = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Room_Bedroom");
            if (mirror == null || mantel == null || room == null) { log.Add("!! Candle cipher: bedroom mirror/fireplace not found."); return; }

            Bounds mb = MeshBounds(mirror.gameObject), fb = MeshBounds(mantel.gameObject);
            Vector3 roomCentre = MeshBounds(room).center;
            // Mirror normal = its thin axis, pointing into the room.
            Vector3 n = mb.size.x < mb.size.z ? Vector3.right : Vector3.forward;
            if (Vector3.Dot(roomCentre - mb.center, n) < 0f) n = -n;
            Vector3 along = Vector3.Cross(Vector3.up, n);

            var root = new GameObject("Candle Cipher");
            Undo.RegisterCreatedObjectUndo(root, "Candle cipher");
            root.transform.SetParent(story, false);
            root.transform.position = new Vector3(fb.center.x, fb.max.y, fb.center.z);

            // Code on the mirror.
            var textGo = new GameObject("Mirror Code");
            textGo.transform.SetParent(root.transform, false);
            // Upper part of the mirror, above the candle flames.
            Vector3 codePos = new Vector3(mb.center.x, mb.max.y - 0.12f, mb.center.z) + n * 0.02f;
            textGo.transform.SetPositionAndRotation(codePos, Quaternion.LookRotation(-n, Vector3.up));
            var tmp = textGo.AddComponent<TMPro.TextMeshPro>();
            tmp.text = "0000";
            tmp.fontSize = 4.5f;
            tmp.alignment = TMPro.TextAlignmentOptions.Center;
            tmp.color = new Color(0.75f, 0.1f, 0.06f);
            tmp.characterSpacing = 18f;
            tmp.rectTransform.sizeDelta = new Vector2(Mathf.Max(mb.size.x, mb.size.z) * 0.9f, 0.45f);

            // Three candles along the mantel, a little toward the room.
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_CandlePrefab);
            float span = Mathf.Min(0.95f, Vector3.Dot(fb.extents, new Vector3(Mathf.Abs(along.x), 0f, Mathf.Abs(along.z))) - 0.35f);
            var candles = new List<CandleLight>();
            for (int i = 0; i < 3; i++)
            {
                var c = new GameObject($"Cipher Candle {i + 1}");
                c.transform.SetParent(root.transform, false);
                Vector3 p = new Vector3(fb.center.x, fb.max.y, fb.center.z) + along * (span * (i - 1)) + n * 0.12f;
                c.transform.SetPositionAndRotation(p, Quaternion.LookRotation(n));
                if (prefab != null)
                {
                    var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, c.transform);
                    model.transform.localPosition = Vector3.zero;
                    model.transform.localRotation = Quaternion.identity;
                    model.transform.localScale = Vector3.one; // tutorial size: keeps the flames below the code on the mirror
                    foreach (var col in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
                    Bounds cb = MeshBounds(model);
                    model.transform.position += Vector3.up * (p.y - cb.min.y);
                }
                Bounds b = MeshBounds(c);
                var light = new GameObject("Light").AddComponent<Light>();
                light.transform.SetParent(c.transform, false);
                light.transform.position = new Vector3(p.x, b.max.y + 0.1f, p.z);
                light.type = LightType.Point;
                light.color = new Color(1f, 0.68f, 0.38f);
                light.range = 4.5f;
                light.intensity = 1.8f;
                light.shadows = LightShadows.None;

                var zone = new GameObject("InteractZone");
                zone.layer = GameLayers.Interactable;
                zone.transform.SetParent(c.transform, false);
                var box = zone.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.center = new Vector3(0f, Mathf.Max(0.6f, b.size.y) / 2f, 0f);
                box.size = new Vector3(0.45f, Mathf.Max(0.6f, b.size.y), 0.45f);

                var candle = c.AddComponent<CandleLight>();
                candle.expectedLit = false; // the house wants these dark: lighting them is noticed (Rule 4)
                candle.startsLit = false;
                candles.Add(candle);
            }

            var cipher = root.AddComponent<Ashcombe.Puzzles.CandleCipher>();
            cipher.candles = candles.ToArray();
            cipher.code = tmp;
            cipher.mirror = mirror;
            log.Add("Candle cipher: 3 unlit candles on the bedroom mantel; the Ritual Wing code shows on the mirror when all burn.");
        }

        /// <summary>The Ritual Wing door gets a four-digit lock (code on the bedroom mirror).</summary>
        internal static void EnsureRitualLock(Scene scene, List<string> log)
        {
            var door = scene.GetRootGameObjects().Select(g => g.GetComponentInChildren<TransitionDoor>(true))
                .FirstOrDefault(d => d != null && d.name == "Door_ToRitualWing");
            if (door == null) { log.Add("!! Ritual Wing lock: Door_ToRitualWing not found."); return; }
            if (door.GetComponent<Ashcombe.Puzzles.CodeLock>() != null) return;
            Undo.RecordObject(door, "Ritual lock");
            door.locked = true;
            door.lockedPrompt = "Try the lock (four dials)";
            Undo.AddComponent<Ashcombe.Puzzles.CodeLock>(door.gameObject);
            log.Add("Door_ToRitualWing: locked with a four-digit code lock (keypad).");
        }

        /// <summary>Batch: add the candle cipher, the Ritual Wing lock and the keypad UI only (keeps the owner's edits).</summary>
        public static void AddCipherBatch()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            Physics.SyncTransforms();
            var log = new List<string>();
            var story = StoryRoot(scene);
            if (System.Environment.GetCommandLineArgs().Contains("-rebuildCipher"))
            {
                var old = story.Find("Candle Cipher");
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }
            EnsureCandleCipher(scene, story, log);
            EnsureRitualLock(scene, log);
            foreach (var hud in Object.FindObjectsByType<Ashcombe.UI.GameHUD>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (hud.GetComponent<Ashcombe.UI.KeypadScreen>() == null)
                {
                    hud.gameObject.AddComponent<Ashcombe.UI.KeypadScreen>();
                    log.Add("HUD: keypad added.");
                }
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log("[Ashcombe] Cipher batch:\n  " + string.Join("\n  ", log));
        }

        // ---------- Ritual circle, Liber, AI Director (Ritual Wing) ----------

        const string k_WingRoot = "Ritual Wing (Generated)";

        /// <summary>
        /// The circle puzzle and the Book, laid over the generated Ritual Wing's placeholder circle and altar (which
        /// are hidden). Persistent under the story root, so rebuilding the wing never touches them.
        /// </summary>
        internal static void EnsureRitualPuzzle(Scene scene, Transform story, List<string> log)
        {
            var wing = scene.GetRootGameObjects().FirstOrDefault(g => g.name == k_WingRoot);
            if (wing == null) { log.Add("!! Ritual puzzle: Ritual Wing not found."); return; }
            var oldCircle = wing.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Sigil Circle");
            var oldBook = wing.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.StartsWith("Liber Vinculorum"));

            if (story.Find("Ritual Circle") == null && oldCircle != null)
            {
                var stone = GetOrCreateLit("Assets/_Project/Art/Materials/SigilStone.mat", new Color(0.18f, 0.16f, 0.15f), Color.black);
                stone.EnableKeyword("_EMISSION");
                stone.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;

                var root = new GameObject("Ritual Circle");
                Undo.RegisterCreatedObjectUndo(root, "Ritual circle");
                root.transform.SetParent(story, false);
                var olds = oldCircle.Cast<Transform>().Where(t => t.name.StartsWith("Sigil_")).OrderBy(t => t.name).ToList();
                float ring = olds.Count > 0 ? olds.Average(t => Vector3.Distance(Flat3(t.position), Flat3(oldCircle.position))) : 3.3f;

                // The magic circle the team placed in the room is the circle: centre the plaques on it and grow it
                // to hold them (owner, 2026-10-20).
                Vector3 offset = Vector3.zero;
                var art = scene.GetRootGameObjects().FirstOrDefault(g => g.name.StartsWith("magic circle model"));
                if (art != null)
                {
                    Vector3 c = MeshBounds(art).center;
                    offset = new Vector3(c.x - oldCircle.position.x, 0f, c.z - oldCircle.position.z);
                    FitCircleArt(art, oldCircle.position + offset, (ring + 0.9f) * 2f, log);
                }
                root.transform.position = oldCircle.position + offset;

                var circle = root.AddComponent<Ashcombe.Puzzles.SigilCircle>();
                circle.radius = ring + 1.2f;
                for (int i = 0; i < StoryText.CircleSigils.Length; i++)
                {
                    Vector3 pos = (i < olds.Count ? olds[i].position
                        : oldCircle.position + Quaternion.Euler(0f, i * 360f / 7f, 0f) * Vector3.forward * ring) + offset;
                    string sigil = StoryText.CircleSigils[i];
                    var p = new GameObject($"Sigil ({sigil})");
                    p.transform.SetParent(root.transform, false);
                    p.transform.position = new Vector3(pos.x, oldCircle.position.y, pos.z);
                    // Text reads upright for someone standing outside the circle facing in.
                    Vector3 inward = Flat3(root.transform.position - p.transform.position).normalized;
                    p.transform.rotation = Quaternion.LookRotation(inward, Vector3.up);

                    var plate = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    plate.name = "Plate";
                    Object.DestroyImmediate(plate.GetComponent<Collider>());
                    plate.transform.SetParent(p.transform, false);
                    plate.transform.localPosition = Vector3.up * 0.04f;
                    plate.transform.localScale = new Vector3(1.0f, 0.04f, 1.0f);
                    var plateRenderer = plate.GetComponent<MeshRenderer>();
                    plateRenderer.sharedMaterial = stone;

                    var label = new GameObject("Label");
                    label.transform.SetParent(plate.transform.parent, false);
                    label.transform.localPosition = Vector3.up * 0.085f;
                    label.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    var tmp = label.AddComponent<TMPro.TextMeshPro>();
                    tmp.text = sigil.ToUpperInvariant();
                    tmp.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
                    tmp.enableAutoSizing = true;
                    tmp.fontSizeMin = 1f;
                    tmp.fontSizeMax = 2.2f;
                    tmp.alignment = TMPro.TextAlignmentOptions.Center;
                    tmp.color = new Color(0.85f, 0.7f, 0.45f);
                    tmp.rectTransform.sizeDelta = new Vector2(0.85f, 0.35f);
                    label.transform.SetParent(plate.transform, true);

                    var zone = new GameObject("InteractZone");
                    zone.layer = GameLayers.Interactable;
                    zone.transform.SetParent(p.transform, false);
                    zone.transform.localPosition = Vector3.up * 0.15f;
                    var box = zone.AddComponent<BoxCollider>();
                    box.isTrigger = true;
                    box.size = new Vector3(1.0f, 0.3f, 1.0f);

                    var plaque = p.AddComponent<Ashcombe.Puzzles.SigilPlaque>();
                    plaque.sigil = sigil;
                    plaque.plate = plate.transform;
                    plaque.glow = plateRenderer;
                    circle.plaques.Add(plaque);
                }
                Undo.RecordObject(oldCircle.gameObject, "Hide placeholder circle");
                oldCircle.gameObject.SetActive(false);
                log.Add($"Ritual circle: 7 sigil plaques (Candle, Bell, Ladle, Key + 3 decoys) round a {ring:0.0} m ring; order Candle > Bell > Ladle > Key.");
            }

            if (story.Find("Liber Vinculorum") == null && oldBook != null)
            {
                var leather = GetOrCreateLit("Assets/_Project/Art/Materials/LiberLeather.mat", new Color(0.25f, 0.04f, 0.04f), new Color(0.06f, 0.0f, 0.0f));
                var gold = GetOrCreateLit("Assets/_Project/Art/Materials/Brass.mat", new Color(0.75f, 0.58f, 0.25f), new Color(0.08f, 0.06f, 0.02f));
                Bounds bb = MeshBounds(oldBook.gameObject);
                var book = new GameObject("Liber Vinculorum");
                Undo.RegisterCreatedObjectUndo(book, "Liber");
                book.transform.SetParent(story, false);
                book.transform.SetPositionAndRotation(new Vector3(bb.center.x, bb.min.y, bb.center.z), oldBook.rotation);
                Cube(book.transform, "Cover", new Vector3(0f, 0.07f, 0f), new Vector3(0.5f, 0.14f, 0.38f), leather);
                Cube(book.transform, "Clasp", new Vector3(0.25f, 0.07f, 0f), new Vector3(0.04f, 0.08f, 0.1f), gold);
                Cube(book.transform, "Sigil", new Vector3(0f, 0.142f, 0f), new Vector3(0.18f, 0.004f, 0.18f), gold);

                var glint = new GameObject("Glint").AddComponent<Light>();
                glint.transform.SetParent(book.transform, false);
                glint.transform.localPosition = Vector3.up * 0.5f;
                glint.type = LightType.Point;
                glint.color = new Color(1f, 0.35f, 0.25f);
                glint.range = 2.2f;
                glint.intensity = 1.2f;
                glint.shadows = LightShadows.None;

                var zone = new GameObject("InteractZone");
                zone.layer = GameLayers.Interactable;
                zone.transform.SetParent(book.transform, false);
                zone.transform.localPosition = Vector3.up * 0.12f;
                var col = zone.AddComponent<BoxCollider>();
                col.isTrigger = true;
                col.size = new Vector3(0.8f, 0.35f, 0.7f);

                book.AddComponent<Ashcombe.Puzzles.LiberPickup>();
                Undo.RecordObject(oldBook.gameObject, "Hide placeholder book");
                oldBook.gameObject.SetActive(false);
                log.Add("Liber Vinculorum on the altar: taking it wakes the Effigy (or makes it stronger) and checkpoints.");
            }

            if (story.Find("AI Director") == null)
            {
                var dir = new GameObject("AI Director");
                Undo.RegisterCreatedObjectUndo(dir, "AI Director");
                dir.transform.SetParent(story, false);
                dir.AddComponent<AIDirector>();
                log.Add("AI Director: once the Book is taken, eyes turn uneasy and screams send them hunting for 20 s.");
            }
        }

        static Vector3 Flat3(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>
        /// Grows the team's magic circle (flat, layered) to <paramref name="diameter"/> around <paramref name="centre"/>,
        /// keeping its height. Only grows it once (a re-run finds it already big enough).
        /// </summary>
        static void FitCircleArt(GameObject art, Vector3 centre, float diameter, List<string> log)
        {
            Bounds b = MeshBounds(art);
            float size = Mathf.Max(b.size.x, b.size.z);
            if (size <= 0.01f || size >= diameter * 0.9f) return;
            float k = diameter / size;
            Undo.RecordObject(art.transform, "Grow magic circle");
            Vector3 sc = art.transform.localScale;
            art.transform.localScale = new Vector3(sc.x * k, sc.y, sc.z * k);
            b = MeshBounds(art);
            art.transform.position += new Vector3(centre.x - b.center.x, 0f, centre.z - b.center.z);
            log.Add($"Magic circle '{art.name}' grown x{k:0.0} to {diameter:0.0} m so the seven plaques sit on it.");
        }

        /// <summary>
        /// Point/spot lights the owner adds by hand (e.g. monster lamps) arrive with shadows on; too many shadowed
        /// lights overflow URP's shadow atlas. Turn them off outside the Ritual Wing (its altar candles keep theirs).
        /// </summary>
        internal static void QuietNewLights(Scene scene, List<string> log)
        {
            int n = 0;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (l.gameObject.scene != scene || l.type == LightType.Directional || l.shadows == LightShadows.None) continue;
                if (l.transform.root.name == k_WingRoot) continue;
                Undo.RecordObject(l, "Light shadows off");
                l.shadows = LightShadows.None;
                n++;
            }
            if (n > 0) log.Add($"Lights: shadows off on {n} hand-placed point/spot light(s) (URP shadow atlas).");
        }

        /// <summary>Batch: the ritual circle, the Liber, the AI Director and the altar UI only (keeps the owner's edits).</summary>
        public static void AddRitualBatch()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            Physics.SyncTransforms();
            var log = new List<string>();
            var story = StoryRoot(scene);
            if (System.Environment.GetCommandLineArgs().Contains("-rebuildRitual"))
                foreach (var n in new[] { "Ritual Circle", "Liber Vinculorum" })
                {
                    var old = story.Find(n);
                    if (old != null) Object.DestroyImmediate(old.gameObject);
                }
            EnsureRitualPuzzle(scene, story, log);
            foreach (var hud in Object.FindObjectsByType<Ashcombe.UI.GameHUD>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (hud.GetComponent<Ashcombe.UI.AltarChoiceScreen>() == null)
                {
                    hud.gameObject.AddComponent<Ashcombe.UI.AltarChoiceScreen>();
                    log.Add("HUD: altar choice added.");
                }
            QuietNewLights(scene, log);
            DisableBrokenFlickers(scene, log);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log("[Ashcombe] Ritual batch:" + System.Environment.NewLine + "  " + string.Join(System.Environment.NewLine + "  ", log));
        }

        // ---------- Front door (extraction) + collapse phase ----------

        /// <summary>
        /// The front door on the Foyer wall behind the player's start (where the player came in): the extraction
        /// point. Persistent under the story root; built once.
        /// </summary>
        internal static void EnsureFrontDoor(Scene scene, Transform story, GameObject player, List<string> log)
        {
            var existing = story.Find("Front Door");
            if (existing != null) { NudgeClearOfWallProps(existing, log); EnsureExitLamp(existing, log); return; }
            if (player == null) return;
            Vector3 eye = player.transform.position + Vector3.up * 1.5f;
            Vector3 back = -Flat(player.transform.forward);
            if (!Physics.Raycast(eye, back, out RaycastHit hit, 15f, GameLayers.SightBlockerMask, QueryTriggerInteraction.Ignore))
            {
                log.Add("!! Front door: no wall behind the player's start; place it by hand.");
                return;
            }
            Vector3 n = Flat(hit.normal);
            var root = new GameObject("Front Door");
            Undo.RegisterCreatedObjectUndo(root, "Front door");
            root.transform.SetParent(story, false);
            root.transform.SetPositionAndRotation(new Vector3(hit.point.x, player.transform.position.y, hit.point.z) + n * 0.03f,
                Quaternion.LookRotation(n, Vector3.up));

            var prefab = DoorTools.LoadOrCreateDoorPrefab();
            if (prefab != null)
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
                PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                visual.name = "Visual";
                Object.DestroyImmediate(visual.GetComponent<Door>());
                var box = visual.GetComponentInChildren<BoxCollider>();
                float w = box != null ? box.size.x : 1f, h = box != null ? box.size.y : 2f, d = box != null ? box.size.z : 0.1f;
                const float width = 2.2f, height = 3.6f;
                visual.transform.localScale = new Vector3(width / w, height / h, CharacterScale.Value);
                visual.transform.localPosition = new Vector3(-width / 2f, 0f, d / 2f * CharacterScale.Value + 0.02f);
                TestSceneBuilder.SetLayerRecursive(visual, GameLayers.Interactable);
            }
            root.AddComponent<ExitDoor>();
            NudgeClearOfWallProps(root.transform, log);
            EnsureExitLamp(root.transform, log);
            log.Add($"Front door (extraction) on the Foyer wall behind the start, at ({root.transform.position.x:0.0}, {root.transform.position.z:0.0}).");
        }

        /// <summary>
        /// Slides a door along its wall until no wall lamp / frame / prop overlaps its panel (a Foyer wall lamp hung on
        /// the first placement).
        /// </summary>
        static void NudgeClearOfWallProps(Transform door, List<string> log)
        {
            var visual = door.Find("Visual");
            if (visual == null) return;
            Vector3 along = door.right;
            for (int iter = 0; iter < 4; iter++)
            {
                Bounds db = MeshBounds(visual.gameObject);
                db.Expand(new Vector3(0.3f, 0f, 0.3f));
                var hit = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
                    .Where(r => !(r is ParticleSystemRenderer) && !r.transform.IsChildOf(door) && r.bounds.size.y < 3f
                                && r.bounds.max.y > 0.3f && r.bounds.Intersects(db) && r.bounds.size.magnitude < 3f)
                    .Select(r => r.bounds).FirstOrDefault();
                if (hit.size == Vector3.zero) return;
                float side = Vector3.Dot(hit.center - db.center, along);
                float halfDoor = Vector3.Dot(db.extents, new Vector3(Mathf.Abs(along.x), 0f, Mathf.Abs(along.z)));
                float halfProp = Vector3.Dot(hit.extents, new Vector3(Mathf.Abs(along.x), 0f, Mathf.Abs(along.z)));
                float move = halfDoor + halfProp - Mathf.Abs(side) + 0.05f;
                Undo.RecordObject(door, "Move front door");
                door.position -= along * Mathf.Sign(side == 0f ? 1f : side) * move;
                log.Add($"Front door slid {move:0.00} m along the wall, clear of a wall prop.");
            }
        }

        /// <summary>A small warm lamp over the front door so the way out can be found in the dark house.</summary>
        static void EnsureExitLamp(Transform door, List<string> log)
        {
            if (door.Find("Exit Lamp") != null) return;
            var lamp = new GameObject("Exit Lamp").AddComponent<Light>();
            Undo.RegisterCreatedObjectUndo(lamp.gameObject, "Exit lamp");
            lamp.transform.SetParent(door, false);
            lamp.transform.localPosition = new Vector3(0f, 3.9f, 0.5f);
            lamp.type = LightType.Point;
            lamp.color = new Color(1f, 0.75f, 0.45f);
            lamp.range = 4.5f;
            lamp.intensity = 1.6f;
            lamp.shadows = LightShadows.None;
            log.Add("Front door: exit lamp above it.");
        }

        /// <summary>The Truth ending's last act; dormant until the Book is unmade. Persistent, built once.</summary>
        internal static void EnsureCollapse(Transform story, List<string> log)
        {
            if (story.GetComponentInChildren<CollapsePhase>(true) != null) return;
            var go = new GameObject("Collapse Phase");
            Undo.RegisterCreatedObjectUndo(go, "Collapse");
            go.transform.SetParent(story, false);
            var c = go.AddComponent<CollapsePhase>();
            var door = story.Find("Front Door");
            c.exit = door;
            c.debrisMaterial = GetOrCreateLit("Assets/_Project/Art/Materials/Rubble.mat", new Color(0.32f, 0.28f, 0.25f), Color.black);
            log.Add("Collapse phase (Truth): 90 s to the front door, lights die toward the Foyer, debris, servants fade.");
        }

        const string k_SoundBankPath = "Assets/_Project/Data/SoundBank.asset";
        const string k_TutorialAudio = "Assets/_3DStealthGame/Audio/";
        const string k_UiAudio = "Assets/Alebardium/Bloodlines UI/Audio/";

        /// <summary>
        /// The sound bank (filled from the project's sound folders; slots already set are kept, missing sounds stay
        /// empty) and the persistent <c>_Ashcombe Story/Audio</c> object that wires it in at runtime.
        /// </summary>
        internal static void EnsureAudio(Transform story, List<string> log)
        {
            var bank = AssetDatabase.LoadAssetAtPath<SoundBank>(k_SoundBankPath);
            if (bank == null)
            {
                DoorTools.EnsureFolder("Assets/_Project/Data");
                bank = ScriptableObject.CreateInstance<SoundBank>();
                AssetDatabase.CreateAsset(bank, k_SoundBankPath);
                log.Add("Sound bank created: " + k_SoundBankPath);
            }

            var empty = new List<string>();
            var lengths = new List<string>();
            void Fill(ref AudioClip slot, string name, string path)
            {
                if (slot == null && path != null) slot = AssetDatabase.LoadAssetAtPath<AudioClip>(path) ?? Renamed(path);
                if (slot == null) empty.Add(name);
                else lengths.Add($"{name}={slot.length:0.0}s");
            }
            string T(string file) => k_TutorialAudio + file;
            Fill(ref bank.footsteps, "footsteps", T("footstep.MP3"));
            Fill(ref bank.flashlightClick, "flashlightClick", k_UiAudio + "Click Button SFX.wav");
            Fill(ref bank.keyPickup, "keyPickup", T("keys pickup.MP3"));
            Fill(ref bank.pagePickup, "pagePickup", T("paper flip.MP3"));
            Fill(ref bank.heal, "heal", T("jet heal me jet.MP3"));
            Fill(ref bank.ambience, "ambience", T("SFXHouseAmbience.wav"));
            Fill(ref bank.doorOpen, "doorOpen", T("door open.MP3"));
            Fill(ref bank.unlockKey, "unlockKey", T("door unlocked key.MP3"));
            Fill(ref bank.wardrobe, "wardrobe", T("hide.MP3"));
            Fill(ref bank.candleBurn, "candleBurn", T("SFXCandle.wav"));
            Fill(ref bank.lightHum, "lightHum", T("SFXBuzzingLight.wav"));
            Fill(ref bank.bottleShatter, "bottleShatter", T("bottle break.MP3"));
            Fill(ref bank.eyeHover, "eyeHover", T("SFXGhostMove.wav"));
            Fill(ref bank.eyeBurst, "eyeBurst", T("eye burst (splat).MP3"));
            Fill(ref bank.gargoyleScream, "gargoyleScream", T("Gargoyle scream.MP3"));
            Fill(ref bank.effigyIdle, "effigyIdle", T("zombie idle.MP3"));
            Fill(ref bank.effigySearch, "effigySearch", T("zombie search.MP3"));
            Fill(ref bank.effigyChase, "effigyChase", T("zombie chasing.MP3"));
            Fill(ref bank.effigyWake, "effigyWake", T("zombies awake (stone break).MP3"));
            Fill(ref bank.jumpscare, "jumpscare", "Assets/_Project/Audio/JumpscareSting.wav"); // generated placeholder sting
            Fill(ref bank.musicBoxTune, "musicBoxTune", T("music box.MP3"));
            Fill(ref bank.gong, "gong", T("Gong.MP3"));
            Fill(ref bank.wrongCode, "wrongCode", T("password error.MP3"));
            Fill(ref bank.codeAccepted, "codeAccepted", T("door unlocked with pass.MP3"));
            Fill(ref bank.collapseRumble, "collapseRumble", T("collapseRumble.MP3"));
            Fill(ref bank.bodyFall, "bodyFall", "Assets/_Project/Audio/BodyFallThud.wav");
            Fill(ref bank.sigilPress, "sigilPress", "Assets/_Project/Audio/SigilPress.wav");
            Fill(ref bank.sigilSolved, "sigilSolved", "Assets/_Project/Audio/SigilSolved.wav");
            Fill(ref bank.introSting, "introSting", "Assets/_Project/Audio/IntroSting.wav");
            Fill(ref bank.frontDoorClose, "frontDoorClose", "Assets/_Project/Audio/FrontDoorClose.wav");
            Fill(ref bank.dialogueCue, "dialogueCue", "Assets/_Project/Audio/DialogueCue.wav");
            Fill(ref bank.dialogueTick, "dialogueTick", "Assets/_Project/Audio/DialogueTick.wav");
            Fill(ref bank.dialogueEleanorTick, "dialogueEleanorTick", "Assets/_Project/Audio/DialogueEleanorTick.wav");
            Fill(ref bank.gameOver, "gameOver", T("SFXLose.wav"));
            Fill(ref bank.endingGood, "endingGood", T("SFXWin.wav"));
            Fill(ref bank.endingBad, "endingBad", T("SFXLose.wav"));
            Fill(ref bank.music, "music", T("Mind's Eye Full.wav"));
            Fill(ref bank.uiClick, "uiClick", k_UiAudio + "Click Button SFX.wav");
            Fill(ref bank.uiHover, "uiHover", k_UiAudio + "Hover Button SFX.wav");
            EditorUtility.SetDirty(bank);
            AssetDatabase.SaveAssets();
            log.Add("Sound bank: empty slots (silent until filled): " + (empty.Count == 0 ? "none" : string.Join(", ", empty)));
            log.Add("Clips: " + string.Join(", ", lengths));

            var audio = story.GetComponentInChildren<GameAudio>(true);
            if (audio == null)
            {
                var go = new GameObject("Audio");
                Undo.RegisterCreatedObjectUndo(go, "Audio");
                go.transform.SetParent(story, false);
                audio = go.AddComponent<GameAudio>();
                log.Add("Audio: _Ashcombe Story/Audio wires the sound bank in at runtime.");
            }
            if (audio.bank != bank)
            {
                audio.bank = bank;
                EditorUtility.SetDirty(audio);
            }
        }

        /// <summary>The team re-imports clips under new names ("collapseRumble(1).MP3"): same folder, same start.</summary>
        static AudioClip Renamed(string path)
        {
            string dir = System.IO.Path.GetDirectoryName(path).Replace(System.IO.Path.DirectorySeparatorChar, '/');
            string stem = System.IO.Path.GetFileNameWithoutExtension(path);
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { dir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(p).StartsWith(stem)) return AssetDatabase.LoadAssetAtPath<AudioClip>(p);
            }
            return null;
        }

        /// <summary>Batch: sound bank + audio object only (keeps the owner's edits).</summary>
        public static void AddAudioBatch()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            var log = new List<string>();
            EnsureAudio(StoryRoot(scene), log);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log("[Ashcombe] Audio batch:" + System.Environment.NewLine + "  " + string.Join(System.Environment.NewLine + "  ", log));
        }

        /// <summary>Batch: front door, collapse phase and the ending screen only (keeps the owner's edits).</summary>
        public static void AddEndingsBatch()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            Physics.SyncTransforms();
            var log = new List<string>();
            var story = StoryRoot(scene);
            var player = Object.FindAnyObjectByType<Ashcombe.Player.PlayerController>();
            EnsureFrontDoor(scene, story, player != null ? player.gameObject : null, log);
            EnsureCollapse(story, log);
            foreach (var hud in Object.FindObjectsByType<Ashcombe.UI.GameHUD>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (hud.GetComponent<Ashcombe.UI.EndingScreen>() == null)
                {
                    hud.gameObject.AddComponent<Ashcombe.UI.EndingScreen>();
                    log.Add("HUD: ending screen added.");
                }
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log("[Ashcombe] Endings batch:" + System.Environment.NewLine + "  " + string.Join(System.Environment.NewLine + "  ", log));
        }

        /// <summary>The loose placeholder key the setup used to put on the stove: gone once the music box holds it.</summary>
        internal static void RemoveLooseKeys(Scene scene, List<string> log)
        {
            foreach (var k in Object.FindObjectsByType<KeyItem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (k.gameObject.scene != scene || k.GetComponentInParent<Ashcombe.Puzzles.MusicBox>(true) != null) continue;
                if (!KeyComesFromMusicBox(k.keyId)) continue;
                log.Add($"Removed the loose '{k.name}' (the music box holds that key now).");
                Undo.DestroyObjectImmediate(k.gameObject);
            }
        }

        /// <summary>
        /// Batch: add the music box and drop the loose key only, without re-running the whole setup (keeps the
        /// owner's saved scene edits as they are).
        /// </summary>
        public static void AddMusicBoxBatch()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            Physics.SyncTransforms();
            var log = new List<string>();
            var story = StoryRoot(scene);
            if (System.Environment.GetCommandLineArgs().Contains("-rebuildMusicBox"))
            {
                var old = story.Find("Music Box");
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }
            EnsureMusicBox(scene, story, log);
            RemoveLooseKeys(scene, log);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log("[Ashcombe] Music box batch:\n  " + string.Join("\n  ", log));
        }

        internal static GameObject Cube(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat)
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            c.name = name;
            Object.DestroyImmediate(c.GetComponent<Collider>());
            c.transform.SetParent(parent, false);
            c.transform.localPosition = localPos;
            c.transform.localScale = size;
            c.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return c;
        }

        internal static Transform Cylinder(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat)
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            c.name = name;
            Object.DestroyImmediate(c.GetComponent<Collider>());
            c.transform.SetParent(parent, false);
            c.transform.localPosition = localPos;
            c.transform.localScale = size;
            c.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return c.transform;
        }

        // ---------- Eleanor ----------

        /// <summary>Eleanor walks only the bedroom + bath until the bedroom door is unlocked, then her full route.</summary>
        internal static void ConfineEleanor(Scene scene, GameObject enemies, Door gate, System.Func<Vector3, (bool ok, Vector3 p)> snap,
            List<string> log)
        {
            var eleanor = enemies.GetComponentsInChildren<GhostBrain>(true).FirstOrDefault(g => g.name == k_Eleanor);
            var bedroom = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Room_Bedroom");
            var bath = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Room_Bathroom");
            if (eleanor == null || bedroom == null || bath == null || gate == null)
            {
                log.Add("!! Eleanor confinement skipped (ghost, rooms or bedroom door missing).");
                return;
            }

            Bounds area = MeshBounds(bedroom);
            area.Encapsulate(MeshBounds(bath));
            area.Expand(new Vector3(-1f, 0f, -1f));
            // Room bounds spill past the doorway (the corridor posts belong to the bedroom prefab): cut at the door.
            Vector3 dp = gate.GetComponentInChildren<Collider>().bounds.center, rc = MeshBounds(bedroom).center;
            Vector3 n = gate.transform.forward;
            Vector3 mn = area.min, mx = area.max;
            if (Mathf.Abs(n.x) > Mathf.Abs(n.z))
            {
                if (rc.x < dp.x) mx.x = Mathf.Min(mx.x, dp.x - 0.4f); else mn.x = Mathf.Max(mn.x, dp.x + 0.4f);
            }
            else
            {
                if (rc.z < dp.z) mx.z = Mathf.Min(mx.z, dp.z - 0.4f); else mn.z = Mathf.Max(mn.z, dp.z + 0.4f);
            }
            area.SetMinMax(mn, mx);

            var routes = enemies.transform.Find("Patrol Routes") ?? enemies.transform;
            string openName = $"Route ({k_Eleanor})", confinedName = $"Route ({k_Eleanor}) Confined";
            var openRoute = routes.GetComponentsInChildren<PatrolRoute>(true).FirstOrDefault(r => r.name == openName);
            var confined = routes.GetComponentsInChildren<PatrolRoute>(true).FirstOrDefault(r => r.name == confinedName);

            if (confined == null)
            {
                var pts = new List<(Vector3, float, string)>();
                var bathC = snap(MeshBounds(bath).center);
                if (bathC.ok) pts.Add((bathC.p, 5f, "Bath"));
                var bed = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                    .FirstOrDefault(t => t.name == "Bed" && area.Contains(new Vector3(t.position.x, area.center.y, t.position.z)));
                if (bed != null) { var s = snap(MeshBounds(bed.gameObject).center); if (s.ok) pts.Add((s.p, 4f, "Bed")); }
                var bc = snap(MeshBounds(bedroom).center);
                if (bc.ok) pts.Add((bc.p, 2f, "Bedroom"));
                if (pts.Count < 2) { log.Add("!! Eleanor: not enough walkable spots inside the bedroom/bath."); return; }

                confined = TestAISceneBuilder.Route(confinedName, PatrolRoute.Mode.Loop, pts.Select(x => x.Item1).ToArray());
                confined.transform.SetParent(routes, true);
                Undo.RegisterCreatedObjectUndo(confined.gameObject, "Confined route");
                for (int i = 0; i < pts.Count; i++)
                {
                    var wp = confined.transform.GetChild(i);
                    wp.name = $"WP_{i} {pts[i].Item3}";
                    wp.gameObject.AddComponent<PatrolPoint>().wait = pts[i].Item2;
                }
            }

            var cp = eleanor.GetComponent<ConfinedPatrol>();
            if (cp == null) cp = Undo.AddComponent<ConfinedPatrol>(eleanor.gameObject);
            Undo.RecordObject(cp, "Confine Eleanor");
            Undo.RecordObject(eleanor, "Confine Eleanor");
            cp.gate = gate;
            cp.openRoute = openRoute;
            cp.area = area;
            eleanor.route = confined;
            if (!area.Contains(new Vector3(eleanor.transform.position.x, area.center.y, eleanor.transform.position.z)))
            {
                Undo.RecordObject(eleanor.transform, "Move Eleanor");
                eleanor.transform.position = confined.GetPosition(0);
            }
            log.Add($"{k_Eleanor} stays in the bedroom + bath until '{gate.name}' is unlocked, then walks '{openName}'.");
        }

        // ---------- Zombie material ----------

        /// <summary>The zombie pack ships Built-in Standard materials (blank in URP): swap in a URP Lit copy.</summary>
        internal static void FixZombieMaterials(IEnumerable<GameObject> zombies, List<string> log)
        {
            var urp = GetOrCreateZombieUrp();
            if (urp == null) return;
            int n = 0;
            foreach (var z in zombies)
            foreach (var r in z.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null && mats[i].name == "Zombie" && mats[i] != urp) { mats[i] = urp; changed = true; }
                if (!changed) continue;
                Undo.RecordObject(r, "URP zombie material");
                r.sharedMaterials = mats;
                n++;
            }
            if (n > 0) log.Add($"Zombies: {n} renderer(s) switched to the URP material (textures showing).");
        }

        static Material GetOrCreateZombieUrp()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(k_ZombieUrpMat);
            if (existing != null) return existing;
            var src = AssetDatabase.LoadAssetAtPath<Material>(k_ZombieMat);
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (src == null || shader == null) return null;

            var m = new Material(shader) { name = "Zombie_URP" };
            m.SetTexture("_BaseMap", src.GetTexture("_MainTex"));
            m.SetColor("_BaseColor", Color.white);
            if (src.GetTexture("_BumpMap") != null) { m.SetTexture("_BumpMap", src.GetTexture("_BumpMap")); m.EnableKeyword("_NORMALMAP"); }
            if (src.GetTexture("_MetallicGlossMap") != null) { m.SetTexture("_MetallicGlossMap", src.GetTexture("_MetallicGlossMap")); m.EnableKeyword("_METALLICSPECGLOSSMAP"); }
            if (src.GetTexture("_OcclusionMap") != null) { m.SetTexture("_OcclusionMap", src.GetTexture("_OcclusionMap")); m.EnableKeyword("_OCCLUSIONMAP"); }
            if (src.GetTexture("_EmissionMap") != null)
            {
                m.SetTexture("_EmissionMap", src.GetTexture("_EmissionMap"));
                m.SetColor("_EmissionColor", src.HasProperty("_EmissionColor") ? src.GetColor("_EmissionColor") : Color.white);
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            DoorTools.EnsureFolder("Assets/_Project/Art/Materials");
            AssetDatabase.CreateAsset(m, k_ZombieUrpMat);
            return m;
        }
    }
}
