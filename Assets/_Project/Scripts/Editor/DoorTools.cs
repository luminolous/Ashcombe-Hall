using System.Collections.Generic;
using Ashcombe.Core;
using Ashcombe.World;
using UnityEditor;
using UnityEngine;

namespace Ashcombe.Editor
{
    /// <summary>
    /// Turns the tutorial's decorative doors (single-sided, top-down only) into working first-person
    /// doors: double-sided material, hinge at one edge, collider on the Interactable layer, <see cref="Door"/>.
    /// Replacements keep the original's position and size; originals are only deactivated (Undo-able).
    /// </summary>
    public static class DoorTools
    {
        const string k_TutorialDoorPrefab = "Assets/_3DStealthGame/Prefabs/Environment/Decorations/Corridors/Door.prefab";
        const string k_TutorialDoorMesh = "Assets/_3DStealthGame/Art/Models/Corridor/Door.FBX";
        const string k_SourceMaterial = "Assets/_3DStealthGame/Art/Materials/Corridor/Door_Post.mat";
        const string k_MaterialPath = "Assets/_Project/Art/Materials/Door_DoubleSided.mat";
        const string k_PrefabPath = "Assets/_Project/Prefabs/Door.prefab";

        // ---------- Prefab ----------

        [MenuItem("Ashcombe/Doors/Create Door Prefab")]
        public static GameObject CreateDoorPrefab()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(k_TutorialDoorPrefab);
            if (source == null)
            {
                Debug.LogError($"[Ashcombe] Missing {k_TutorialDoorPrefab}");
                return null;
            }

            Material mat = GetOrCreateDoubleSidedMaterial();

            var root = new GameObject("Door");
            try
            {
                var hinge = new GameObject("Hinge").transform;
                hinge.SetParent(root.transform, false);

                var model = (GameObject)PrefabUtility.InstantiatePrefab(source, hinge);
                PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                model.name = "Model";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;

                // Lay the panel's width along local +X.
                Bounds b = LocalBounds(model, root.transform);
                if (b.size.z > b.size.x)
                {
                    model.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                    b = LocalBounds(model, root.transform);
                }

                // Hinge edge at x = 0, bottom on the floor, centred in depth.
                model.transform.localPosition -= new Vector3(b.min.x, b.min.y, b.center.z);
                b = LocalBounds(model, root.transform);

                foreach (var r in model.GetComponentsInChildren<Renderer>())
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                    r.sharedMaterials = mats;
                }

                var col = new GameObject("Collider");
                col.transform.SetParent(hinge, false);
                var box = col.AddComponent<BoxCollider>();
                box.center = b.center;
                box.size = new Vector3(b.size.x, b.size.y, Mathf.Max(b.size.z, 0.08f));

                TestSceneBuilder.SetLayerRecursive(root, GameLayers.Interactable);

                var door = root.AddComponent<Door>();
                door.hinge = hinge;

                EnsureFolder("Assets/_Project/Prefabs");
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, k_PrefabPath);
                Debug.Log($"[Ashcombe] Door prefab saved to {k_PrefabPath} (width {b.size.x:0.00} m, height {b.size.y:0.00} m).");
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static Material GetOrCreateDoubleSidedMaterial()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(k_MaterialPath);
            if (existing != null) return existing;

            var src = AssetDatabase.LoadAssetAtPath<Material>(k_SourceMaterial);
            var mat = src != null ? new Material(src) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.name = "Door_DoubleSided";
            mat.SetFloat("_Cull", 0f); // URP Lit: Render Face = Both
            mat.doubleSidedGI = true;

