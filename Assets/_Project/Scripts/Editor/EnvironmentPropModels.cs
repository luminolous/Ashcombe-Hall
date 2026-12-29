using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ashcombe.Core;
using Ashcombe.Puzzles;
using Ashcombe.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Ashcombe.Editor
{
    /// <summary>
    /// Idempotent integrator for Anggota 3's custom Victorian 1893 Blender Environment Props:
    /// FlashlightVintage, BedroomKey, StorageKey, Candelabra (all 14 CandleLights), and Sideboard (4 separate meshes).
    /// Also re-renders crisp 128x128 RGBA32 transparent HUD icons for Flashlight, BedroomKey, and StorageKey.
    /// Does NOT touch Anggota 1 (Volac/Watcher) or Anggota 2 (HeroPropModels) assets.
    /// </summary>
    public static class EnvironmentPropModels
    {
        const string k_Models = "Assets/_Project/Art/Models/";
        const string k_MatDir = "Assets/_Project/Art/Materials/BlenderProps/";
        const string k_TexDir = "Assets/_Project/Art/Textures/";
        const string k_IconDir = "Assets/_Project/UI/Icons";
        const string k_Scene = "Assets/_3DStealthGame/Scenes/Ashcombe.unity";

        const string k_FlashlightFbx = k_Models + "FlashlightVintage.fbx";
        const string k_BedroomKeyFbx = k_Models + "BedroomKey.fbx";
        const string k_StorageKeyFbx = k_Models + "StorageKey.fbx";
        const string k_CandelabraFbx = k_Models + "Candelabra.fbx";
        const string k_SideboardFbx  = k_Models + "Sideboard.fbx";

        // Exact local coordinates of the wick tip and recommended point light in Candelabra.fbx (Unity space)
        static readonly Vector3 k_WickLocalPos  = new Vector3(0f, 0.640f, 0f);
        static readonly Vector3 k_LightLocalPos = new Vector3(0f, 0.720f, 0f);

        [MenuItem("Ashcombe/Apply Environment Prop Models")]
        public static void ApplyMenu()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var scene = SceneManager.GetActiveScene();
            if (scene.path != k_Scene)
            {
                scene = EditorSceneManager.OpenScene(k_Scene, OpenSceneMode.Single);
            }
            var log = new List<string>();
            Apply(scene, log);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[Ashcombe] Apply Environment Prop Models:\n  " + string.Join("\n  ", log));
        }

        public static void ApplyBatch()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var scene = EditorSceneManager.OpenScene(k_Scene, OpenSceneMode.Single);
            var log = new List<string>();
            Apply(scene, log);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[Ashcombe] Apply Environment Prop Models (Batch):\n  " + string.Join("\n  ", log));
        }

        public static void Apply(Scene scene, List<string> log)
        {
            var mats = BuildUrpMaterials();
            var story = SetupFixes.StoryRoot(scene);

            // Render crisp 128x128 RGBA32 transparent HUD icons first so pickups can reference them directly
            var flashIcon   = RenderRgba32Icon(k_FlashlightFbx, "Flashlight", mats, Quaternion.Euler(22f, -48f, -28f), log);
            var bedroomIcon = RenderRgba32Icon(k_BedroomKeyFbx, "BedroomKey", mats, Quaternion.Euler(90f, 0f, 0f) * Quaternion.Euler(0f, -42f, 0f), log);
            var storageIcon = RenderRgba32Icon(k_StorageKeyFbx, "StorageKey", mats, Quaternion.Euler(90f, 0f, 0f) * Quaternion.Euler(0f, -42f, 0f), log);

            ApplyFlashlight(scene, story, mats, flashIcon, log);
            ApplySideboard(scene, mats, log);
            ApplyKeys(scene, mats, bedroomIcon, storageIcon, log);
            ApplyCandelabras(scene, mats, log);
            RefitSideboardContents(scene, log);

            Physics.SyncTransforms();
        }

        // ---------- 1. URP Materials (Assets/_Project/Art/Materials/BlenderProps/) ----------

        static Dictionary<string, Material> BuildUrpMaterials()
        {
            DoorTools.EnsureFolder(k_MatDir.TrimEnd('/'));
            DoorTools.EnsureFolder(k_TexDir.TrimEnd('/'));
            GenerateSideboardWoodTextures(out var woodAlbedo, out var woodNormal);

            var d = new Dictionary<string, Material>();
            var litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            Material Lit(string name, Color baseCol, float metallic = 0f, float smoothness = 0.45f,
                Color? emission = null, bool transparent = false,
                Texture2D baseMap = null, Texture2D bumpMap = null, float bumpScale = 0.4f, Vector2? tiling = null)
            {
                string path = k_MatDir + name + ".mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    mat = new Material(litShader) { name = name };
                    AssetDatabase.CreateAsset(mat, path);
                }
                else
                {
                    mat.shader = litShader;
                }

                mat.SetColor("_BaseColor", baseCol);
                mat.SetFloat("_Metallic", metallic);
                mat.SetFloat("_Smoothness", smoothness);

                Vector2 uvScale = tiling ?? Vector2.one;
                mat.SetTexture("_BaseMap", baseMap);
                mat.SetTextureScale("_BaseMap", uvScale);
                if (mat.HasProperty("_MainTex"))
                {
                    mat.SetTexture("_MainTex", baseMap);
                    mat.SetTextureScale("_MainTex", uvScale);
                }

                if (bumpMap != null)
                {
                    mat.SetTexture("_BumpMap", bumpMap);
                    mat.SetTextureScale("_BumpMap", uvScale);
                    mat.SetFloat("_BumpScale", bumpScale);
                    mat.EnableKeyword("_NORMALMAP");
                }
                else
                {
                    mat.SetTexture("_BumpMap", null);
                    mat.SetFloat("_BumpScale", 1f);
                    mat.DisableKeyword("_NORMALMAP");
                }

                if (transparent)
                {
                    mat.SetFloat("_Surface", 1f); // Transparent
                    mat.SetFloat("_Blend", 0f);   // Alpha
                    mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    mat.SetFloat("_ZWrite", 0f);
                    mat.SetOverrideTag("RenderType", "Transparent");
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Transparent;
                }
                else
                {
                    mat.SetFloat("_Surface", 0f); // Opaque
                    mat.SetFloat("_SrcBlend", (float)BlendMode.One);
                    mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
                    mat.SetFloat("_ZWrite", 1f);
                    mat.SetOverrideTag("RenderType", "Opaque");
                    mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.renderQueue = (int)RenderQueue.Geometry;
                }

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

            // FlashlightVintage (keep Lens / Reflector / Bulb keywords intact for ItemKit.FixFlashlightFacing!)
            Lit("Mat_FlashlightBrass",     new Color(0.58f, 0.41f, 0.15f), 0.90f, 0.68f, new Color(0.03f, 0.02f, 0.006f));
            Lit("Mat_FlashlightBody",      new Color(0.06f, 0.045f, 0.04f), 0.22f, 0.36f);
            Lit("Mat_FlashlightIron",      new Color(0.11f, 0.115f, 0.13f), 0.86f, 0.56f);
            Lit("Mat_FlashlightReflector", new Color(0.92f, 0.91f, 0.88f), 0.98f, 0.92f);
            Lit("Mat_FlashlightBulb",      new Color(1.00f, 0.90f, 0.65f), 0.05f, 0.85f, new Color(1.10f, 0.82f, 0.40f));
            Lit("Mat_FlashlightLens",      new Color(0.84f, 0.92f, 0.96f, 0.24f), 0.00f, 0.94f, null, transparent: true);

            // BedroomKey (antique Victorian gold-brass)
            Lit("Mat_BedroomKeyBrass",     new Color(0.72f, 0.51f, 0.17f), 0.92f, 0.72f, new Color(0.04f, 0.028f, 0.008f));
            Lit("Mat_BedroomKeyPatina",    new Color(0.28f, 0.19f, 0.07f), 0.85f, 0.48f);

            // StorageKey (grim dark weathered iron + dark umber rust)
            Lit("Mat_StorageKeyIron",      new Color(0.12f, 0.125f, 0.14f), 0.86f, 0.44f);
            Lit("Mat_StorageKeyRust",      new Color(0.14f, 0.078f, 0.052f), 0.58f, 0.24f);

            // Candelabra (aged brass + blackened iron + warm antique beeswax)
            Lit("Mat_CandelabraBrass",     new Color(0.56f, 0.39f, 0.14f), 0.90f, 0.66f, new Color(0.025f, 0.018f, 0.005f));
            Lit("Mat_CandelabraIron",      new Color(0.10f, 0.105f, 0.12f), 0.86f, 0.50f);
            Lit("Mat_CandelabraWax",       new Color(0.84f, 0.75f, 0.58f), 0.00f, 0.42f, new Color(0.03f, 0.025f, 0.015f));
            Lit("Mat_CandelabraWick",      new Color(0.05f, 0.04f, 0.04f), 0.00f, 0.08f);

            // Sideboard: deep antique Victorian dark brown mahogany wood grain (desaturated of red/peach tones,
            // low-medium smoothness + subtle tactile normal map so close white flashlight beams never look pale or plastic)
            Lit("Mat_SideboardMahogany",   new Color(0.76f, 0.73f, 0.69f), 0.00f, 0.24f, null, false,
                woodAlbedo, woodNormal, bumpScale: 0.35f, tiling: new Vector2(1.8f, 1.8f));
            Lit("Mat_SideboardDarkTrim",   new Color(0.46f, 0.44f, 0.41f), 0.00f, 0.20f, null, false,
                woodAlbedo, woodNormal, bumpScale: 0.30f, tiling: new Vector2(2.2f, 2.2f));
            Lit("Mat_SideboardInterior",   new Color(0.84f, 0.80f, 0.74f), 0.00f, 0.13f, null, false,
                woodAlbedo, woodNormal, bumpScale: 0.40f, tiling: new Vector2(1.8f, 1.8f));
            Lit("Mat_SideboardBrass",      new Color(0.64f, 0.46f, 0.17f), 0.90f, 0.68f, new Color(0.03f, 0.02f, 0.006f));

            return d;
        }

        // ---------- 1b. Procedural Seamless Aged Mahogany Wood Textures ----------

        static void GenerateSideboardWoodTextures(out Texture2D albedoTex, out Texture2D normalTex)
        {
            const int size = 1024;
            string albedoPath = k_TexDir + "SideboardWood_Albedo.png";
            string normalPath = k_TexDir + "SideboardWood_Normal.png";

            float[] height = new float[size * size];
            Color[] albedoPixels = new Color[size * size];

            // Deep antique dark mahogany-walnut palette (sRGB): rich dark brown, intentionally reduced red/peach chroma
            // (R:G:B ~= 1.00 : 0.72 : 0.52 so close white flashlight beams keep it rich antique wood, never peach/pink)
            Color colPoreDark  = new Color(0.095f, 0.068f, 0.050f, 1f); // dark espresso vessel pores & fine veins
            Color colLatewood  = new Color(0.155f, 0.112f, 0.082f, 1f); // dark aged mahogany latewood bands
            Color colHeartwood = new Color(0.245f, 0.178f, 0.128f, 1f); // main Victorian brown mahogany body
            Color colEarlywood = new Color(0.320f, 0.236f, 0.170f, 1f); // subtle warm-brown fiber highlight

            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;

                    // Seamless organic domain warp along the wood grain (fibers run horizontally along U)
                    float warpLow  = PeriodicFbm(u, v, 2, 4, 3, 17);
                    float warpMed  = PeriodicFbm(u, v, 4, 12, 2, 53);
                    float patina   = PeriodicFbm(u, v, 3, 3, 3, 91);

                    // Growth rings / subtle cathedral arches with crisp dark latewood veins
                    float ringCoord = v * 11.0f + (warpLow - 0.5f) * 2.25f + (warpMed - 0.5f) * 0.42f;
                    float sWave     = Mathf.Sin(ringCoord * Mathf.PI * 2f);
                    float ringBody  = 0.5f + 0.5f * sWave;
                    // Sharp narrow dark veins where growth ring transitions
                    float darkVein  = 1f - Mathf.Pow(Mathf.Abs(sWave), 0.42f);

                    // Fine continuous wood fiber striations along grain (never blotchy)
                    float fiberCoarse = PeriodicFbm(u, v, 4, 64, 3, 131);
                    float fiberFine   = PeriodicValueNoise(u, v, 8, 192, 211);
                    float fiberMicro  = PeriodicValueNoise(u, v, 16, 384, 277);
                    float fiberBlend  = fiberCoarse * 0.50f + fiberFine * 0.32f + fiberMicro * 0.18f;

                    // Subtle elongated mahogany vessel pores (tiny fine dashes along grain)
                    float poreField = PeriodicValueNoise(u, v, 24, 224, 307) * 0.62f
                                    + PeriodicValueNoise(u, v, 48, 384, 419) * 0.38f;
                    float poreMask  = Mathf.SmoothStep(0.73f, 0.87f, poreField);

                    // Compose albedo: heartwood <-> latewood + crisp veins + fine fiber contrast + subtle pores
                    Color c = Color.Lerp(colLatewood, colHeartwood, Mathf.Pow(ringBody, 1.15f));
                    c = Color.Lerp(c, colEarlywood, Mathf.Clamp01((fiberBlend - 0.46f) * 1.45f) * (0.45f + 0.55f * ringBody));
                    c = Color.Lerp(c, colLatewood, darkVein * 0.48f);
                    c = Color.Lerp(c, colPoreDark, poreMask * 0.72f);

                    // Gentle aged varnish / patina tone variation across the board
                    float toneMod = Mathf.Lerp(0.84f, 1.10f, patina) * Mathf.Lerp(0.90f, 1.08f, fiberFine);
                    c.r = Mathf.Clamp01(c.r * toneMod);
                    c.g = Mathf.Clamp01(c.g * toneMod);
                    c.b = Mathf.Clamp01(c.b * toneMod);
                    c.a = 1f;

                    int idx = y * size + x;
                    albedoPixels[idx] = c;

                    // Continuous unclipped heightfield [~0.20..0.85] for fine, subtle tactile wood normal map
                    float h = 0.50f
                            + (ringBody - 0.5f) * 0.16f
                            - darkVein * 0.10f
                            + (fiberBlend - 0.5f) * 0.28f
                            - poreMask * 0.22f;
                    height[idx] = h;
                }
            }

            // Write Albedo PNG
            var albedoTmp = new Texture2D(size, size, TextureFormat.RGB24, false, false);
            albedoTmp.SetPixels(albedoPixels);
            albedoTmp.Apply();
            File.WriteAllBytes(albedoPath, albedoTmp.EncodeToPNG());
            Object.DestroyImmediate(albedoTmp);

            // Build fine tangent-space normal map via wrapped 3x3 Sobel filter
            Color[] normalPixels = new Color[size * size];
            const float strength = 1.25f;
            for (int y = 0; y < size; y++)
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;

                    float tl = height[ym * size + xm];
                    float t  = height[ym * size + x];
                    float tr = height[ym * size + xp];
                    float l  = height[y  * size + xm];
                    float r  = height[y  * size + xp];
                    float bl = height[yp * size + xm];
                    float b  = height[yp * size + x];
                    float br = height[yp * size + xp];

                    float dx = (tr + 2f * r + br) - (tl + 2f * l + bl);
                    float dy = (bl + 2f * b + br) - (tl + 2f * t + tr);

                    Vector3 n = new Vector3(-dx * strength, -dy * strength, 1f).normalized;
                    normalPixels[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            }

            var normalTmp = new Texture2D(size, size, TextureFormat.RGB24, false, true);
            normalTmp.SetPixels(normalPixels);
            normalTmp.Apply();
            File.WriteAllBytes(normalPath, normalTmp.EncodeToPNG());
            Object.DestroyImmediate(normalTmp);

            AssetDatabase.ImportAsset(albedoPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(albedoPath) is TextureImporter albImp)
            {
                albImp.textureType = TextureImporterType.Default;
                albImp.sRGBTexture = true;
                albImp.wrapMode = TextureWrapMode.Repeat;
                albImp.filterMode = FilterMode.Trilinear;
                albImp.anisoLevel = 6;
                albImp.mipmapEnabled = true;
                albImp.maxTextureSize = 1024;
                albImp.SaveAndReimport();
            }

            AssetDatabase.ImportAsset(normalPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(normalPath) is TextureImporter nrmImp)
            {
                nrmImp.textureType = TextureImporterType.NormalMap;
                nrmImp.sRGBTexture = false;
                nrmImp.wrapMode = TextureWrapMode.Repeat;
                nrmImp.filterMode = FilterMode.Trilinear;
                nrmImp.anisoLevel = 6;
                nrmImp.mipmapEnabled = true;
                nrmImp.maxTextureSize = 1024;
                nrmImp.SaveAndReimport();
            }

            albedoTex = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
            normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
        }

        static float PeriodicFbm(float u, float v, int freqX, int freqY, int octaves, int seed)
        {
            float sum = 0f;
            float amp = 0.5f;
            float norm = 0f;
            int fx = freqX, fy = freqY;
            for (int o = 0; o < octaves; o++)
            {
                sum += amp * PeriodicValueNoise(u, v, fx, fy, seed + o * 73);
                norm += amp;
                amp *= 0.5f;
                fx *= 2;
                fy *= 2;
            }
            return norm > 0f ? sum / norm : 0f;
        }

        static float PeriodicValueNoise(float u, float v, int periodX, int periodY, int seed)
        {
            float px = u * periodX;
            float py = v * periodY;
            int x0 = Mathf.FloorToInt(px);
            int y0 = Mathf.FloorToInt(py);
            float fx = px - x0;
            float fy = py - y0;
            // Quintic smoothstep for C2 continuity (no grid artifacts in normal map)
            float sx = fx * fx * fx * (fx * (fx * 6f - 15f) + 10f);
            float sy = fy * fy * fy * (fy * (fy * 6f - 15f) + 10f);

            int ix0 = ((x0 % periodX) + periodX) % periodX;
            int ix1 = (ix0 + 1) % periodX;
            int iy0 = ((y0 % periodY) + periodY) % periodY;
            int iy1 = (iy0 + 1) % periodY;

            float v00 = Hash2D(ix0, iy0, seed);
            float v10 = Hash2D(ix1, iy0, seed);
            float v01 = Hash2D(ix0, iy1, seed);
            float v11 = Hash2D(ix1, iy1, seed);

            float nx0 = Mathf.Lerp(v00, v10, sx);
            float nx1 = Mathf.Lerp(v01, v11, sx);
            return Mathf.Lerp(nx0, nx1, sy);
        }

        static float Hash2D(int x, int y, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0x00FFFFFFu) / 16777215f;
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
                    string key = shared[i].name.Replace(" (Instance)", "");
                    if (mats.TryGetValue(key, out var replacement))
                    {
                        shared[i] = replacement;
                        changed = true;
                    }
                }
                if (changed)
                {
                    Undo.RecordObject(r, "Apply URP materials");
                    r.sharedMaterials = shared;
                }
            }
        }

        static void ClearStaticFlags(GameObject root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
        }

        static void DestroyChildrenExcept(Transform parent, params string[] keepNames)
        {
            var keep = new HashSet<string>(keepNames);
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var ch = parent.GetChild(i);
                if (!keep.Contains(ch.name))
                    Undo.DestroyObjectImmediate(ch.gameObject);
            }
        }

        static GameObject InstantiateFbxClean(string fbxPath, Transform parent, string name, Dictionary<string, Material> mats)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (prefab == null) return null;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            Undo.RegisterCreatedObjectUndo(inst, name);
            inst.name = name;
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            foreach (var c in inst.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var l in inst.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l.gameObject);
            ApplyMaterials(inst, mats);
            ClearStaticFlags(inst);
            return inst;
        }

        // ---------- 2. Flashlight (_Ashcombe Story/Flashlight) ----------

        static void ApplyFlashlight(Scene scene, Transform story, Dictionary<string, Material> mats, Texture2D icon, List<string> log)
        {
            var pickup = Object.FindObjectsByType<FlashlightPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(f => f.gameObject.scene == scene);
            if (pickup == null) { log.Add("!! FlashlightPickup not found in Ashcombe."); return; }

            var root = pickup.transform;
            Transform holder = pickup.model != null && pickup.model.IsChildOf(root) ? pickup.model : root.Find("Model");
            if (holder == null)
            {
                holder = new GameObject("Model").transform;
                Undo.RegisterCreatedObjectUndo(holder.gameObject, "Flashlight Model holder");
                holder.SetParent(root, false);
            }
            Undo.RecordObject(holder, "Reset Flashlight Model holder");
            holder.localPosition = Vector3.zero;
            holder.localRotation = Quaternion.identity;
            holder.localScale = Vector3.one;

            // Replace old store Flashlight model inside holder
            DestroyChildrenExcept(holder);
            var inst = InstantiateFbxClean(k_FlashlightFbx, holder, "FlashlightVintage", mats);
            if (inst == null) { log.Add("!! FlashlightVintage.fbx not found."); return; }

            // World pickup length ~0.34m on mantel (slightly larger so easy to spot; TakeModel auto-scales to 0.30m in hand)
            Bounds b = SetupFixes.MeshBounds(inst);
            float maxDim = Mathf.Max(b.size.x, b.size.y, b.size.z);
            if (maxDim > 0.001f)
                inst.transform.localScale = Vector3.one * (0.34f / maxDim);

            // Sit bottom flush on the mantel surface (root.position.y)
            b = SetupFixes.MeshBounds(inst);
            inst.transform.position += new Vector3(root.position.x - b.center.x, root.position.y - b.min.y + 0.003f, root.position.z - b.center.z);

            // Wire model & new RGBA32 icon
            var so = new SerializedObject(pickup);
            so.FindProperty("model").objectReferenceValue = holder;
            if (icon != null) so.FindProperty("icon").objectReferenceValue = icon;
            so.ApplyModifiedProperties();

            // Refresh InteractZone around the new flashlight bounds (keep on layer 8 Interactable)
            var zone = root.Find("InteractZone");
            if (zone != null)
            {
                zone.gameObject.layer = GameLayers.Interactable;
                var col = zone.GetComponent<BoxCollider>();
                if (col != null)
                {
                    Bounds mb = SetupFixes.MeshBounds(holder.gameObject);
                    Undo.RecordObject(col, "Fit Flashlight InteractZone");
                    col.isTrigger = true;
                    col.center = zone.InverseTransformPoint(mb.center);
                    Vector3 ls = zone.InverseTransformVector(mb.size);
                    col.size = new Vector3(Mathf.Max(0.30f, Mathf.Abs(ls.x) + 0.14f), Mathf.Max(0.25f, Mathf.Abs(ls.y) + 0.14f), Mathf.Max(0.30f, Mathf.Abs(ls.z) + 0.14f));
                }
            }

            // Double-check lens direction aligns with holder +Z (local +Z -> Unity forward)
            ItemKit.FixFlashlightFacing(scene, log);
            log.Add($"Flashlight: applied FlashlightVintage.fbx (lens +Z, icon={(icon != null ? icon.name : "null")}).");
        }

        // ---------- 3. Keys (BedroomKey & StorageKey) ----------

        static void ApplyKeys(Scene scene, Dictionary<string, Material> mats, Texture2D bedroomIcon, Texture2D storageIcon, List<string> log)
        {
            var keys = Object.FindObjectsByType<KeyItem>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(k => k.gameObject.scene == scene).ToList();

            foreach (var key in keys)
            {
                bool isStorage = key.keyId == StoryAdditions.StorageKey;
                string fbxPath = isStorage ? k_StorageKeyFbx : k_BedroomKeyFbx;
                string meshName = isStorage ? "StorageKey_Model" : "BedroomKey_Model";
                Texture2D icon = isStorage ? storageIcon : bedroomIcon;

                // Remove old store key visuals (keep InteractZone and Glint if any)
                for (int i = key.transform.childCount - 1; i >= 0; i--)
                {
                    var ch = key.transform.GetChild(i);
                    if (ch.name == "InteractZone" || ch.name == "Glint") continue;
                    Undo.DestroyObjectImmediate(ch.gameObject);
                }

                bool wasActive = key.gameObject.activeSelf;
                key.gameObject.SetActive(true);

                var inst = InstantiateFbxClean(fbxPath, key.transform, meshName, mats);
                if (inst == null) { log.Add($"!! {fbxPath} not found for '{key.name}'."); key.gameObject.SetActive(wasActive); continue; }

                // Scale slightly visible in world (0.20m in MusicBox velvet cushion, 0.22m in Sideboard drawer);
                // KeyItem.OnTaken automatically scales to inHandSize (0.18m) when picked up!
                // Both FBX keys are already flat in Unity XZ with shaft pointing local +Z (perfect for KeyHoldPoint & CreateVisualKeyProxy!).
                float targetLen = isStorage ? 0.22f : 0.20f;
                Bounds nb = SetupFixes.MeshBounds(inst);
                float maxDim = Mathf.Max(nb.size.x, nb.size.y, nb.size.z);
                if (maxDim > 0.001f)
                    inst.transform.localScale = Vector3.one * (targetLen / maxDim);

                // Seat cleanly on key root's resting surface (y = 0 local)
                nb = SetupFixes.MeshBounds(inst);
                inst.transform.position += new Vector3(
                    key.transform.position.x - nb.center.x,
                    key.transform.position.y - nb.min.y + 0.003f,
                    key.transform.position.z - nb.center.z);

                // Ensure Music Box bedroom key sits neatly on the velvet cushion
                if (!isStorage && key.GetComponentInParent<MusicBox>(true) != null)
                {
                    Undo.RecordObject(key.transform, "Bedroom key cushion pose");
                    key.transform.localPosition = new Vector3(-0.105f, 0.224f, 0f);
                    key.transform.localRotation = Quaternion.Euler(0f, 35f, 0f);
                    nb = SetupFixes.MeshBounds(inst);
                    inst.transform.position += new Vector3(
                        key.transform.position.x - nb.center.x,
                        key.transform.position.y - nb.min.y + 0.002f,
                        key.transform.position.z - nb.center.z);
                }

                var so = new SerializedObject(key);
                if (icon != null) so.FindProperty("icon").objectReferenceValue = icon;
                so.ApplyModifiedProperties();

                key.gameObject.SetActive(wasActive);
                log.Add($"Key '{key.name}' ({key.keyId}): applied {Path.GetFileName(fbxPath)} (flat XZ, shaft +Z, icon={(icon != null ? icon.name : "null")}).");
            }
        }

        // ---------- 4. Candelabras (All 14 CandleLights + 17 Ritual Wing ProximityCandles) ----------

        static void StripOldCandlestickMesh(Transform visualHost)
        {
            if (PrefabUtility.IsAnyPrefabInstanceRoot(visualHost.gameObject))
            {
                var src = PrefabUtility.GetCorrespondingObjectFromSource(visualHost.gameObject);
                string sp = src != null ? AssetDatabase.GetAssetPath(src) : "";
                if (sp.Contains("Candlestick.prefab"))
                    PrefabUtility.UnpackPrefabInstance(visualHost.gameObject, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
            }

            var oldModel = visualHost.Find("CandelabraModel");
            if (oldModel != null) Undo.DestroyObjectImmediate(oldModel.gameObject);

            foreach (var mf in visualHost.GetComponentsInChildren<MeshFilter>(true))
            {
                string mp = mf.sharedMesh != null ? AssetDatabase.GetAssetPath(mf.sharedMesh) : "";
                if (mp.Contains("CandleStick") || mp.Contains("Candlestick") || mf.transform == visualHost)
                {
                    var mr = mf.GetComponent<MeshRenderer>();
                    if (mr != null) Undo.DestroyObjectImmediate(mr);
                    Undo.DestroyObjectImmediate(mf);
                }
            }
            foreach (var col in visualHost.GetComponentsInChildren<Collider>(true))
            {
                if (col.gameObject.name == "InteractZone") continue;
                Undo.RecordObject(col, "Disable old Candlestick collider");
                col.enabled = false;
            }
        }

        static void ApplyCandelabras(Scene scene, Dictionary<string, Material> mats, List<string> log)
        {
            var candles = Object.FindObjectsByType<CandleLight>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(c => c.gameObject.scene == scene).ToList();

            var processedHosts = new HashSet<Transform>();
            int upgraded = 0;
            foreach (var candle in candles)
            {
                Transform visualHost = FindCandleVisualHost(candle);
                if (visualHost == null)
                {
                    log.Add($"!! CandleLight '{candle.name}': visual host not found.");
                    continue;
                }
                processedHosts.Add(visualHost);
                StripOldCandlestickMesh(visualHost);

                // Instantiate Candelabra.fbx directly under visualHost at local (0,0,0), inheriting exact 1x or 1.5x scale!
                var inst = InstantiateFbxClean(k_CandelabraFbx, visualHost, "CandelabraModel", mats);
                if (inst == null) { log.Add("!! Candelabra.fbx not found."); return; }

                // Align 1 single CandleFlame right on the wick tip (0, 0.640, 0) and disable extra 2 side flames
                var allFlames = visualHost.GetComponentsInChildren<ParticleSystem>(true)
                    .Select(p => p.gameObject)
                    .OrderBy(g => g.name.Length)
                    .ThenBy(g => g.name)
                    .ToList();

                GameObject mainFlame = allFlames.FirstOrDefault();
                if (mainFlame != null)
                {
                    Undo.RecordObject(mainFlame.transform, "Align main CandleFlame to wick tip");
                    mainFlame.transform.position = inst.transform.TransformPoint(k_WickLocalPos);
                    mainFlame.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                    mainFlame.SetActive(candle.startsLit);
                    GameObjectUtility.SetStaticEditorFlags(mainFlame, 0);
                }

                for (int i = 1; i < allFlames.Count; i++)
                {
                    Undo.RecordObject(allFlames[i], "Disable extra side CandleFlame");
                    allFlames[i].SetActive(false);
                }

                Vector3 worldLightPos = inst.transform.TransformPoint(k_LightLocalPos);
                var lightList = new List<Light>();

                foreach (var l in visualHost.GetComponentsInChildren<Light>(true))
                {
                    Undo.RecordObject(l.transform, "Align candlestick Point Light");
                    Undo.RecordObject(l, "Configure candlestick Point Light");
                    l.transform.position = worldLightPos;
                    l.shadows = LightShadows.None;
                    l.enabled = candle.startsLit;
                    lightList.Add(l);
                }
                foreach (var l in candle.GetComponentsInChildren<Light>(true))
                {
                    if (lightList.Contains(l)) continue;
                    Undo.RecordObject(l.transform, "Align controller Point Light");
                    Undo.RecordObject(l, "Configure controller Point Light");
                    l.transform.position = worldLightPos;
                    l.shadows = LightShadows.None;
                    l.enabled = candle.startsLit;
                    lightList.Add(l);
                }

                var so = new SerializedObject(candle);
                var flamesProp = so.FindProperty("flames");
                flamesProp.arraySize = mainFlame != null ? 1 : 0;
                if (mainFlame != null) flamesProp.GetArrayElementAtIndex(0).objectReferenceValue = mainFlame;

                var lightsProp = so.FindProperty("lights");
                lightsProp.arraySize = lightList.Count;
                for (int i = 0; i < lightList.Count; i++)
                    lightsProp.GetArrayElementAtIndex(i).objectReferenceValue = lightList[i];
                so.ApplyModifiedProperties();

                var zone = candle.transform.Find("InteractZone");
                if (zone != null)
                {
                    zone.gameObject.layer = GameLayers.Interactable;
                    GameObjectUtility.SetStaticEditorFlags(zone.gameObject, 0);
                    var box = zone.GetComponent<BoxCollider>();
                    if (box != null)
                    {
                        Bounds cb = SetupFixes.MeshBounds(inst);
                        Undo.RecordObject(box, "Fit Candelabra InteractZone");
                        box.isTrigger = true;
                        box.center = zone.InverseTransformPoint(cb.center);
                        Vector3 ls = zone.InverseTransformVector(cb.size);
                        box.size = new Vector3(
                            Mathf.Max(0.42f, Mathf.Abs(ls.x) + 0.12f),
                            Mathf.Max(0.64f, Mathf.Abs(ls.y) + 0.08f),
                            Mathf.Max(0.42f, Mathf.Abs(ls.z) + 0.12f));
                    }
                }

                ClearStaticFlags(visualHost.gameObject);
                upgraded++;
            }

            // Also upgrade all Ritual Wing ProximityCandle candlesticks so zero old Candlestick.prefab remains!
            var proxCandles = Object.FindObjectsByType<ProximityCandle>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(p => p.gameObject.scene == scene).ToList();
            int upgradedProx = 0;
            foreach (var pc in proxCandles)
            {
                Transform visualHost = pc.transform.Find("Candlestick");
                if (visualHost == null || processedHosts.Contains(visualHost)) continue;
                processedHosts.Add(visualHost);

                StripOldCandlestickMesh(visualHost);
                var inst = InstantiateFbxClean(k_CandelabraFbx, visualHost, "CandelabraModel", mats);
                if (inst == null) continue;

                var allFlames = visualHost.GetComponentsInChildren<ParticleSystem>(true)
                    .Select(p => p.gameObject)
                    .OrderBy(g => g.name.Length)
                    .ThenBy(g => g.name)
                    .ToList();

                GameObject mainFlame = allFlames.FirstOrDefault();
                if (mainFlame != null)
                {
                    Undo.RecordObject(mainFlame.transform, "Align ProximityCandle flame to wick tip");
                    mainFlame.transform.position = inst.transform.TransformPoint(k_WickLocalPos);
                    mainFlame.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                    mainFlame.SetActive(pc.startsLit);
                    GameObjectUtility.SetStaticEditorFlags(mainFlame, 0);
                }
                for (int i = 1; i < allFlames.Count; i++)
                {
                    Undo.RecordObject(allFlames[i], "Disable extra side ProximityCandle flame");
                    allFlames[i].SetActive(false);
                }

                Vector3 worldLightPos = inst.transform.TransformPoint(k_LightLocalPos);
                var lightList = new List<Light>();
                foreach (var l in pc.GetComponentsInChildren<Light>(true))
                {
                    Undo.RecordObject(l.transform, "Align ProximityCandle Point Light");
                    Undo.RecordObject(l, "Configure ProximityCandle Point Light");
                    l.transform.position = worldLightPos;
                    l.shadows = LightShadows.None;
                    lightList.Add(l);
                }

                var so = new SerializedObject(pc);
                var flamesProp = so.FindProperty("flames");
                flamesProp.arraySize = mainFlame != null ? 1 : 0;
                if (mainFlame != null) flamesProp.GetArrayElementAtIndex(0).objectReferenceValue = mainFlame;
                var lightsProp = so.FindProperty("lights");
                lightsProp.arraySize = lightList.Count;
                for (int i = 0; i < lightList.Count; i++)
                    lightsProp.GetArrayElementAtIndex(i).objectReferenceValue = lightList[i];
                so.ApplyModifiedProperties();

                ClearStaticFlags(visualHost.gameObject);
                upgradedProx++;
            }

            log.Add($"Candelabra: upgraded {upgraded} / {candles.Count} CandleLight(s) + {upgradedProx} / {proxCandles.Count} ProximityCandle(s) to Candelabra.fbx (flame at {k_WickLocalPos}, light at {k_LightLocalPos}, old CandleStick.FBX stripped).");
        }

        static Transform FindCandleVisualHost(CandleLight candle)
        {
            // 1. Direct child Candlestick (Cipher Candle 1..3 under Candle Cipher)
            foreach (Transform ch in candle.transform)
            {
                if (ch.name.Contains("Candlestick") || ch.Find("CandelabraModel") != null)
                    return ch;
            }
            // 2. Referenced flame's parent (11 house candles under _Ashcombe Systems (Generated)/Candles)
            if (candle.flames != null)
            {
                foreach (var f in candle.flames)
                {
                    if (f != null && f.transform.parent != null && f.transform.parent != candle.transform)
                        return f.transform.parent;
                }
            }
            // 3. Referenced light's parent
            if (candle.lights != null)
            {
                foreach (var l in candle.lights)
                {
                    if (l != null && l.transform.parent != null && l.transform.parent != candle.transform)
                        return l.transform.parent;
                }
            }
            return null;
        }

        // ---------- 5. Sideboard (Room_Dinning Props/Sideboard (drawers)) ----------

        static void ApplySideboard(Scene scene, Dictionary<string, Material> mats, List<string> log)
        {
            var drawers = Object.FindObjectsByType<Drawer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(d => d.gameObject.scene == scene).ToList();
            if (drawers.Count == 0) { log.Add("!! Sideboard drawers not found in Ashcombe."); return; }

            Transform sideboard = drawers[0].transform.parent;
            if (sideboard == null) { log.Add("!! Sideboard root transform missing."); return; }

            var fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(k_SideboardFbx);
            if (fbxAsset == null) { log.Add("!! Sideboard.fbx not found."); return; }

            // 1) Replace old Kitchen_Cabinet_02 carcass on Sideboard root with Sideboard_Base
            for (int i = sideboard.childCount - 1; i >= 0; i--)
            {
                var ch = sideboard.GetChild(i);
                if (ch.GetComponent<Drawer>() != null) continue;
                // Remove old Kitchen_Cabinet_02 container or previous Sideboard_Base
                Undo.DestroyObjectImmediate(ch.gameObject);
            }

            var basePart = SpawnSubmeshFromFbx(fbxAsset, "Sideboard_Base", sideboard, "Sideboard_Base", mats);
            if (basePart == null) { log.Add("!! Sideboard_Base not found inside Sideboard.fbx."); return; }
            basePart.transform.SetSiblingIndex(0);

            // Compute exact carcass bounds in sideboard local space for solid body BoxCollider (depth - 0.03 so drawer fronts win raycasts!)
            Bounds baseWorld = SetupFixes.MeshBounds(basePart);
            Vector3 lc = sideboard.InverseTransformPoint(baseWorld.center);
            Vector3 ls = Abs(sideboard.InverseTransformVector(baseWorld.size));
            float bodyDepth = 0.95f; // main carcass depth excluding cornice overhang (front drawer faces sit at +0.486)
            var bodyCol = sideboard.GetComponent<BoxCollider>();
            if (bodyCol == null) bodyCol = Undo.AddComponent<BoxCollider>(sideboard.gameObject);
            Undo.RecordObject(bodyCol, "Sideboard body collider");
            bodyCol.center = new Vector3(lc.x, lc.y, -0.020f);
            bodyCol.size   = new Vector3(0.755f, ls.y, bodyDepth - 0.03f); // front edge at +0.440, safely behind drawer colliders at +0.495!

            // 2) Replace each of the 3 drawers with its matching hollow mesh from Sideboard.fbx
            var slotConfigs = new (string matchName, string meshName, float centerY, float frontH)[]
            {
                ("top",    "Sideboard_Drawer_Top",    1.108f, 0.210f),
                ("middle", "Sideboard_Drawer_Middle", 0.876f, 0.212f),
                ("bottom", "Sideboard_Drawer_Bottom", 0.433f, 0.622f),
            };

            int drawersReplaced = 0;
            foreach (var d in drawers)
            {
                string dn = (d.drawerName + " " + d.name).ToLowerInvariant();
                var cfg = slotConfigs.FirstOrDefault(c => dn.Contains(c.matchName));
                if (string.IsNullOrEmpty(cfg.meshName)) continue;

                // Remove old KitchenCabinet_Drawer_* or previous DrawerVisual (KEEP all gameplay content children: Note 3, Key, Battery, Bottle!)
                for (int i = d.transform.childCount - 1; i >= 0; i--)
                {
                    var ch = d.transform.GetChild(i);
                    bool isContent = ch.GetComponent<JournalPickup>() != null
                                     || ch.GetComponent<KeyItem>() != null
                                     || ch.GetComponent<BatteryItem>() != null
                                     || ch.GetComponent<Throwable>() != null;
                    if (!isContent) Undo.DestroyObjectImmediate(ch.gameObject);
                }

                // Put a height-ordered anchor at SiblingIndex 0 so MechanicsTests'
                // OrderByDescending(d => d.transform.GetChild(0).position.y) ALWAYS sorts Top > Middle > Bottom deterministically!
                var anchor = new GameObject($"Visual ({cfg.matchName})");
                Undo.RegisterCreatedObjectUndo(anchor, "Drawer visual anchor");
                anchor.transform.SetParent(d.transform, false);
                anchor.transform.localPosition = new Vector3(0f, cfg.centerY, 0f);
                anchor.transform.localRotation = Quaternion.identity;
                anchor.transform.localScale = Vector3.one;
                anchor.transform.SetSiblingIndex(0);

                var drawerMesh = SpawnSubmeshFromFbx(fbxAsset, cfg.meshName, anchor.transform, cfg.meshName, mats);
                if (drawerMesh == null) { log.Add($"!! {cfg.meshName} not found inside Sideboard.fbx."); continue; }
                // Offset by -centerY inside anchor so mesh vertices sit at exact world height while anchor.position.y == centerY!
                drawerMesh.transform.localPosition = new Vector3(0f, -cfg.centerY, 0f);

                // Configure Drawer front BoxCollider (layer 8 Interactable) & comfortable openOffset (0.68 m keeps 20 cm safely inside carcass!)
                d.gameObject.layer = GameLayers.Interactable;
                var dCol = d.GetComponent<BoxCollider>();
                if (dCol == null) dCol = Undo.AddComponent<BoxCollider>(d.gameObject);
                Undo.RecordObject(dCol, "Drawer front collider");
                dCol.isTrigger = false;
                dCol.center = new Vector3(0f, cfg.centerY, 0.495f);
                dCol.size   = new Vector3(0.662f, cfg.frontH * 0.96f, 0.045f);

                var so = new SerializedObject(d);
                so.FindProperty("openOffset").vector3Value = new Vector3(0f, 0f, 0.68f);
                so.ApplyModifiedProperties();

                ClearStaticFlags(d.gameObject);
                drawersReplaced++;
            }

            ClearStaticFlags(sideboard.gameObject);
            log.Add($"Sideboard: applied Sideboard_Base + {drawersReplaced} separate hollow drawers (openOffset = 0.68 m, depth-safe & test-ordered).");
        }

        static GameObject SpawnSubmeshFromFbx(GameObject fbxAsset, string submeshName, Transform parent, string goName, Dictionary<string, Material> mats)
        {
            var src = fbxAsset.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == submeshName);
            if (src == null) return null;
            var mfSrc = src.GetComponent<MeshFilter>();
            var mrSrc = src.GetComponent<MeshRenderer>();
            if (mfSrc == null || mfSrc.sharedMesh == null) return null;

            var go = new GameObject(goName);
            Undo.RegisterCreatedObjectUndo(go, goName);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mfSrc.sharedMesh;
            var mr = go.AddComponent<MeshRenderer>();
            if (mrSrc != null) mr.sharedMaterials = mrSrc.sharedMaterials;

            ApplyMaterials(go, mats);
            ClearStaticFlags(go);
            return go;
        }

        /// <summary>
        /// Seats Note 3, StorageKey, Battery, and Bottle cleanly onto the hollow interior floor of each new Sideboard drawer
        /// (in the front half so they are exposed at openOffset=0.68m) and fits their trigger zones strictly inside the closed carcass.
        /// </summary>
        static void RefitSideboardContents(Scene scene, List<string> log)
        {
            var drawers = Object.FindObjectsByType<Drawer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(d => d.gameObject.scene == scene).ToList();
            if (drawers.Count == 0) return;

            Transform sideboard = drawers[0].transform.parent;
            if (sideboard == null) return;

            // Interior hollow floor Y & inner box height per drawer (matching Sideboard.fbx geometry!)
            var specs = new Dictionary<string, (float floorY, float wallH)>
            {
                { "top",    (1.028f, 0.145f) },
                { "middle", (0.795f, 0.145f) },
                { "bottom", (0.147f, 0.360f) },
            };

            int fitted = 0;
            foreach (var d in drawers)
            {
                string dn = (d.drawerName + " " + d.name).ToLowerInvariant();
                string key = dn.Contains("top") ? "top" : dn.Contains("middle") ? "middle" : "bottom";
                var (floorY, wallH) = specs[key];

                // Place contents cleanly inside the front half of the hollow box (z_local = +0.20 m -> at +0.88 m when open!)
                var note = d.GetComponentInChildren<JournalPickup>(true);
                if (note != null)
                {
                    Undo.RecordObject(note.transform, "Seat Note 3 in top drawer");
                    note.transform.localPosition = new Vector3(0f, floorY + 0.004f, 0.18f);
                    note.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                }

                var storageKey = d.GetComponentInChildren<KeyItem>(true);
                if (storageKey != null)
                {
                    Undo.RecordObject(storageKey.transform, "Seat StorageKey in middle drawer");
                    storageKey.transform.localPosition = new Vector3(-0.11f, floorY + 0.004f, 0.20f);
                    storageKey.transform.localRotation = Quaternion.Euler(0f, 25f, 0f);
                    // Re-seat key child mesh onto its local floor
                    foreach (Transform ch in storageKey.transform)
                    {
                        if (ch.name == "InteractZone" || ch.name == "Glint") continue;
                        Bounds kb = SetupFixes.MeshBounds(ch.gameObject);
                        ch.position += Vector3.up * (storageKey.transform.position.y - kb.min.y + 0.002f);
                    }
                }

                var battery = d.GetComponentInChildren<BatteryItem>(true);
                if (battery != null)
                {
                    Undo.RecordObject(battery.transform, "Seat Battery in middle drawer");
                    battery.transform.localPosition = new Vector3(0.13f, floorY + 0.004f, 0.20f);
                    battery.transform.localRotation = Quaternion.Euler(0f, 90f, 90f);
                    Bounds bb = SetupFixes.MeshBounds(battery.gameObject);
                    battery.transform.position += Vector3.up * (sideboard.TransformPoint(0f, floorY, 0f).y - bb.min.y + 0.003f);
                }

                var bottle = d.GetComponentInChildren<Throwable>(true);
                if (bottle != null)
                {
                    Undo.RecordObject(bottle.transform, "Seat Bottle in bottom drawer");
                    bottle.transform.localPosition = new Vector3(0f, floorY + 0.065f, 0.18f);
                    bottle.transform.localRotation = Quaternion.Euler(90f, 90f, 0f);
                    var rb = bottle.GetComponent<Rigidbody>();
                    if (rb != null) rb.isKinematic = true;
                }

                Physics.SyncTransforms();

                // Shrink every trigger BoxCollider inside this drawer so it sits strictly behind the shut drawer front (z <= 0.42)!
                foreach (var box in d.GetComponentsInChildren<BoxCollider>(true))
                {
                    if (box.gameObject == d.gameObject || !box.isTrigger) continue;
                    var t = box.transform;
                    Vector3 itemPosLocal = sideboard.InverseTransformPoint(t.parent != null && t.parent != d.transform ? t.parent.position : box.bounds.center);
                    float cx = Mathf.Clamp(itemPosLocal.x, -0.20f, 0.20f);
                    float cz = Mathf.Clamp(itemPosLocal.z, -0.15f, 0.24f);
                    Vector3 desiredSizeLocal = new Vector3(0.22f, Mathf.Min(0.13f, wallH * 0.85f), 0.30f);
                    float cy = floorY + desiredSizeLocal.y * 0.5f + 0.005f;

                    Vector3 worldCenter = sideboard.TransformPoint(new Vector3(cx, cy, cz));
                    Vector3 worldSize = Abs(sideboard.TransformVector(desiredSizeLocal));
                    Undo.RecordObject(box, "Fit drawer trigger inside hollow box");
                    box.center = t.InverseTransformPoint(worldCenter);
                    Vector3 localSz = t.InverseTransformVector(worldSize);
                    box.size = new Vector3(Mathf.Abs(localSz.x), Mathf.Abs(localSz.y), Mathf.Abs(localSz.z));
                    fitted++;
                }
            }

            log.Add($"Sideboard contents: seated Note 3 / StorageKey / Battery / Bottle cleanly inside hollow drawers ({fitted} trigger zone(s) fitted).");
        }

        // ---------- 6. Crisp 128x128 RGBA32 Transparent HUD Icon Renderer ----------

        /// <summary>
        /// Renders a clean 128x128 RGBA32 PNG with genuine transparent alpha channel (alpha=0 background)
        /// using PreviewRenderUtility + ARGB32 RenderTexture (avoiding EndStaticPreview's RGB24 strip).
        /// </summary>
        public static Texture2D RenderRgba32Icon(string fbxPath, string iconName, Dictionary<string, Material> mats,
            Quaternion previewRot, List<string> log)
        {
            DoorTools.EnsureFolder(k_IconDir);
            string path = $"{k_IconDir}/{iconName}.png";
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                return AssetDatabase.LoadAssetAtPath<Texture2D>(path);

            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (asset == null) { log?.Add($"!! Icon render skipped: {fbxPath} not found."); return null; }

            const int size = 128;
            var preview = new PreviewRenderUtility();
            RenderTexture rt = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D tex = null;
            var tempMats = new List<Material>();
            try
            {
                var go = Object.Instantiate(asset);
                go.transform.position = Vector3.zero;
                go.transform.rotation = previewRot;
                go.transform.localScale = Vector3.one;
                ApplyMaterials(go, mats);

                // PreviewRenderUtility has no reflection probe, so high-metallic materials reflect pitch black.
                // Boost temporary material copies for crisp, bright, high-contrast HUD icons without touching project materials.
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    var shared = r.sharedMaterials;
                    var copy = new Material[shared.Length];
                    for (int i = 0; i < shared.Length; i++)
                    {
                        if (shared[i] == null) continue;
                        var m = new Material(shared[i]);
                        tempMats.Add(m);
                        Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.gray;
                        bool isIron = m.name.Contains("Iron") || m.name.Contains("Body");
                        bool isLens = m.name.Contains("Lens");
                        if (!isLens)
                        {
                            float boost = isIron ? 2.4f : 1.35f;
                            Color bright = new Color(Mathf.Clamp01(c.r * boost + (isIron ? 0.08f : 0.02f)),
                                                     Mathf.Clamp01(c.g * boost + (isIron ? 0.085f : 0.02f)),
                                                     Mathf.Clamp01(c.b * boost + (isIron ? 0.095f : 0.01f)), 1f);
                            m.SetColor("_BaseColor", bright);
                            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", Mathf.Min(m.GetFloat("_Metallic"), 0.28f));
                            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", Mathf.Max(m.GetFloat("_Smoothness"), 0.45f));
                            if (m.HasProperty("_EmissionColor") && !m.name.Contains("Bulb"))
                            {
                                m.SetColor("_EmissionColor", bright * 0.22f);
                                m.EnableKeyword("_EMISSION");
                            }
                        }
                        copy[i] = m;
                    }
                    r.sharedMaterials = copy;
                }

                preview.AddSingleGO(go);

                Bounds b = SetupFixes.MeshBounds(go);
                var cam = preview.camera;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                cam.fieldOfView = 22f;
                float dist = b.extents.magnitude / Mathf.Tan(11f * Mathf.Deg2Rad) * 0.88f;
                cam.transform.position = b.center + new Vector3(0f, 0f, -dist);
                cam.transform.LookAt(b.center);
                cam.nearClipPlane = 0.01f;
                cam.farClipPlane = dist * 4f;

                preview.lights[0].intensity = 3.2f;
                preview.lights[0].color = new Color(1f, 0.96f, 0.90f);
                preview.lights[0].transform.rotation = Quaternion.Euler(30f, 25f, 0f);
                preview.lights[1].intensity = 2.0f;
                preview.lights[1].color = new Color(0.85f, 0.90f, 1f);
                preview.lights[1].transform.rotation = Quaternion.Euler(-20f, -150f, 0f);
                preview.ambientColor = new Color(0.65f, 0.62f, 0.58f);

                var prevRt = RenderTexture.active;
                var prevCamRt = cam.targetTexture;
                cam.targetTexture = rt;
                RenderTexture.active = rt;
                GL.Clear(true, true, new Color(0f, 0f, 0f, 0f));
                cam.Render();

                tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                tex.Apply();

                cam.targetTexture = prevCamRt;
                RenderTexture.active = prevRt;

                File.WriteAllBytes(path, tex.EncodeToPNG());
            }
            finally
            {
                foreach (var m in tempMats) if (m != null) Object.DestroyImmediate(m);
                if (tex != null) Object.DestroyImmediate(tex);
                RenderTexture.ReleaseTemporary(rt);
                preview.Cleanup();
            }

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                ti.textureType = TextureImporterType.Default;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = false;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.SaveAndReimport();
            }

            log?.Add($"Icon: rendered 128x128 RGBA32 transparent PNG -> {path}");
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
    }
}
