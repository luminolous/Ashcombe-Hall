using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ashcombe.AI;
using Ashcombe.Core;
using Ashcombe.World;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ashcombe.Editor
{
    /// <summary>
    /// The Effigy becomes the Monster Mutant (owner, 2026-10-25): skin 4, eyes removed (Note 4: "It once had many eyes.
    /// Now it has none."), 1.4x; the statue hall's figures are the same monster in grey stone on plinths, and the one
    /// that wakes leaves its plinth empty in a burst of dust and stone. Textures re-saved at 2K (the store pack shipped
    /// 4K uncompressed TGA, 1.1 GB).
    /// </summary>
    public static class MutantSetup
    {
        const string k_Scene = "Assets/_3DStealthGame/Scenes/Ashcombe.unity";
        internal const string MutantPrefab = "Assets/MonsterMutant 7/Prefab/Base mesh MonsterMutant7 skin4.prefab";
        const string k_TextureDir = "Assets/MonsterMutant 7/Texture";
        const string k_AnimDir = "Assets/MonsterMutant 7/Animations/MutantMonster2@";
        const string k_Controller = "Assets/_Project/Art/Animations/Effigy_Mutant.controller";
        const string k_StoneMat = "Assets/_Project/Art/Materials/EffigyStone.mat";
        const string k_PlinthMat = "Assets/_Project/Art/Materials/PlinthStone.mat";
        const string k_DustMat = "Assets/_Project/Art/Materials/Dust.mat";
        const string k_RubbleMat = "Assets/_Project/Art/Materials/Plaster.mat";
        internal const float Scale = 1.4f;
        const float k_PlinthHeight = 0.3f;

        // ---------- 1. Textures: 4K TGA → 2K PNG (the GUIDs stay, so every material keeps its maps) ----------

        /// <summary>
        /// Writes each 4K TGA as a 2K PNG into <c>-out</c>; a script outside Unity then swaps the files (same .meta,
        /// renamed) while the Editor is closed.
        /// </summary>
        public static void Export2kTexturesBatch()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-out");
            string outDir = i >= 0 && i + 1 < args.Length ? args[i + 1] : "Temp/Mutant2k";
            Directory.CreateDirectory(outDir);
            var paths = Directory.GetFiles(k_TextureDir, "*.tga", SearchOption.AllDirectories).Select(p => p.Replace('\\', '/')).ToList();
            var lines = new List<string>();
            foreach (var path in paths)
            {
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                var type = imp.textureType;
                bool srgb = imp.sRGBTexture;
                imp.textureType = TextureImporterType.Default;
                imp.isReadable = true;
                imp.maxTextureSize = 2048;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.npotScale = TextureImporterNPOTScale.None;
                imp.mipmapEnabled = false;
                imp.SaveAndReimport();

                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                var copy = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
                copy.SetPixels32(tex.GetPixels32());
                copy.Apply();
                string rel = path.Substring(k_TextureDir.Length + 1);
                string dst = Path.Combine(outDir, Path.ChangeExtension(rel, ".png"));
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.WriteAllBytes(dst, copy.EncodeToPNG());
                Object.DestroyImmediate(copy);
                lines.Add($"{rel}: {tex.width}x{tex.height} → {new FileInfo(dst).Length / 1048576f:0.0} MB");

                // Final import settings for the PNG that takes this .meta.
                imp.textureType = type;
                imp.sRGBTexture = srgb;
                imp.isReadable = false;
                imp.maxTextureSize = 2048;
                imp.textureCompression = TextureImporterCompression.CompressedHQ;
                imp.npotScale = TextureImporterNPOTScale.ToNearest;
                imp.mipmapEnabled = true;
                imp.SaveAndReimport();
            }
            Debug.Log($"[Ashcombe] Mutant textures exported to {Path.GetFullPath(outDir)}:\n  " + string.Join("\n  ", lines));
        }

        // ---------- 2. The Effigy and its statues ----------

        public static void BuildBatch()
        {
            var scene = EditorSceneManager.OpenScene(k_Scene);
            var log = new List<string>();
            Upgrade(scene, log);
            MainSceneSetup.RebakeNavMesh(scene, log);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Ashcombe] Mutant Effigy:\n  " + string.Join("\n  ", log));
        }

        internal static void Upgrade(Scene scene, List<string> log)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MutantPrefab);
            var awakener = Object.FindObjectsByType<EffigyAwakener>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(a => a.gameObject.scene == scene);
            if (prefab == null || awakener == null || awakener.effigy == null) { log.Add("!! Mutant: prefab or Effigy missing."); return; }
            var controller = GetOrCreateController();
            var stone = StoneMaterial(prefab);
            var plinthMat = GetOrCreateLit(k_PlinthMat, new Color(0.30f, 0.29f, 0.28f), 0.12f);

            // The live Effigy.
            var effigy = awakener.effigy;
            bool alreadyMutant = effigy.GetComponentsInChildren<Transform>(true).Any(t => PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject) == prefab);
            if (!alreadyMutant)
            {
                Undo.RecordObject(effigy.gameObject, "Effigy");
                effigy.gameObject.name = "Effigy";
                foreach (var old in effigy.GetComponentsInChildren<Animator>(true).Select(a => a.gameObject).ToList())
                    Undo.DestroyObjectImmediate(old);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, effigy.transform);
                Undo.RegisterCreatedObjectUndo(model, "Effigy model");
                model.name = "Effigy Model";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one * Scale;
                TestSceneBuilder.SetLayerRecursive(model, GameLayers.Enemy);
                PrepareModel(model, controller);
                UrpMaterials.ConvertRenderers(model);

                var cap = effigy.GetComponent<CapsuleCollider>();
                if (cap != null)
                {
                    Undo.RecordObject(cap, "Effigy size");
                    cap.radius = 0.5f;
                    cap.height = 2.06f * Scale;
                    cap.center = new Vector3(0f, cap.height / 2f, 0f);
                }
                var mob = effigy.GetComponent<MobAnimator>();
                if (mob != null) { Undo.RecordObject(mob, "Effigy anim"); mob.speedScale = Scale; }
                log.Add("Effigy: Monster Mutant (skin 4, eyes removed), 1.4x, its own controller (idle / walk / run, roar, attack).");
            }

            // The statues: the same monster in stone, on plinths. Old (zombie) statues are replaced where they stand.
            var parent = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "Effigy Statues");
            var newStatues = new List<GameObject>();
            var rng = new System.Random(71);
            int index = 0;
            foreach (var old in awakener.statues.Where(s => s != null).ToList())
            {
                index++;
                if (PrefabUtility.GetCorrespondingObjectFromSource(old) == prefab) { newStatues.Add(old); continue; }
                Vector3 pos = old.transform.position;
                Quaternion rot = Quaternion.Euler(0f, old.transform.eulerAngles.y, 0f);
                Transform holder = old.transform.parent != null ? old.transform.parent : parent != null ? parent.transform : null;

                var plinth = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Undo.RegisterCreatedObjectUndo(plinth, "Plinth");
                plinth.name = $"Plinth_{index}";
                plinth.transform.SetParent(holder, false);
                plinth.transform.SetPositionAndRotation(pos + Vector3.up * (k_PlinthHeight / 2f), rot);
                plinth.transform.localScale = new Vector3(1.5f, k_PlinthHeight / 2f, 1.5f);
                Object.DestroyImmediate(plinth.GetComponent<Collider>());
                var pc = plinth.AddComponent<BoxCollider>();
                pc.size = new Vector3(1f, 2f, 1f);
                plinth.GetComponent<MeshRenderer>().sharedMaterial = plinthMat;
                GameObjectUtility.SetStaticEditorFlags(plinth, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);

                var statue = (GameObject)PrefabUtility.InstantiatePrefab(prefab, holder);
                Undo.RegisterCreatedObjectUndo(statue, "Statue");
                statue.name = old.name;
                statue.transform.SetPositionAndRotation(pos + Vector3.up * k_PlinthHeight, rot);
                statue.transform.localScale = Vector3.one * Scale;
                PrepareModel(statue, controller);
                foreach (var r in statue.GetComponentsInChildren<Renderer>(true)) r.sharedMaterials = r.sharedMaterials.Select(_ => stone).ToArray();
                var frozen = Undo.AddComponent<FrozenStatue>(statue);
                frozen.poseTime = (float)(0.1 + rng.NextDouble() * 0.8);
                var col = Undo.AddComponent<CapsuleCollider>(statue);
                col.radius = 0.45f;
                col.height = 2.06f;
                col.center = new Vector3(0f, 1.03f, 0f);

                Undo.DestroyObjectImmediate(old);
                newStatues.Add(statue);
            }
            Undo.RecordObject(awakener, "Statues");
            awakener.statues = newStatues;
            awakener.dustMaterial = AssetDatabase.LoadAssetAtPath<Material>(k_DustMat);
            awakener.rubbleMaterial = AssetDatabase.LoadAssetAtPath<Material>(k_RubbleMat);
            log.Add($"Statues: {newStatues.Count} grey stone figures on plinths; the one that wakes bursts into dust and stone.");
        }

        /// <summary>Controller, no root motion, no colliders, and the eyes gone.</summary>
        static void PrepareModel(GameObject model, RuntimeAnimatorController controller)
        {
            foreach (var c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            var animator = model.GetComponentInChildren<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var r in model.GetComponentsInChildren<Renderer>(true).Where(r => r.name.StartsWith("eyes")))
                r.enabled = false;
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
        }

        /// <summary>Speed blend (idle / walk / run, looping, in place) + Rage (waking) + Attack (the catch).</summary>
        internal static RuntimeAnimatorController GetOrCreateController()
        {
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(k_Controller);
            if (existing != null) return existing;
            foreach (var name in new[] { "idle1", "walk2", "run1" }) Loop(k_AnimDir + name + ".fbx");

            DoorTools.EnsureFolder("Assets/_Project/Art/Animations");
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(k_Controller);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Rage", AnimatorControllerParameterType.Trigger);
            var sm = ctrl.layers[0].stateMachine;
            var loco = ctrl.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(Clip("idle1"), 0f);
            tree.AddChild(Clip("walk2"), 1f);
            tree.AddChild(Clip("run1"), 2.8f);
            sm.defaultState = loco;

            var rage = sm.AddState("Rage");
            rage.motion = Clip("rage");
            var toRage = sm.AddAnyStateTransition(rage);
            toRage.AddCondition(AnimatorConditionMode.If, 0f, "Rage");
            toRage.duration = 0.1f;
            var back = rage.AddTransition(loco);
            back.hasExitTime = true;
            back.exitTime = 0.92f;
            back.duration = 0.25f;

            var attack = sm.AddState("Attack");
            attack.motion = Clip("attack1");
            var toAttack = sm.AddAnyStateTransition(attack);
            toAttack.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            toAttack.duration = 0.08f;
            AssetDatabase.SaveAssets();
            return ctrl;
        }

        static void Loop(string path)
        {
            if (!(AssetImporter.GetAtPath(path) is ModelImporter imp)) return;
            var clips = imp.clipAnimations.Length > 0 ? imp.clipAnimations : imp.defaultClipAnimations;
            if (clips.All(c => c.loopTime)) return;
            foreach (var c in clips) { c.loopTime = true; c.loopPose = true; }
            imp.clipAnimations = clips;
            imp.SaveAndReimport();
        }

        static AnimationClip Clip(string name) =>
            AssetDatabase.LoadAllAssetsAtPath(k_AnimDir + name + ".fbx").OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));

        /// <summary>Grey stone that keeps the skin's normal map, so the carving reads.</summary>
        static Material StoneMaterial(GameObject prefab)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(k_StoneMat);
            if (existing != null) return existing;
            var skin = prefab.GetComponentsInChildren<Renderer>(true).Select(r => r.sharedMaterial).FirstOrDefault(m => m != null);
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "EffigyStone" };
            m.SetColor("_BaseColor", new Color(0.47f, 0.46f, 0.44f));
            m.SetFloat("_Smoothness", 0.08f);
            m.SetFloat("_Metallic", 0f);
            var n = skin != null && skin.HasProperty("_BumpMap") ? skin.GetTexture("_BumpMap") : null;
            if (n != null) { m.SetTexture("_BumpMap", n); m.EnableKeyword("_NORMALMAP"); }
            var o = skin != null && skin.HasProperty("_OcclusionMap") ? skin.GetTexture("_OcclusionMap") : null;
            if (o != null) { m.SetTexture("_OcclusionMap", o); m.EnableKeyword("_OCCLUSIONMAP"); }
            AssetDatabase.CreateAsset(m, k_StoneMat);
            return m;
        }

        static Material GetOrCreateLit(string path, Color color, float smoothness)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
