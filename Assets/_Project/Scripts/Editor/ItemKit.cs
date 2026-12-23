using System.Collections.Generic;
using System.Linq;
using Ashcombe.Core;
using Ashcombe.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ashcombe.Editor
{
    /// <summary>
    /// Owner, 2026-10-26: the flashlight on the Foyer mantel beside the two candles, a battery in the sideboard's middle
    /// drawer beside the storage key and one in Eleanor's bedroom, Eleanor's card in the bathroom; HUD icons; no more
    /// glints on the pages (the flashlight finds them). Built once each, hand moves kept.
    /// Batch: -executeMethod Ashcombe.Editor.ItemKit.Batch (no -nographics: it renders icons).
    /// </summary>
    public static class ItemKit
    {
        const string k_Scene = "Assets/_3DStealthGame/Scenes/Ashcombe.unity";
        const string k_FlashlightModel = "Assets/Flashlight/Model/Flashlight.prefab";
        const string k_Cookie = "Assets/Flashlight/Textures/Flashlight_Cookie.png";
        const string k_BatteryModel = "Assets/HorrorPuzzleItems/Battery/Prefabs/BatteryAA.prefab";
        const string k_BatteryIcon = "Assets/HorrorPuzzleItems/Battery/Icons/Icon_Battery_AA.png";
        const string k_CardModel = "Assets/HorrorPuzzleItems/Card/Prefabs/Card_Security.prefab";
        const string k_CardIcon = "Assets/HorrorPuzzleItems/Card/Icons/Icon_Card_Security.png";
        const string k_BottleModel = "Assets/_3DStealthGame/Prefabs/Environment/Decorations/Kitchen/Bottle.prefab";
        const string k_ResourcesIcons = "Assets/_Project/Resources/Icons";

        static int Solid => ~(GameLayers.PlayerMask | GameLayers.EnemyMask | GameLayers.InteractableMask | (1 << 2));

        public static void Batch()
        {
            var scene = EditorSceneManager.OpenScene(k_Scene);
            var log = new List<string>();
            Run(scene, log);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Ashcombe] Item kit:\n  " + string.Join("\n  ", log));
        }

        internal static void Run(Scene scene, List<string> log)
        {
            Physics.SyncTransforms();
            RemovePageGlints(scene, log);
            var story = SetupFixes.StoryRoot(scene);
            EnsureFlashlight(scene, story, log);
            FixFlashlightFacing(scene, log);
            EnsureBatteries(scene, story, log);
            EnsureCard(scene, story, log);
            StoryAdditions.FitDrawerContents(scene, log);
            var bottle = StoryAdditions.RenderIcon(k_BottleModel, "Bottle", k_ResourcesIcons);
            log.Add(bottle != null ? "Icons: bottle (Resources/Icons/Bottle)." : "!! Bottle icon not rendered.");
        }

        static void RemovePageGlints(Scene scene, List<string> log)
        {
            int n = 0;
            foreach (var p in Object.FindObjectsByType<JournalPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (p.gameObject.scene != scene) continue;
                foreach (var l in p.GetComponentsInChildren<Light>(true).ToList())
                {
                    Undo.DestroyObjectImmediate(l.gameObject);
                    n++;
                }
            }
            if (n > 0) log.Add($"Pages: {n} glint light(s) removed (the flashlight finds them now).");
        }

        // ---------- Flashlight ----------

        static void EnsureFlashlight(Scene scene, Transform story, List<string> log)
        {
            if (Object.FindObjectsByType<FlashlightPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(f => f.gameObject.scene == scene)) return;
            // The two candles on the Foyer mantel.
            var fireplace = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Room_Start Props")?.GetComponentsInChildren<Transform>()
                .FirstOrDefault(t => t.name.StartsWith("Fireplace"));
            if (fireplace == null) { log.Add("!! Flashlight: no Fireplace in Room_Start Props."); return; }
            Bounds fb = SetupFixes.MeshBounds(fireplace.gameObject);
            var candles = Object.FindObjectsByType<CandleLight>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(c => c.transform.position.x > fb.min.x - 0.3f && c.transform.position.x < fb.max.x + 0.3f &&
                            c.transform.position.z > fb.min.z - 0.3f && c.transform.position.z < fb.max.z + 0.3f)
                .Select(c => c.transform.position).ToList();
            Vector3 along = fb.size.x >= fb.size.z ? Vector3.right : Vector3.forward;
            Vector3 pos;
            if (candles.Count >= 2)
            {
                along = (candles[1] - candles[0]);
                along.y = 0f;
                along.Normalize();
                // Beside the two candles, past the one nearer the mantel's middle (more room on that side).
                var ends = candles.OrderBy(c => Vector3.Dot(c - fb.center, along)).ToList();
                Vector3 a = ends.First(), b = ends.Last();
                pos = Vector3.Distance(a, fb.center) >= Vector3.Distance(b, fb.center) ? b + along * 0.55f : a - along * 0.55f;
            }
            else pos = new Vector3(fb.center.x, fb.max.y, fb.center.z);
            pos.x = Mathf.Clamp(pos.x, fb.min.x + 0.2f, fb.max.x - 0.2f);
            pos.z = Mathf.Clamp(pos.z, fb.min.z + 0.2f, fb.max.z - 0.2f);
            if (Physics.Raycast(new Vector3(pos.x, fb.max.y + 1f, pos.z), Vector3.down, out var hit, 3f, Solid, QueryTriggerInteraction.Ignore))
                pos = hit.point;
            else pos.y = candles.Count > 0 ? candles.Min(c => c.y) - 0.05f : fb.max.y;

            var go = Pickup(story, "Flashlight", pos, Quaternion.LookRotation(along, Vector3.up), k_FlashlightModel, 0.42f, true, out var model);
            var pickup = go.AddComponent<FlashlightPickup>();
            pickup.model = model;
            pickup.cookie = AssetDatabase.LoadAssetAtPath<Texture>(k_Cookie);
            pickup.icon = StoryAdditions.RenderIcon(k_FlashlightModel, "Flashlight");
            log.Add($"Flashlight: on the Foyer mantel at ({pos.x:0.0}, {pos.y:0.00}, {pos.z:0.0}), 80%.");
        }

        // ---------- Batteries ----------

        static void EnsureBatteries(Scene scene, Transform story, List<string> log)
        {
            var existing = Object.FindObjectsByType<BatteryItem>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(b => b.gameObject.scene == scene).ToList();
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(k_BatteryIcon);

            // 1. The sideboard's middle drawer, beside the storage key (owner: "rak kedua sebelah kunci").
            if (!existing.Any(b => b.batteryId == "Battery1"))
            {
                var key = Object.FindObjectsByType<KeyItem>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(k => k.keyId == StoryAdditions.StorageKey);
                var drawer = key != null ? key.GetComponentInParent<Drawer>(true) : null;
                if (drawer != null)
                {
                    var frame = drawer.transform.parent;
                    Vector3 across = frame.right;
                    Undo.RecordObject(key.transform, "Key beside the battery");
                    key.transform.position -= across * 0.12f;
                    var go = Pickup(drawer.transform, "Battery (sideboard)", key.transform.position + across * 0.26f,
                        frame.rotation * Quaternion.Euler(0f, 90f, 90f), k_BatteryModel, 0.13f, false, out _);
                    var b = go.AddComponent<BatteryItem>();
                    b.batteryId = "Battery1";
                    b.icon = icon;
                    log.Add("Battery 1: sideboard middle drawer, beside the storage key.");
                }
                else log.Add("!! Battery 1: no sideboard drawer with the storage key.");
            }

            // 2. Eleanor's bedroom: on the bedside table without Note 4.
            if (!existing.Any(b => b.batteryId == "Battery2"))
            {
                var (ok, pos, rot) = SetupFixes.TopOf(scene, "Room_Bedroom Props", "Bedside_Table (1)", 0f);
                if (ok)
                {
                    pos = Surface(pos);
                    var go = Pickup(story, "Battery (bedroom)", pos, rot * Quaternion.Euler(0f, 25f, 90f), k_BatteryModel, 0.13f, true, out _);
                    var b = go.AddComponent<BatteryItem>();
                    b.batteryId = "Battery2";
                    b.icon = icon;
                    log.Add($"Battery 2: Eleanor's bedroom, Bedside_Table (1) at ({pos.x:0.0}, {pos.y:0.00}, {pos.z:0.0}).");
                }
                else log.Add("!! Battery 2: Bedside_Table (1) not found in Room_Bedroom Props.");
            }
        }

        // ---------- Eleanor's card ----------

        static void EnsureCard(Scene scene, Transform story, List<string> log)
        {
            if (Object.FindObjectsByType<LoreItem>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(l => l.gameObject.scene == scene)) return;
            var (ok, pos, rot) = SetupFixes.TopOf(scene, "Room_Bathroom Props", "Sink", 0f);
            if (!ok) { log.Add("!! Card: no Sink in Room_Bathroom Props."); return; }
            pos = Surface(pos);
            var go = Pickup(story, "Eleanor's Card", pos, rot * Quaternion.Euler(90f, 20f, 0f), k_CardModel, 0.17f, true, out _);
            var card = go.AddComponent<LoreItem>();
            card.icon = AssetDatabase.LoadAssetAtPath<Texture2D>(k_CardIcon);
            log.Add($"Eleanor's card: bathroom sink at ({pos.x:0.0}, {pos.y:0.00}, {pos.z:0.0}).");
        }

        // ---------- Helpers ----------

        /// <summary>The top surface right under a point (a sink's rim, a table top).</summary>
        static Vector3 Surface(Vector3 p)
        {
            Physics.SyncTransforms();
            return Physics.Raycast(p + Vector3.up * 0.6f, Vector3.down, out var hit, 2f, Solid, QueryTriggerInteraction.Ignore) ? hit.point : p;
        }

        /// <summary>
        /// A pickup: root at <paramref name="pos"/> (bottom on the surface), a "Model" child (the store model, URP
        /// materials, no colliders, <paramref name="length"/> m long; for the flashlight its lens turned to local +Z),
        /// and an interact trigger round it.
        /// </summary>
        static GameObject Pickup(Transform parent, string name, Vector3 pos, Quaternion rot, string modelPath, float length, bool lensForward,
            out Transform model)
        {
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, name);
            go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(pos, rot);

            var holder = new GameObject("Model").transform;
            holder.SetParent(go.transform, false);
            model = holder;
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (asset != null)
            {
                var mi = (GameObject)PrefabUtility.InstantiatePrefab(asset, holder);
                mi.transform.localPosition = Vector3.zero;
                foreach (var c in mi.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                foreach (var l in mi.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l.gameObject);
                UrpMaterials.ConvertRenderers(mi);
                foreach (var t in mi.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);

                if (lensForward && modelPath == k_FlashlightModel)
                {
                    Bounds all = SetupFixes.MeshBounds(mi);
                    Vector3 lensDir = LensDirection(mi, all);
                    mi.transform.rotation = Quaternion.FromToRotation(lensDir, holder.forward) * mi.transform.rotation;
                }

                Bounds b = SetupFixes.MeshBounds(mi);
                float size = Mathf.Max(b.size.x, b.size.y, b.size.z);
                if (size > 0.001f) mi.transform.localScale *= length / size;
                b = SetupFixes.MeshBounds(mi);
                mi.transform.position += new Vector3(pos.x - b.center.x, pos.y - b.min.y + 0.005f, pos.z - b.center.z);
            }

            var zone = new GameObject("InteractZone") { layer = GameLayers.Interactable };
            zone.transform.SetParent(go.transform, false);
            var col = zone.AddComponent<BoxCollider>();
            col.isTrigger = true;
            Bounds mb = SetupFixes.MeshBounds(holder.gameObject);
            col.center = zone.transform.InverseTransformPoint(mb.center);
            Vector3 s = zone.transform.InverseTransformVector(mb.size);
            col.size = new Vector3(Mathf.Max(0.3f, Mathf.Abs(s.x) + 0.15f), Mathf.Max(0.25f, Mathf.Abs(s.y) + 0.15f), Mathf.Max(0.3f, Mathf.Abs(s.z) + 0.15f));
            return go;
        }

        /// <summary>
        /// World direction from the flashlight's middle to its lens end, along its long axis. The model is one mesh with
        /// several materials, so the lens is found by its sub-mesh (Lens / Reflector / Bulb material), not by renderer.
        /// </summary>
        static Vector3 LensDirection(GameObject mi, Bounds all)
        {
            Vector3 axis = LongestAxis(all.size);
            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (var r in mi.GetComponentsInChildren<MeshRenderer>())
            {
                var mesh = r.GetComponent<MeshFilter>() != null ? r.GetComponent<MeshFilter>().sharedMesh : null;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null || !(mats[i].name.Contains("Lens") || mats[i].name.Contains("Reflector") || mats[i].name.Contains("Bulb"))) continue;
                    Vector3 c = mesh != null && i < mesh.subMeshCount ? r.transform.TransformPoint(mesh.GetSubMesh(i).bounds.center) : r.bounds.center;
                    sum += c;
                    n++;
                }
            }
            if (n == 0) return axis;
            Vector3 lensDir = Vector3.Project(sum / n - all.center, axis);
            return lensDir.sqrMagnitude > 1e-6f ? lensDir.normalized : axis;
        }

        /// <summary>Turns the flashlight model round if its lens does not face the pickup's +Z (the hand's forward).</summary>
        internal static void FixFlashlightFacing(Scene scene, List<string> log)
        {
            foreach (var f in Object.FindObjectsByType<FlashlightPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (f.gameObject.scene != scene || f.model == null || f.model.childCount == 0) continue;
                var mi = f.model.GetChild(0).gameObject;
                Bounds all = SetupFixes.MeshBounds(mi);
                Vector3 lensDir = LensDirection(mi, all);
                float dot = Vector3.Dot(lensDir, f.model.forward);
                if (dot > 0.9f) continue;
                Undo.RecordObject(mi.transform, "Flashlight facing");
                mi.transform.rotation = Quaternion.FromToRotation(lensDir, f.model.forward) * mi.transform.rotation;
                Bounds b = SetupFixes.MeshBounds(mi);
                mi.transform.position += all.center - b.center;
                log.Add($"Flashlight: model turned so the lens faces forward (was {Mathf.Acos(Mathf.Clamp(dot, -1f, 1f)) * Mathf.Rad2Deg:0}° off).");
            }
        }

        public static void FixFlashlightBatch()
        {
            var scene = EditorSceneManager.OpenScene(k_Scene);
            var log = new List<string>();
            FixFlashlightFacing(scene, log);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Ashcombe] Flashlight facing:\n  " + string.Join("\n  ", log.DefaultIfEmpty("already faces forward")));
        }

        static Vector3 LongestAxis(Vector3 size) =>
            size.x >= size.y && size.x >= size.z ? Vector3.right : size.y >= size.z ? Vector3.up : Vector3.forward;
    }
}