            EnsureFolder("Assets/_Project/Art/Materials");
            AssetDatabase.CreateAsset(mat, k_MaterialPath);
            return mat;
        }

        internal static GameObject LoadOrCreateDoorPrefab()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_PrefabPath);
            return prefab != null ? prefab : CreateDoorPrefab();
        }

        // ---------- Replace ----------

        [MenuItem("Ashcombe/Doors/Replace Selected Doors")]
        static void ReplaceSelected()
        {
            ReplaceAll(new List<GameObject>(Selection.gameObjects));
        }

        [MenuItem("Ashcombe/Doors/Replace Selected Doors", true)]
        static bool ReplaceSelectedValidate() => Selection.gameObjects.Length > 0;

        [MenuItem("Ashcombe/Doors/Replace All Tutorial Doors In Scene")]
        static void ReplaceAllInScene()
        {
            string meshPath = k_TutorialDoorMesh;
            var targets = new List<GameObject>();
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (mf.sharedMesh == null) continue;
                if (AssetDatabase.GetAssetPath(mf.sharedMesh) != meshPath) continue;
                if (mf.GetComponentInParent<Door>() != null) continue; // already a working door
                if (mf.GetComponentInParent<TransitionDoor>() != null) continue; // Ritual Wing doors
                targets.Add(mf.gameObject);
            }

            if (targets.Count == 0)
            {
                Debug.Log("[Ashcombe] No tutorial doors found in the open scene.");
                return;
            }

            if (!EditorUtility.DisplayDialog("Replace doors",
                    $"Replace {targets.Count} tutorial door(s) in the open scene with working doors?\n\n" +
                    "Originals are deactivated, not deleted. Undo (Ctrl+Z) reverts everything.",
                    "Replace", "Cancel"))
                return;

            ReplaceAll(targets);
        }

        /// <summary>
        /// Batch use after <see cref="RoomPropRescaler"/>: drops the old working doors and rebuilds them from the
        /// tutorial doors inside the "&lt;Room&gt; Props" containers (re-activated first), at their new size/place.
        /// Tutorial doors elsewhere (e.g. loose at scene root) are left alone and reported.
        /// </summary>
        internal static void RebuildDoorsFromPropContainers(UnityEngine.SceneManagement.Scene scene, List<string> log)
        {
            foreach (var go in scene.GetRootGameObjects())
                if (go.name == "Doors (Functional)") Undo.DestroyObjectImmediate(go);

            var prefab = LoadOrCreateDoorPrefab();
            int built = 0, loose = 0;
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mf.gameObject.scene != scene || mf.sharedMesh == null) continue;
                if (AssetDatabase.GetAssetPath(mf.sharedMesh) != k_TutorialDoorMesh) continue;
                if (mf.GetComponentInParent<Door>(true) != null || mf.GetComponentInParent<TransitionDoor>(true) != null) continue;

                if (!mf.transform.root.name.EndsWith(" Props"))
                {
                    loose++;
                    continue;
                }

                Undo.RecordObject(mf.gameObject, "Reactivate tutorial door");
                mf.gameObject.SetActive(true);
                if (ReplaceOne(mf.gameObject, prefab) != null) built++;
            }
            log.Add($"Doors: {built} working door(s) rebuilt in the resized rooms" +
                    (loose > 0 ? $"; {loose} tutorial door(s) outside rooms left untouched." : "."));
        }

        static void ReplaceAll(List<GameObject> originals)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_PrefabPath);
            if (prefab == null) prefab = CreateDoorPrefab();
            if (prefab == null) return;

            Undo.SetCurrentGroupName("Replace doors");
            int group = Undo.GetCurrentGroup();
            var created = new List<Object>();

            foreach (var original in originals)
            {
                if (original == null || original.GetComponentInParent<Door>() != null) continue;
                var door = ReplaceOne(original, prefab);
                if (door != null) created.Add(door);
            }

            Undo.CollapseUndoOperations(group);
            if (created.Count > 0) Selection.objects = created.ToArray();
            Debug.Log($"[Ashcombe] Replaced {created.Count} door(s). Check each opens through its doorway.");
        }

        /// <summary>
        /// Setup step: rebuild a working door for every tutorial door in the main map (wherever the team moved it).
        /// Originals are deactivated and recorded so the next setup run can bring them back first.
        /// </summary>
        internal static int RebuildDoors(UnityEngine.SceneManagement.Scene scene, Transform parent,
            List<GameObject> deactivated, System.Func<Transform, bool> isExcluded)
        {
            foreach (var go in scene.GetRootGameObjects())
                if (go.name == "Doors (Functional)") Undo.DestroyObjectImmediate(go); // legacy root from older runs

            var prefab = LoadOrCreateDoorPrefab();
            int built = 0;
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mf.gameObject.scene != scene || mf.sharedMesh == null || isExcluded(mf.transform)) continue;
                if (AssetDatabase.GetAssetPath(mf.sharedMesh) != k_TutorialDoorMesh) continue;
                if (mf.GetComponentInParent<Door>(true) != null || mf.GetComponentInParent<TransitionDoor>(true) != null) continue;

                if (!mf.gameObject.activeInHierarchy)
                {
                    // Deactivated by an older run: bring it back. Hidden by its parent: the team hid it, skip.
                    bool parentActive = mf.transform.parent == null || mf.transform.parent.gameObject.activeInHierarchy;
                    if (mf.gameObject.activeSelf || !parentActive) continue;
                    Undo.RecordObject(mf.gameObject, "Reactivate tutorial door");
                    mf.gameObject.SetActive(true);
                }

                if (ReplaceOne(mf.gameObject, prefab, parent) == null) continue;
                deactivated.Add(mf.gameObject);
                built++;
            }
            return built;
        }

        static GameObject ReplaceOne(GameObject original, GameObject prefab, Transform parentOverride = null)
        {
            var renderers = original.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                Debug.LogWarning($"[Ashcombe] {original.name} has no renderer, skipped.", original);
                return null;
            }

            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);

            // Width runs along whichever horizontal world axis is longer.
            bool alongX = b.size.x >= b.size.z;
            float width = alongX ? b.size.x : b.size.z;
            Quaternion rot = Quaternion.Euler(0f, alongX ? 0f : 90f, 0f);
            Vector3 right = rot * Vector3.right;
            Vector3 hingePos = new Vector3(b.center.x, b.min.y, b.center.z) - right * (width / 2f);

            var parent = parentOverride != null ? parentOverride : GetDoorsRoot(original.scene);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            Undo.RegisterCreatedObjectUndo(inst, "Create door");
            inst.name = $"Door ({original.name})";
            inst.transform.SetPositionAndRotation(hingePos, rot);

            // Fit to the original's size by scaling the hinge (its own scale doesn't shear on rotation).
            var door = inst.GetComponent<Door>();
            var box = inst.GetComponentInChildren<BoxCollider>();
            if (door != null && door.hinge != null && box != null)
            {
                float sx = width / Mathf.Max(0.01f, box.size.x);
                float sy = b.size.y / Mathf.Max(0.01f, box.size.y);
                door.hinge.localScale = new Vector3(sx, sy, 1f);
            }

            Undo.RecordObject(original, "Deactivate tutorial door");
            original.SetActive(false);
            return inst;
        }

        [MenuItem("Ashcombe/Doors/Add Door At Scene View Center")]
        static void AddAtSceneView()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_PrefabPath);
            if (prefab == null) prefab = CreateDoorPrefab();
            if (prefab == null) return;

            var view = SceneView.lastActiveSceneView;
            Vector3 pos = view != null ? view.pivot : Vector3.zero;
            pos.y = 0f;

            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, GetDoorsRoot(scene));
            Undo.RegisterCreatedObjectUndo(inst, "Add door");
            inst.transform.position = pos;
            Selection.activeGameObject = inst;
            Debug.Log("[Ashcombe] Door added. Move its hinge (pivot) to one side of the doorway, rotate (Y) and scale Hinge X to fit.");
        }

        // ---------- Helpers ----------

        static Transform GetDoorsRoot(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (var go in scene.GetRootGameObjects())
                if (go.name == "Doors (Functional)") return go.transform;

            var root = new GameObject("Doors (Functional)");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
            Undo.RegisterCreatedObjectUndo(root, "Create doors root");
            return root.transform;
        }

        static Bounds LocalBounds(GameObject go, Transform space)
        {
            var renderers = go.GetComponentsInChildren<MeshFilter>();
            bool has = false;
            Bounds result = default;
            foreach (var mf in renderers)
            {
                if (mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                Matrix4x4 m = space.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                Vector3 c = mb.center, e = mb.extents;
                for (int i = 0; i < 8; i++)
                {
                    var corner = c + Vector3.Scale(e, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = m.MultiplyPoint3x4(corner);
                    if (!has) { result = new Bounds(p, Vector3.zero); has = true; }
                    else result.Encapsulate(p);
                }
            }
            return result;
        }

        internal static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
