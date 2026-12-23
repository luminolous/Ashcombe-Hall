using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ashcombe.Editor
{
    /// <summary>
    /// Tahap 8 prop pass (owner: project assets + our own models, no downloads): the primitive placeholders get
    /// proper models built from shaped parts and generated textures. Only visuals change: every object keeps its
    /// place (hand moves included), colliders and scripts. Re-runnable: each "Model" child is rebuilt.
    /// </summary>
    public static class PropUpgrades
    {
        const string k_Mat = "Assets/_Project/Art/Materials/";
        const string k_Tex = "Assets/_Project/Art/Textures/";
        const string k_Model = "Model";

        static Material s_Leather, s_Brass, s_Parchment, s_Note, s_Print, s_Wood, s_Wax, s_Ivory, s_Stone, s_Velvet, s_Gem;

        public static void UpgradeBatch()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            var log = new List<string>();
            Upgrade(scene, log);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Ashcombe] Props:\n  " + string.Join("\n  ", log));
        }

        internal static void Upgrade(Scene scene, List<string> log)
        {
            Materials();
            var story = SetupFixes.StoryRoot(scene);
            Liber(story.Find("Liber Vinculorum"), log);
            Lectern(story.Find("Lectern"), log);
            RulesBook(story.Find("Rules for the Keeper"), log);
            for (int i = 1; i <= 5; i++) Note(story.Find($"Note {i}"), i, log);
            MusicBox(story.Find("Music Box"), log);
            SigilRims(story.Find("Ritual Circle"), log);
            Altar(scene, story, log);
            var collapse = story.GetComponentInChildren<Ashcombe.World.CollapsePhase>(true);
            if (collapse != null)
            {
                Undo.RecordObject(collapse, "Debris look");
                collapse.debrisMaterial = SetupFixes.GetOrCreateLit(k_Mat + "Plaster.mat", new Color(0.62f, 0.58f, 0.52f), Color.black);
                collapse.beamMaterial = s_Wood;
                collapse.dustMaterial = DustMaterial();
                // Owner (2026-10-20): stronger shake, more debris, falling dust.
                collapse.shakeAmplitude = 0.12f;
                collapse.shakeTilt = 1.6f;
                collapse.debrisInterval = 2.2f;
                EditorUtility.SetDirty(collapse);
                log.Add("Collapse: plaster + beam debris every ~2 s (two at once later), stronger shake with tilt, dust from the ceiling and puffs on impact.");
            }
        }

        // ---------- Materials & textures ----------

        static void Materials()
        {
            s_Leather = SetupFixes.GetOrCreateLit(k_Mat + "LiberLeather.mat", new Color(0.25f, 0.04f, 0.04f), new Color(0.06f, 0f, 0f));
            s_Brass = SetupFixes.GetOrCreateLit(k_Mat + "Brass.mat", new Color(0.75f, 0.58f, 0.25f), new Color(0.08f, 0.06f, 0.02f));
            s_Wood = SetupFixes.GetOrCreateLit(k_Mat + "DarkWood.mat", new Color(0.22f, 0.13f, 0.07f), Color.black);
            s_Velvet = SetupFixes.GetOrCreateLit(k_Mat + "Velvet.mat", new Color(0.35f, 0.05f, 0.08f), Color.black);
            s_Parchment = SetupFixes.GetOrCreateLit(k_Mat + "PageEdges.mat", new Color(0.86f, 0.79f, 0.62f), new Color(0.05f, 0.045f, 0.035f));
            s_Wax = SetupFixes.GetOrCreateLit(k_Mat + "SealWax.mat", new Color(0.45f, 0.03f, 0.03f), Color.black);
            s_Ivory = SetupFixes.GetOrCreateLit(k_Mat + "Ivory.mat", new Color(0.9f, 0.86f, 0.78f), new Color(0.06f, 0.055f, 0.05f));
            s_Stone = SetupFixes.GetOrCreateLit(k_Mat + "AltarStone.mat", new Color(0.2f, 0.19f, 0.19f), Color.black);
            s_Gem = SetupFixes.GetOrCreateLit(k_Mat + "LiberGem.mat", new Color(0.6f, 0.02f, 0.02f), new Color(0.9f, 0.05f, 0.03f));
            s_Note = Textured("NotePaper", Handwriting(512, 700, 11, printed: false));
            s_Print = Textured("RulesPage", Handwriting(512, 700, 23, printed: true));
            s_Wax.SetFloat("_Smoothness", 0.55f);
            // The music box read as bright orange under candlelight: darker rosewood.
            var boxWood = AssetDatabase.LoadAssetAtPath<Material>(k_Mat + "MusicBoxWood.mat");
            if (boxWood != null)
            {
                boxWood.SetColor("_BaseColor", new Color(0.3f, 0.11f, 0.06f));
                boxWood.SetColor("_EmissionColor", new Color(0.03f, 0.01f, 0.005f));
                boxWood.SetFloat("_Smoothness", 0.45f);
                EditorUtility.SetDirty(boxWood);
            }
            s_Brass.SetFloat("_Metallic", 0.6f);
            s_Brass.SetFloat("_Smoothness", 0.5f);
        }

        static Material Textured(string name, Texture2D tex)
        {
            DoorTools.EnsureFolder(k_Tex.TrimEnd('/'));
            string png = k_Tex + name + ".png";
            File.WriteAllBytes(png, tex.EncodeToPNG());
            AssetDatabase.ImportAsset(png, ImportAssetOptions.ForceUpdate);
            var asset = AssetDatabase.LoadAssetAtPath<Texture2D>(png);
            var mat = SetupFixes.GetOrCreateLit(k_Mat + name + ".mat", Color.white, Color.black);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BaseMap", asset);
            mat.SetFloat("_Smoothness", 0.08f);
            // A faint self light so the writing reads in the dark house (the pickups also have a glint).
            mat.SetColor("_EmissionColor", new Color(0.045f, 0.04f, 0.035f));
            mat.SetTexture("_EmissionMap", asset);
            mat.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Aged paper with lines of ink: loose handwriting (notes) or set type with a heading (rules).</summary>
        static Texture2D Handwriting(int w, int h, int seed, bool printed)
        {
            var rnd = new System.Random(seed);
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float n = Mathf.PerlinNoise(x * 0.012f + seed, y * 0.012f) * 0.6f + Mathf.PerlinNoise(x * 0.07f, y * 0.07f + seed) * 0.4f;
                float edge = Mathf.Min(Mathf.Min(x, w - 1 - x) / (float)w, Mathf.Min(y, h - 1 - y) / (float)h);
                float age = Mathf.Clamp01(1f - edge * 9f) * 0.35f;
                var c = Color.Lerp(new Color(0.93f, 0.88f, 0.74f), new Color(0.78f, 0.66f, 0.46f), n * 0.55f + age);
                px[y * w + x] = c;
            }
            // A couple of stains.
            for (int s = 0; s < 3; s++)
            {
                int cx = rnd.Next(w), cy = rnd.Next(h), r = rnd.Next(25, 70);
                for (int y = Mathf.Max(0, cy - r); y < Mathf.Min(h, cy + r); y++)
                for (int x = Mathf.Max(0, cx - r); x < Mathf.Min(w, cx + r); x++)
                {
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / r;
                    if (d < 1f) px[y * w + x] *= Mathf.Lerp(0.88f, 1f, d * d);
                }
            }

            var ink = printed ? new Color(0.12f, 0.08f, 0.06f) : new Color(0.16f, 0.1f, 0.08f);
            void Dot(float fx, float fy, float rad, float a)
            {
                int r = Mathf.CeilToInt(rad);
                for (int y = (int)fy - r; y <= (int)fy + r; y++)
                for (int x = (int)fx - r; x <= (int)fx + r; x++)
                {
                    if (x < 0 || y < 0 || x >= w || y >= h) continue;
                    float d = Mathf.Sqrt((x - fx) * (x - fx) + (y - fy) * (y - fy));
                    if (d > rad) continue;
                    px[y * w + x] = Color.Lerp(px[y * w + x], ink, a * (1f - d / (rad + 0.5f)));
                }
            }

            int top = h - 60;
            if (printed)
            {
                // Heading and a rule under it.
                for (int x = 140; x < w - 140; x += 1) for (int t = 0; t < 14; t++) if (rnd.NextDouble() < 0.55) Dot(x, top - t, 1.2f, 0.8f);
                for (int x = 70; x < w - 70; x++) Dot(x, top - 30, 1f, 0.7f);
                top -= 60;
            }
            float lineGap = printed ? 26f : 34f;
            for (float y = top; y > 50; y -= lineGap)
            {
                float x = printed ? 60f : 50f + (float)rnd.NextDouble() * 10f;
                float end = w - 50 - (float)rnd.NextDouble() * (y < 120 ? 260 : 40);
                if (printed && rnd.NextDouble() < 0.12) { y -= lineGap * 0.4f; continue; } // paragraph
                while (x < end)
                {
                    float len = printed ? 12 + (float)rnd.NextDouble() * 50 : 18 + (float)rnd.NextDouble() * 60;
                    float freq = 0.3f + (float)rnd.NextDouble() * 0.45f, phase = (float)rnd.NextDouble() * 6f;
                    float amp = 2.5f + (float)rnd.NextDouble() * 3f, slant = ((float)rnd.NextDouble() - 0.5f) * 0.08f;
                    for (float t = 0; t < len && x + t < end; t += 0.5f)
                    {
                        float wob = printed ? 0f
                            : Mathf.Sin(t * freq + phase) * amp * (0.6f + Mathf.PerlinNoise(t * 0.15f, y * 0.1f) * 0.8f)
                              + (Mathf.PerlinNoise(t * 0.4f + x, y) - 0.5f) * 3f + t * slant;
                        float yy = y + wob;
                        if (printed) { Dot(x + t, y, 1.1f, 0.85f); if (Mathf.Repeat(t, 7f) < 5f) Dot(x + t, y + 6f, 1.1f, 0.85f); }
                        else Dot(x + t, yy, 1.25f, 0.8f);
                        if (!printed && rnd.NextDouble() < 0.012) for (int k = 0; k < 10; k++) Dot(x + t + k * 0.2f, yy + k * 1.1f, 1f, 0.7f); // ascender
                    }
                    x += len + (printed ? 9 : 12);
                }
            }
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        /// <summary>Soft round dust sprite, URP Particles/Unlit, alpha blended.</summary>
        static Material DustMaterial()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                float a = Mathf.Clamp01(1f - d);
                a = a * a * (0.75f + 0.25f * Mathf.PerlinNoise(x * 0.15f, y * 0.15f));
                px[y * n + x] = new Color(1f, 1f, 1f, a);
            }
            tex.SetPixels(px);
            tex.Apply();
            DoorTools.EnsureFolder(k_Tex.TrimEnd('/'));
            string png = k_Tex + "Dust.png";
            File.WriteAllBytes(png, tex.EncodeToPNG());
            AssetDatabase.ImportAsset(png, ImportAssetOptions.ForceUpdate);
            var ti = (TextureImporter)AssetImporter.GetAtPath(png);
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.SaveAndReimport();

            string path = k_Mat + "Dust.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")) { name = "Dust" };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(png));
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ---------- Helpers ----------

        /// <summary>Fresh, unscaled "Model" child (the old one is removed).</summary>
        static Transform ModelRoot(Transform owner)
        {
            var old = owner.Find(k_Model);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            var m = new GameObject(k_Model).transform;
            Undo.RegisterCreatedObjectUndo(m.gameObject, "Prop model");
            m.SetParent(owner, false);
            return m;
        }

        static void Hide(Transform t)
        {
            if (t == null) return;
            foreach (var r in t.GetComponents<MeshRenderer>())
            {
                Undo.RecordObject(r, "Hide placeholder");
                r.enabled = false;
            }
        }

        static GameObject Box(Transform p, string n, Vector3 pos, Vector3 size, Material m, Vector3 euler = default)
        {
            var c = SetupFixes.Cube(p, n, pos, size, m);
            c.transform.localEulerAngles = euler;
            return c;
        }

        static Transform Cyl(Transform p, string n, Vector3 pos, Vector3 size, Material m, Vector3 euler = default)
        {
            var c = SetupFixes.Cylinder(p, n, pos, size, m);
            c.localEulerAngles = euler;
            return c;
        }

        static Transform Ball(Transform p, string n, Vector3 pos, float d, Material m)
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            s.name = n;
            Object.DestroyImmediate(s.GetComponent<Collider>());
            s.transform.SetParent(p, false);
            s.transform.localPosition = pos;
            s.transform.localScale = Vector3.one * d;
            s.GetComponent<MeshRenderer>().sharedMaterial = m;
            return s.transform;
        }

        // ---------- Props ----------

        /// <summary>The Liber: a thick leather tome, rounded spine, parchment block, brass corners, clasp and sigil.</summary>
        static void Liber(Transform book, List<string> log)
        {
            if (book == null) return;
            foreach (var n in new[] { "Cover", "Clasp", "Sigil" }) Hide(book.Find(n));
            var m = ModelRoot(book);
            const float W = 0.52f, D = 0.40f, C = 0.025f, P = 0.09f;
            Box(m, "Back Cover", new Vector3(0f, C / 2f, 0f), new Vector3(W, C, D), s_Leather);
            Box(m, "Pages", new Vector3(0.012f, C + P / 2f, 0f), new Vector3(W - 0.04f, P, D - 0.03f), s_Parchment);
            Box(m, "Front Cover", new Vector3(0f, C * 1.5f + P, 0f), new Vector3(W, C, D), s_Leather);
            Cyl(m, "Spine", new Vector3(-W / 2f, C + P / 2f, 0f), new Vector3(0.07f, D / 2f, P + 2f * C), s_Leather, new Vector3(90f, 0f, 0f));
            float topY = C * 2f + P;
            foreach (var z in new[] { -1f, 1f })
            {
                Box(m, "Corner", new Vector3(W / 2f - 0.03f, topY - C / 2f, z * (D / 2f - 0.03f)), new Vector3(0.07f, C + 0.006f, 0.07f), s_Brass);
                Box(m, "Corner", new Vector3(W / 2f - 0.03f, C / 2f, z * (D / 2f - 0.03f)), new Vector3(0.07f, C + 0.006f, 0.07f), s_Brass);
                Box(m, "Band", new Vector3(0f, topY + 0.002f, z * 0.11f), new Vector3(W - 0.02f, 0.004f, 0.035f), s_Leather);
            }
            Box(m, "Clasp", new Vector3(W / 2f + 0.004f, topY / 2f, 0f), new Vector3(0.012f, topY + 0.01f, 0.08f), s_Brass);
            Box(m, "Clasp Tab", new Vector3(W / 2f - 0.03f, topY + 0.004f, 0f), new Vector3(0.07f, 0.006f, 0.08f), s_Brass);
            Cyl(m, "Sigil Ring", new Vector3(-0.02f, topY + 0.003f, 0f), new Vector3(0.2f, 0.003f, 0.2f), s_Brass);
            Cyl(m, "Sigil Inset", new Vector3(-0.02f, topY + 0.004f, 0f), new Vector3(0.16f, 0.003f, 0.16f), s_Leather);
            Box(m, "Sigil Bar", new Vector3(-0.02f, topY + 0.006f, 0f), new Vector3(0.15f, 0.004f, 0.018f), s_Brass, new Vector3(0f, 45f, 0f));
            Box(m, "Sigil Bar", new Vector3(-0.02f, topY + 0.006f, 0f), new Vector3(0.15f, 0.004f, 0.018f), s_Brass, new Vector3(0f, -45f, 0f));
            Ball(m, "Gem", new Vector3(-0.02f, topY + 0.012f, 0f), 0.045f, s_Gem);
            log.Add("Liber: leather tome with brass corners, clasp and a sigil with a red stone.");
        }

        /// <summary>Reading stand: plinth, turned column, collar, desk top with a lip toward the reader.</summary>
        static void Lectern(Transform lectern, List<string> log)
        {
            if (lectern == null) return;
            // The placeholder was a scaled cube: keep its size as the collider, unscale the object for the model.
            var col = lectern.GetComponent<BoxCollider>();
            Vector3 size = lectern.localScale;
            if (size != Vector3.one)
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
            else if (col != null) size = col.size;
            Hide(lectern);
            var m = ModelRoot(lectern);
            float hy = size.y / 2f, w = size.x, d = size.z;
            Box(m, "Base", new Vector3(0f, -hy + 0.04f, 0f), new Vector3(w * 0.9f, 0.08f, d * 0.9f), s_Wood);
            Box(m, "Plinth", new Vector3(0f, -hy + 0.11f, 0f), new Vector3(w * 0.65f, 0.06f, d * 0.65f), s_Wood);
            float colBottom = -hy + 0.14f, colTop = hy - 0.12f;
            Cyl(m, "Column", new Vector3(0f, (colBottom + colTop) / 2f, 0f), new Vector3(0.13f, (colTop - colBottom) / 2f, 0.13f), s_Wood);
            Ball(m, "Knop", new Vector3(0f, colBottom + (colTop - colBottom) * 0.35f, 0f), 0.2f, s_Wood);
            Box(m, "Collar", new Vector3(0f, colTop + 0.03f, 0f), new Vector3(0.26f, 0.06f, 0.26f), s_Wood);
            Box(m, "Desk", new Vector3(0f, hy - 0.035f, 0f), new Vector3(w, 0.05f, d), s_Wood);
            Box(m, "Lip", new Vector3(0f, hy + 0.01f, d / 2f - 0.015f), new Vector3(w, 0.04f, 0.03f), s_Wood);
            Box(m, "Trim", new Vector3(0f, hy - 0.065f, 0f), new Vector3(w + 0.02f, 0.012f, d + 0.02f), s_Brass);
            log.Add("Lectern: turned-wood reading stand (same footprint and height).");
        }

        /// <summary>The Rules for the Keeper: an open book, printed pages.</summary>
        static void RulesBook(Transform pickup, List<string> log)
        {
            if (pickup == null) return;
            Hide(pickup.Find("Visual"));
            var m = ModelRoot(pickup);
            var cover = AssetDatabase.LoadAssetAtPath<Material>(k_Mat + "RulesBook.mat") ?? s_Leather;
            Box(m, "Cover", new Vector3(0f, 0.01f, 0f), new Vector3(0.64f, 0.02f, 0.44f), cover);
            Box(m, "Left Page", new Vector3(-0.155f, 0.034f, 0f), new Vector3(0.3f, 0.028f, 0.41f), s_Print, new Vector3(0f, 0f, -5f));
            Box(m, "Right Page", new Vector3(0.155f, 0.034f, 0f), new Vector3(0.3f, 0.028f, 0.41f), s_Print, new Vector3(0f, 0f, 5f));
            Box(m, "Ribbon", new Vector3(0.02f, 0.03f, -0.2f), new Vector3(0.02f, 0.004f, 0.12f), s_Velvet, new Vector3(0f, 0f, 0f));
            log.Add("Rules for the Keeper: open book with printed pages.");
        }

        /// <summary>Eleanor's notes: a sheet of handwriting with a wax seal.</summary>
        static void Note(Transform pickup, int index, List<string> log)
        {
            if (pickup == null) return;
            Hide(pickup.Find("Visual"));
            var m = ModelRoot(pickup);
            Box(m, "Sheet", new Vector3(0f, 0.004f, 0f), new Vector3(0.33f, 0.004f, 0.45f), s_Note);
            Box(m, "Fold", new Vector3(0f, 0.0065f, 0f), new Vector3(0.33f, 0.001f, 0.004f), s_Parchment);
            Cyl(m, "Seal", new Vector3(-0.11f, 0.008f, 0.17f), new Vector3(0.05f, 0.004f, 0.05f), s_Wax);
            Cyl(m, "Seal Mark", new Vector3(-0.11f, 0.0125f, 0.17f), new Vector3(0.028f, 0.001f, 0.028f), s_Velvet);
            if (index == 5) log.Add("Notes 1-5: handwritten sheets with a wax seal.");
        }

        /// <summary>Music box: brass bands, lid inlay, winding crank and a little dancer that turns.</summary>
        static void MusicBox(Transform root, List<string> log)
        {
            if (root == null) return;
            var box = root.GetComponent<Ashcombe.Puzzles.MusicBox>();
            var boxPart = root.Find("Box");
            if (box == null || boxPart == null) return;
            Vector3 s = boxPart.localScale; // (w, h, d)
            float w = s.x, h = s.y, d = s.z;
            var m = ModelRoot(root);
            Box(m, "Band Low", new Vector3(0f, 0.018f, 0f), new Vector3(w + 0.012f, 0.022f, d + 0.012f), s_Brass);
            Box(m, "Band High", new Vector3(0f, h - 0.012f, 0f), new Vector3(w + 0.012f, 0.014f, d + 0.012f), s_Brass);
            Cyl(m, "Crank Axle", new Vector3(w / 2f + 0.02f, h * 0.5f, 0f), new Vector3(0.018f, 0.025f, 0.018f), s_Brass, new Vector3(0f, 0f, 90f));
            Box(m, "Crank Arm", new Vector3(w / 2f + 0.045f, h * 0.5f + 0.03f, 0f), new Vector3(0.012f, 0.07f, 0.014f), s_Brass);
            Ball(m, "Crank Knob", new Vector3(w / 2f + 0.055f, h * 0.5f + 0.065f, 0f), 0.025f, s_Ivory);

            if (box.lid != null)
            {
                var old = box.lid.Find("Inlay");
                if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
                var inlay = Box(box.lid, "Inlay", new Vector3(0f, 0.042f, d / 2f), new Vector3(w * 0.6f, 0.004f, d * 0.55f), s_Brass);
                Undo.RegisterCreatedObjectUndo(inlay, "Inlay");
                var rose = Cyl(inlay.transform.parent, "Inlay Rose", new Vector3(0f, 0.045f, d / 2f), new Vector3(0.07f, 0.003f, 0.07f), s_Velvet);
                rose.SetParent(inlay.transform, true);
            }

            // The dancer: a small figure on a turning disc (fits under the closed lid).
            if (box.dancer != null && box.dancer.name != "Dancer Figure")
            {
                Hide(box.dancer);
                var fig = new GameObject("Dancer Figure").transform;
                Undo.RegisterCreatedObjectUndo(fig.gameObject, "Dancer");
                fig.SetParent(root, false);
                fig.localPosition = new Vector3(box.dancer.localPosition.x, h + 0.002f, box.dancer.localPosition.z);
                Cyl(fig, "Disc", new Vector3(0f, 0.002f, 0f), new Vector3(0.06f, 0.002f, 0.06f), s_Brass);
                Cyl(fig, "Skirt", new Vector3(0f, 0.012f, 0f), new Vector3(0.045f, 0.004f, 0.045f), s_Velvet);
                Cyl(fig, "Body", new Vector3(0f, 0.02f, 0f), new Vector3(0.014f, 0.01f, 0.014f), s_Ivory);
                Ball(fig, "Head", new Vector3(0f, 0.033f, 0f), 0.013f, s_Ivory);
                var so = new SerializedObject(box);
                so.FindProperty("dancer").objectReferenceValue = fig;
                so.ApplyModifiedProperties();
            }
            log.Add("Music box: brass bands, lid inlay, crank and a turning dancer.");
        }

        /// <summary>Brass rims round the sigil plates (the plates sink inside them when pressed).</summary>
        static void SigilRims(Transform circle, List<string> log)
        {
            if (circle == null) return;
            int n = 0;
            foreach (Transform sigil in circle)
            {
                if (!sigil.name.StartsWith("Sigil (")) continue;
                var old = sigil.Find("Rim");
                if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
                var rim = Cyl(sigil, "Rim", new Vector3(0f, 0.03f, 0f), new Vector3(1.1f, 0.03f, 1.1f), s_Brass);
                Undo.RegisterCreatedObjectUndo(rim.gameObject, "Rim");
                n++;
            }
            log.Add($"Sigils: brass rims on {n} plates.");
        }

        /// <summary>Altar: stone body on a plinth, an overhanging slab and a red cloth runner down the front.</summary>
        static void Altar(Scene scene, Transform story, List<string> log)
        {
            var wing = scene.GetRootGameObjects().FirstOrDefault(g => g.name.StartsWith("Ritual Wing"));
            var altar = wing != null ? wing.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Altar") : null;
            if (altar == null) { log.Add("!! Altar not found in the Ritual Wing."); return; }
            var r = altar.GetComponent<MeshRenderer>();
            Bounds b = r != null ? r.bounds : new Bounds(altar.position, Vector3.one);
            Hide(altar);
            var old = altar.parent.Find("Altar (model)");
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
            var m = new GameObject("Altar (model)").transform;
            Undo.RegisterCreatedObjectUndo(m.gameObject, "Altar model");
            m.SetParent(altar.parent, true);
            m.position = new Vector3(b.center.x, b.min.y, b.center.z);
            var circle = story.GetComponentInChildren<Ashcombe.Puzzles.SigilCircle>(true);
            Vector3 front = circle != null ? circle.transform.position - m.position : -altar.forward;
            front.y = 0f;
            m.rotation = Quaternion.LookRotation(front.sqrMagnitude > 0.01f ? front : Vector3.forward);
            // Footprint in the model's frame (front = +z).
            bool turned = Mathf.Abs(Vector3.Dot(m.forward, Vector3.right)) > 0.7f;
            float W = turned ? b.size.z : b.size.x, D = turned ? b.size.x : b.size.z, H = b.size.y;
            Box(m, "Plinth", new Vector3(0f, 0.07f, 0f), new Vector3(W * 1.04f, 0.14f, D * 1.06f), s_Stone);
            Box(m, "Body", new Vector3(0f, H / 2f, 0f), new Vector3(W * 0.9f, H - 0.2f, D * 0.85f), s_Stone);
            Box(m, "Slab", new Vector3(0f, H - 0.05f, 0f), new Vector3(W * 1.08f, 0.1f, D * 1.12f), s_Stone);
            Box(m, "Cloth Top", new Vector3(0f, H + 0.004f, 0f), new Vector3(W * 0.32f, 0.008f, D * 1.13f), s_Velvet);
            Box(m, "Cloth Front", new Vector3(0f, H - 0.3f, D * 0.565f), new Vector3(W * 0.32f, 0.6f, 0.008f), s_Velvet);
            Box(m, "Cloth Fringe", new Vector3(0f, H - 0.6f, D * 0.566f), new Vector3(W * 0.32f, 0.03f, 0.012f), s_Brass);
            foreach (var x in new[] { -1f, 1f })
                Box(m, "Pillar", new Vector3(x * W * 0.4f, H / 2f, D * 0.43f), new Vector3(0.12f, H - 0.2f, 0.08f), s_Stone);
            log.Add("Altar: stone altar with a red cloth runner (top kept at the Book's height).");
        }
    }
}
