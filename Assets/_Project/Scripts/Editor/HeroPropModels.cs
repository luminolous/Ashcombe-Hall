using System.Collections.Generic;
using System.Linq;
using Ashcombe.Core;
using Ashcombe.Puzzles;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ashcombe.Editor
{
    /// <summary>
    /// Integrates the custom Blender hero props (MusicBox, LiberVinculorum, RitualAltar, Lectern, RulesBook)
    /// into Ashcombe.unity with URP Lit materials, keeping all existing positions, colliders, and gameplay scripts.
    /// </summary>
    public static class HeroPropModels
    {
        const string k_Models = "Assets/_Project/Art/Models/";
        const string k_MatDir = "Assets/_Project/Art/Materials/BlenderProps/";
        const string k_Scene = "Assets/_3DStealthGame/Scenes/Ashcombe.unity";

        [MenuItem("Ashcombe/Props/Apply Blender Hero Models")]
        public static void ApplyMenu()
        {
            var scene = SceneManager.GetActiveScene();
            var log = new List<string>();
            Apply(scene, log);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[Ashcombe] Blender Hero Models:\n  " + string.Join("\n  ", log));
        }

        public static void ApplyBatch()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var scene = EditorSceneManager.OpenScene(k_Scene);
            var log = new List<string>();
            Apply(scene, log);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[Ashcombe] Blender Hero Models Batch:\n  " + string.Join("\n  ", log));
        }

        public static void Apply(Scene scene, List<string> log)
        {
            var mats = BuildUrpMaterials();
            var story = SetupFixes.StoryRoot(scene);

            ApplyMusicBox(story.Find("Music Box"), mats, log);
            ApplyLiber(story.Find("Liber Vinculorum"), mats, log);
            ApplyLectern(story.Find("Lectern"), mats, log);
            ApplyRulesBook(story.Find("Rules for the Keeper"), mats, log);
            ApplyAltar(scene, story, mats, log);
            ApplySigilPlaques(scene, story.Find("Ritual Circle"), mats, log);
            EnsureSigilAudio(log);
            EnsureCutsceneDirector(story, log);
        }

        static void EnsureSigilAudio(List<string> log)
        {
            var bank = AssetDatabase.LoadAssetAtPath<SoundBank>("Assets/_Project/Data/SoundBank.asset");
            if (bank == null) { log.Add("!! SoundBank.asset not found."); return; }
            var press = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/SigilPress.wav");
            var solved = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/SigilSolved.wav");
            var fall = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/BodyFallThud.wav");
            var so = new SerializedObject(bank);
            if (press != null) so.FindProperty("sigilPress").objectReferenceValue = press;
            if (solved != null) so.FindProperty("sigilSolved").objectReferenceValue = solved;
            if (fall != null) so.FindProperty("bodyFall").objectReferenceValue = fall;
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(bank);
            log.Add($"Custom SFX wired to SoundBank.asset (sigilPress={press != null}, sigilSolved={solved != null}, bodyFall={fall != null}).");
        }

        // ---------- URP Material Mapping ----------

        static Dictionary<string, Material> BuildUrpMaterials()
        {
            DoorTools.EnsureFolder(k_MatDir.TrimEnd('/'));
            var d = new Dictionary<string, Material>();

            Material Lit(string name, Color baseCol, float metallic = 0f, float smoothness = 0.35f, Color? emission = null)
            {
                string path = k_MatDir + name + ".mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
                    AssetDatabase.CreateAsset(mat, path);
                }
                mat.SetColor("_BaseColor", baseCol);
                mat.SetFloat("_Metallic", metallic);
                mat.SetFloat("_Smoothness", smoothness);
                if (emission.HasValue && emission.Value.maxColorComponent > 0.001f)
                {
                    mat.SetColor("_EmissionColor", emission.Value);
                    mat.EnableKeyword("_EMISSION");
                }
                else
                {
                    mat.SetColor("_EmissionColor", Color.black);
                    mat.DisableKeyword("_EMISSION");
                }
                EditorUtility.SetDirty(mat);
                d[name] = mat;
                return mat;
            }

            // Music Box materials
            Lit("Mat_Rosewood",        new Color(0.24f, 0.08f, 0.04f), 0.0f, 0.62f, new Color(0.02f, 0.006f, 0.003f));
            Lit("Mat_AgedBrass",       new Color(0.74f, 0.56f, 0.22f), 0.85f, 0.65f, new Color(0.05f, 0.035f, 0.01f));
            Lit("Mat_BurgundyVelvet",  new Color(0.32f, 0.035f, 0.055f), 0.0f, 0.14f);
            Lit("Mat_PorcelainIvory",  new Color(0.90f, 0.85f, 0.75f), 0.0f, 0.72f, new Color(0.04f, 0.035f, 0.03f));
            Lit("Mat_DarkSteel",       new Color(0.34f, 0.36f, 0.40f), 0.85f, 0.68f);
            Lit("Mat_AntiqueMirror",   new Color(0.76f, 0.75f, 0.70f), 0.95f, 0.92f);
            Lit("Mat_PorcelainHair",   new Color(0.16f, 0.09f, 0.05f), 0.0f, 0.58f);

            // Liber Vinculorum materials
            Lit("Mat_LiberLeather",    new Color(0.22f, 0.03f, 0.035f), 0.0f, 0.42f, new Color(0.04f, 0.005f, 0.005f));
            Lit("Mat_LiberGem",        new Color(0.45f, 0.01f, 0.015f), 0.05f, 0.90f, new Color(1.4f, 0.03f, 0.02f));
            Lit("Mat_Parchment",       new Color(0.82f, 0.74f, 0.56f), 0.0f, 0.15f, new Color(0.04f, 0.035f, 0.025f));
            Lit("Mat_VelvetRibbon",    new Color(0.35f, 0.025f, 0.04f), 0.0f, 0.15f);
            Lit("Mat_VFX_CrimsonRune", new Color(0.60f, 0.0f, 0.005f), 0.0f, 0.1f, new Color(1.8f, 0.02f, 0.01f));

            // Ritual Altar materials
            Lit("Mat_AltarStone",      new Color(0.22f, 0.21f, 0.22f), 0.0f, 0.22f);
            Lit("Mat_AltarVelvet",     new Color(0.28f, 0.02f, 0.035f), 0.0f, 0.14f);
            Lit("Mat_CandleWax",       new Color(0.88f, 0.82f, 0.68f), 0.0f, 0.52f, new Color(0.03f, 0.025f, 0.018f));
            Lit("Mat_CandleWick",      new Color(0.06f, 0.05f, 0.05f), 0.0f, 0.1f);

            // Lectern & Rules Book materials
            Lit("Mat_DarkWood",        new Color(0.20f, 0.11f, 0.055f), 0.0f, 0.56f);
            Lit("Mat_CrimsonVelvet",   new Color(0.30f, 0.025f, 0.04f), 0.0f, 0.14f);
            Lit("Mat_RulesLeather",    new Color(0.24f, 0.035f, 0.04f), 0.0f, 0.45f);
            var rulesPaper = Lit("Mat_RulesParchment", Color.white, 0.0f, 0.12f, new Color(0.04f, 0.035f, 0.03f));
            var rulesTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/Textures/RulesPage.png");
            if (rulesTex != null)
            {
                rulesPaper.SetTexture("_BaseMap", rulesTex);
                rulesPaper.SetTexture("_EmissionMap", rulesTex);
                EditorUtility.SetDirty(rulesPaper);
            }
            else
            {
                rulesPaper.SetColor("_BaseColor", new Color(0.84f, 0.76f, 0.58f));
            }

            // Ritual Circle Floor & 3D Symbols (Crimson & Molten Gold)
            Lit("Mat_SigilSymbolBrass",    new Color(0.80f, 0.58f, 0.22f), 0.88f, 0.72f, new Color(0.10f, 0.055f, 0.015f));
            Lit("Mat_RitualCircleCrimson", new Color(0.55f, 0.01f, 0.01f), 0.15f, 0.40f, new Color(0.95f, 0.025f, 0.015f));
            Lit("Mat_RitualCircleGold",    new Color(0.82f, 0.58f, 0.18f), 0.88f, 0.70f, new Color(0.65f, 0.36f, 0.06f));

            return d;
        }

        static void ApplyMaterials(GameObject instance, Dictionary<string, Material> mats)
        {
            foreach (var r in instance.GetComponentsInChildren<Renderer>(true))
            {
                var shared = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    if (shared[i] == null) continue;
                    string key = shared[i].name;
                    if (mats.TryGetValue(key, out var replacement))
                    {
                        shared[i] = replacement;
                        changed = true;
                    }
                }
                if (changed) r.sharedMaterials = shared;
            }
        }

        static GameObject InstantiateFbx(string fbxFile, Transform parent, string childName, Dictionary<string, Material> mats, float yawDeg = 0f)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_Models + fbxFile);
            if (prefab == null) return null;

            var old = parent.Find(childName);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            Undo.RegisterCreatedObjectUndo(inst, "Hero prop model");
            inst.name = childName;
            inst.transform.localPosition = Vector3.zero;
            // Preserve the FBX prefab's own Z-up -> Y-up root rotation (usually -90 deg X)!
            inst.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f) * prefab.transform.localRotation;
            inst.transform.localScale = Vector3.one;
            ApplyMaterials(inst, mats);
            ClearStaticFlags(inst);
            return inst;
        }

        static void ClearStaticFlags(GameObject root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
        }

        static void HideRenderers(Transform t)
        {
            if (t == null) return;
            foreach (var r in t.GetComponentsInChildren<MeshRenderer>(true))
            {
                Undo.RecordObject(r, "Hide placeholder");
                r.enabled = false;
            }
        }

        static Transform FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        // ---------- Per-Prop Integration ----------

        static void ApplyMusicBox(Transform root, Dictionary<string, Material> mats, List<string> log)
        {
            if (root == null) { log.Add("!! Music Box not found."); return; }
            var box = root.GetComponent<Ashcombe.Puzzles.MusicBox>();
            if (box == null) { log.Add("!! MusicBox component missing."); return; }

            // Hide all old primitive placeholders (keep InteractZone, Glint, Key)
            foreach (var n in new[] { "Box", "Lining", "Lid", "Dancer", "Dancer Figure" })
                HideRenderers(root.Find(n));

            var inst = InstantiateFbx("MusicBox.fbx", root, "Model", mats, yawDeg: 0f);
            if (inst == null) { log.Add("!! MusicBox.fbx not found."); return; }

            var lidPivot = FindDeep(inst.transform, "Lid_Pivot");
            var dancerPivot = FindDeep(inst.transform, "Dancer_Pivot");
            var crankPivot = FindDeep(inst.transform, "Crank_Pivot");

            var so = new SerializedObject(box);
            if (lidPivot != null) so.FindProperty("lid").objectReferenceValue = lidPivot;
            if (dancerPivot != null) so.FindProperty("dancer").objectReferenceValue = dancerPivot;
            if (crankPivot != null) so.FindProperty("crank").objectReferenceValue = crankPivot;
            // Lid_Pivot is in Blender Z-up local space (-Y front, +Y hinge): -105 deg around local X opens it backward!
            so.FindProperty("lidOpenAngle").floatValue = -105f;
            so.ApplyModifiedProperties();

            // Place the bedroom key neatly centered & scaled inside the right burgundy velvet cushion (-X local)!
            if (box.key != null)
            {
                var kt = box.key.transform;
                Undo.RecordObject(kt, "Key on velvet cushion");
                kt.localPosition = new Vector3(-0.105f, 0.222f, 0f);
                kt.localRotation = Quaternion.Euler(0f, 35f, 0f);

                bool wasActive = kt.gameObject.activeSelf;
                kt.gameObject.SetActive(true);
                foreach (Transform ch in kt)
                {
                    if (ch.name == "Glint" || ch.name == "InteractZone") continue;
                    Undo.RecordObject(ch, "Fit key model in box");
                    ch.localScale = Vector3.one * 1.42f;
                    ch.localPosition = Vector3.zero;
                    // Re-center the key mesh's visual bounds right over the velvet cushion
                    var rends = ch.GetComponentsInChildren<Renderer>(true);
                    if (rends.Length > 0)
                    {
                        Bounds b = rends[0].bounds;
                        for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                        Vector3 worldDelta = kt.position - new Vector3(b.center.x, b.min.y, b.center.z);
                        ch.position += worldDelta + Vector3.up * 0.004f;
                    }
                }
                kt.gameObject.SetActive(wasActive);
            }

            log.Add($"Music Box: applied MusicBox.fbx upright (lid={lidPivot != null}, dancer={dancerPivot != null}, crank={crankPivot != null}).");
        }

        static void ApplyLiber(Transform book, Dictionary<string, Material> mats, List<string> log)
        {
            if (book == null) { log.Add("!! Liber Vinculorum not found."); return; }
            foreach (var n in new[] { "Cover", "Clasp", "Sigil" })
                HideRenderers(book.Find(n));

            var inst = InstantiateFbx("LiberVinculorum.fbx", book, "Model", mats);
            if (inst == null) { log.Add("!! LiberVinculorum.fbx not found."); return; }

            // Keep the dramatic BackSigil VFX halo hidden until the Unmake Liber cutscene activates it!
            var sigilHolder = FindDeep(inst.transform, "VFX_BackSigil_Holder");
            if (sigilHolder != null) sigilHolder.gameObject.SetActive(false);

            // Wire Blender-authored rigged opening animation controller (disabled until Unmake cutscene)
            var ctrl = EnsureLiberController();
            var anim = inst.GetComponentInChildren<Animator>(true);
            if (anim == null) anim = inst.AddComponent<Animator>();
            if (ctrl != null) anim.runtimeAnimatorController = ctrl;
            anim.enabled = false;

            log.Add($"Liber Vinculorum: applied LiberVinculorum.fbx (rigged, controller={ctrl != null}, BackSigil ready).");
        }

        static RuntimeAnimatorController EnsureLiberController()
        {
            const string ctrlPath = "Assets/_Project/Art/Animations/LiberCutscene.controller";
            var clip = AssetDatabase.LoadAllAssetsAtPath(k_Models + "LiberVinculorum.fbx")
                .OfType<AnimationClip>()
                .FirstOrDefault(c => !c.name.StartsWith("__preview__"));
            if (clip == null) return null;

            DoorTools.EnsureFolder("Assets/_Project/Art/Animations");
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(ctrlPath);
            if (existing != null) AssetDatabase.DeleteAsset(ctrlPath);

            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
            var sm = ctrl.layers[0].stateMachine;
            var state = sm.AddState("UnmakeOpen");
            state.motion = clip;
            sm.defaultState = state;
            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        static void EnsureCutsceneDirector(Transform story, List<string> log)
        {
            var t = story.Find("Cutscene Director");
            GameObject go;
            if (t != null) go = t.gameObject;
            else
            {
                go = new GameObject("Cutscene Director");
                Undo.RegisterCreatedObjectUndo(go, "Cutscene Director");
                go.transform.SetParent(story, false);
            }

            var director = go.GetComponent<CutsceneDirector>();
            if (director == null) director = Undo.AddComponent<CutsceneDirector>(go);

            var liber = story.Find("Liber Vinculorum");
            var dustMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Dust.mat");
            var so = new SerializedObject(director);
            if (liber != null) so.FindProperty("liberObject").objectReferenceValue = liber.gameObject;
            if (dustMat != null) so.FindProperty("emberParticleMaterial").objectReferenceValue = dustMat;
            so.ApplyModifiedProperties();

            log.Add($"Cutscene Director: ready (liber={liber != null}, emberMat={dustMat != null}).");
        }

        static void ApplyLectern(Transform lectern, Dictionary<string, Material> mats, List<string> log)
        {
            if (lectern == null) { log.Add("!! Lectern not found."); return; }
            var col = lectern.GetComponent<BoxCollider>();
            Vector3 size = lectern.localScale != Vector3.one ? lectern.localScale : (col != null ? col.size : new Vector3(0.7f, 1.2f, 0.55f));
            if (lectern.localScale != Vector3.one)
            {
                Undo.RecordObject(lectern, "Lectern scale");
                lectern.localScale = Vector3.one;
                if (col != null)
                {
                    Undo.RecordObject(col, "Lectern collider");
                    col.size = size;
                    col.center = Vector3.zero;
                }
            }
            HideRenderers(lectern);

            var inst = InstantiateFbx("Lectern.fbx", lectern, "Model", mats, yawDeg: 0f);
            if (inst == null) { log.Add("!! Lectern.fbx not found."); return; }
            // Lectern transform sits at center (y = +0.6), while Lectern.fbx has pivot at bottom (y = 0)
            inst.transform.localPosition = new Vector3(0f, -size.y / 2f, 0f);
            log.Add("Lectern: applied Lectern.fbx upright (pivot aligned to floor).");
        }

        static void ApplyRulesBook(Transform pickup, Dictionary<string, Material> mats, List<string> log)
        {
            if (pickup == null) { log.Add("!! Rules for the Keeper not found."); return; }
            HideRenderers(pickup.Find("Visual"));

            var inst = InstantiateFbx("RulesBook.fbx", pickup, "Model", mats, yawDeg: 0f);
            if (inst == null) { log.Add("!! RulesBook.fbx not found."); return; }
            inst.transform.localPosition = new Vector3(0f, 0.004f, 0f);
            log.Add("Rules for the Keeper: applied RulesBook.fbx upright.");
        }

        static void ApplyAltar(Scene scene, Transform story, Dictionary<string, Material> mats, List<string> log)
        {
            var wing = scene.GetRootGameObjects().FirstOrDefault(g => g.name.StartsWith("Ritual Wing"));
            var altar = wing != null ? wing.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Altar") : null;
            if (altar == null) { log.Add("!! Altar not found in Ritual Wing."); return; }

            var r = altar.GetComponent<MeshRenderer>();
            Bounds b = r != null ? r.bounds : new Bounds(altar.position, new Vector3(2.4f, 1.35f, 1.2f));
            HideRenderers(altar);

            var inst = InstantiateFbx("RitualAltar.fbx", altar.parent, "Altar (model)", mats, yawDeg: 0f);
            if (inst == null) { log.Add("!! RitualAltar.fbx not found."); return; }

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_Models + "RitualAltar.fbx");
            Quaternion baseRot = prefab != null ? prefab.transform.localRotation : Quaternion.identity;

            inst.transform.position = new Vector3(b.center.x, b.min.y, b.center.z);
            var circle = story.GetComponentInChildren<Ashcombe.Puzzles.SigilCircle>(true);
            Vector3 front = circle != null ? circle.transform.position - inst.transform.position : -altar.forward;
            front.y = 0f;
            Quaternion look = Quaternion.LookRotation(front.sqrMagnitude > 0.01f ? front : Vector3.forward);
            // Preserve baseRot so the altar stands upright, with crimson cloth runner & sigil facing the Ritual Circle!
            inst.transform.rotation = look * baseRot;

            // Compensate for Ritual Wing's parent scale (1.5x) so world height matches exact b.size.y (1.35 m)!
            float parentScale = altar.parent != null ? altar.parent.lossyScale.y : 1f;
            float worldScale = (b.size.y / 1.35f) / Mathf.Max(0.01f, parentScale);
            if (worldScale > 0.1f && worldScale < 3f)
                inst.transform.localScale = Vector3.one * worldScale;

            log.Add($"Ritual Altar: applied RitualAltar.fbx upright (height matched to {b.size.y:F2} m, parentScale={parentScale:F2}).");
        }

        static void ApplySigilPlaques(Scene scene, Transform circle, Dictionary<string, Material> mats, List<string> log)
        {
            if (circle == null) { log.Add("!! Ritual Circle not found."); return; }

            var symbolsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(k_Models + "SigilSymbols.fbx");
            var gothicFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Alebardium/Bloodlines UI/Fonts/MedievalSharp SDF.asset");
            var symMat = mats.TryGetValue("Mat_SigilSymbolBrass", out var sm) ? sm : null;

            int rimCount = 0, symCount = 0, fontCount = 0;
            foreach (Transform sigil in circle)
            {
                if (!sigil.name.StartsWith("Sigil (")) continue;
                HideRenderers(sigil.Find("Rim"));
                var rim = InstantiateFbx("SigilPlaque.fbx", sigil, "StoneRim", mats, yawDeg: 0f);
                if (rim != null) rimCount++;

                var plaque = sigil.GetComponent<SigilPlaque>();
                if (plaque == null || plaque.plate == null) continue;

                // Darken the recessed plate slightly so gold symbols & crimson glow pop!
                var plateRend = plaque.plate.GetComponent<MeshRenderer>();
                if (plateRend != null && mats.TryGetValue("Mat_AltarStone", out var stoneMat))
                {
                    plateRend.sharedMaterial = stoneMat;
                }

                // Style the TMP label with MedievalSharp gothic font, Title Case, tucked cleanly at lower rim
                var tmp = sigil.GetComponentInChildren<TextMeshPro>(true);
                if (tmp != null)
                {
                    Undo.RecordObject(tmp, "Gothic sigil label");
                    if (gothicFont != null) tmp.font = gothicFont;
                    tmp.text = plaque.sigil;
                    tmp.color = new Color(0.92f, 0.78f, 0.46f, 1f);
                    tmp.fontSize = 1.45f;
                    tmp.alignment = TextAlignmentOptions.Center;
                    // Right-side up when standing inside the Ritual Circle facing each plaque, tucked below the 3D symbol!
                    tmp.transform.localRotation = Quaternion.Euler(90f, 180f, 0f);
                    tmp.transform.localPosition = new Vector3(0f, 1.08f, 0.34f);
                    fontCount++;
                }

                // Attach matching 3D embossed brass symbol from SigilSymbols.fbx onto the moving Plate
                var oldSym = plaque.plate.Find("Symbol3D");
                if (oldSym != null) Undo.DestroyObjectImmediate(oldSym.gameObject);

                Renderer symRend = null;
                if (symbolsPrefab != null)
                {
                    var src = FindDeep(symbolsPrefab.transform, "Symbol_" + plaque.sigil);
                    if (src != null)
                    {
                        var mfSrc = src.GetComponent<MeshFilter>();
                        if (mfSrc != null && mfSrc.sharedMesh != null)
                        {
                            var symGo = new GameObject("Symbol3D");
                            Undo.RegisterCreatedObjectUndo(symGo, "Sigil 3D symbol");
                            symGo.transform.SetParent(plaque.plate, false);
                            // Compensate for Plate's non-uniform localScale so the 3D symbol is crisp & un-squashed!
                            Vector3 ps = plaque.plate.localScale;
                            float ix = ps.x > 0.001f ? 1f / ps.x : 1f;
                            float iy = ps.y > 0.001f ? 1f / ps.y : 1f;
                            float iz = ps.z > 0.001f ? 1f / ps.z : 1f;
                            symGo.transform.localPosition = new Vector3(0f, 1.02f, 0.05f);
                            symGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                            symGo.transform.localScale = new Vector3(1.35f * ix, 1.35f * iz, 1.35f * iy);

                            var mf = symGo.AddComponent<MeshFilter>();
                            mf.sharedMesh = mfSrc.sharedMesh;
                            var mr = symGo.AddComponent<MeshRenderer>();
                            if (symMat != null) mr.sharedMaterial = symMat;
                            symRend = mr;
                            symCount++;
                        }
                    }
                }

                var so = new SerializedObject(plaque);
                so.FindProperty("symbolRenderer").objectReferenceValue = symRend;
                so.FindProperty("glowColor").colorValue = new Color(0.85f, 0.04f, 0.02f);
                so.FindProperty("symbolGlowColor").colorValue = new Color(1.0f, 0.58f, 0.12f);
                so.ApplyModifiedProperties();
            }

            // Hide the old misaligned 8-fold "magic circle model (1)" and place our exact 7-fold Blender RitualCircle.fbx!
            foreach (var go in scene.GetRootGameObjects())
            {
                if (!go.name.ToLowerInvariant().Contains("magic circle")) continue;
                Undo.RecordObject(go, "Hide misaligned magic circle");
                go.SetActive(false);
            }

            var floorRends = new List<Renderer>();
            var customCircle = InstantiateFbx("RitualCircle.fbx", circle, "RitualCircle_FloorModel", mats, yawDeg: 0f);
            if (customCircle != null)
            {
                customCircle.transform.localPosition = Vector3.zero;
                // Wire the Crimson channel renderer into RitualCircleVFX for pulsing & blazing!
                var crimsonRend = FindDeep(customCircle.transform, "RitualCircle_Crimson")?.GetComponent<Renderer>();
                if (crimsonRend != null) floorRends.Add(crimsonRend);
            }

            // Attach & wire RitualCircleVFX on Ritual Circle
            var vfx = circle.GetComponent<RitualCircleVFX>();
            if (vfx == null) vfx = Undo.AddComponent<RitualCircleVFX>(circle.gameObject);
            var dustMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Dust.mat");
            var vfxSo = new SerializedObject(vfx);
            var arrProp = vfxSo.FindProperty("floorCircleRenderers");
            arrProp.arraySize = floorRends.Count;
            for (int i = 0; i < floorRends.Count; i++)
                arrProp.GetArrayElementAtIndex(i).objectReferenceValue = floorRends[i];
            if (dustMat != null) vfxSo.FindProperty("particleMaterial").objectReferenceValue = dustMat;
            vfxSo.ApplyModifiedProperties();

            log.Add($"Ritual Circle: {rimCount} stone-brass rims, {symCount} 3D symbols, {fontCount} MedievalSharp labels, {floorRends.Count} Crimson-Gold floor renderer(s), RitualCircleVFX wired.");
        }
    }
}
