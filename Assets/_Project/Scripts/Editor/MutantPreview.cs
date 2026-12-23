using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Ashcombe.Editor
{
    /// <summary>
    /// Diagnostic, changes nothing on disk but the PNGs: renders the four Monster Mutant skins (URP copies of their
    /// Built-in materials, in memory) and a grey-stone version, so the owner can pick the Effigy's look.
    /// Batch: -executeMethod Ashcombe.Editor.MutantPreview.RenderSkinsBatch -out &lt;dir&gt; (no -nographics).
    /// </summary>
    public static class MutantPreview
    {
        const string k_Prefab = "Assets/MonsterMutant 7/Prefab/Base mesh MonsterMutant7 skin{0}.prefab";
        const string k_Idle = "Assets/MonsterMutant 7/Animations/MutantMonster2@idle1.fbx";
        const string k_Rage = "Assets/MonsterMutant 7/Animations/MutantMonster2@rage.fbx";

        public static void RenderSkinsBatch()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-out");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : "Temp/MutantPreview";
            Directory.CreateDirectory(dir);

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.22f, 0.22f, 0.25f);

            var key = new GameObject("Key").AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 1.6f;
            key.transform.rotation = Quaternion.Euler(35f, -30f, 0f);
            var rim = new GameObject("Rim").AddComponent<Light>();
            rim.type = LightType.Directional;
            rim.intensity = 0.8f;
            rim.color = new Color(0.6f, 0.7f, 1f);
            rim.transform.rotation = Quaternion.Euler(20f, 160f, 0f);

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.transform.localScale = Vector3.one * 3f;
            floor.GetComponent<Renderer>().sharedMaterial = Lit(new Color(0.12f, 0.11f, 0.1f));

            var idle = Clip(k_Idle);
            var rage = Clip(k_Rage);
            var figures = new GameObject[5];
            for (int s = 1; s <= 4; s++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(string.Format(k_Prefab, s));
                var go = (GameObject)Object.Instantiate(prefab);
                go.transform.position = new Vector3((s - 2.5f) * 1.9f, 0f, 0f);
                go.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                    r.sharedMaterials = r.sharedMaterials.Select(ToUrp).ToArray();
                if (idle != null) idle.SampleAnimation(go, 1.2f);
                figures[s - 1] = go;
            }

            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.backgroundColor = new Color(0.05f, 0.05f, 0.06f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.fieldOfView = 32f;
            cam.transform.position = new Vector3(0f, 1.3f, -9.5f);
            cam.transform.LookAt(new Vector3(0f, 1.0f, 0f));
            Shot(cam, Path.Combine(dir, "mutant_skins_1-4.png"));

            // Close-ups, one per skin (the jumpscare view), in the rage pose.
            for (int s = 0; s < 4; s++)
            {
                foreach (var f in figures.Where(f => f != null)) f.SetActive(f == figures[s]);
                if (rage != null) rage.SampleAnimation(figures[s], 0.9f);
                var head = figures[s].GetComponentsInChildren<Transform>().First(t => t.name == "Character1_Head");
                cam.fieldOfView = 40f;
                cam.transform.position = head.position + figures[s].transform.forward * 1.1f + Vector3.up * 0.05f;
                cam.transform.LookAt(head.position);
                Shot(cam, Path.Combine(dir, $"mutant_skin{s + 1}_face.png"));
            }

            // Stone statue look: grey, keeps the skin's normal map for the carved detail.
            var stone = figures[0];
            stone.SetActive(true);
            if (idle != null) idle.SampleAnimation(stone, 1.2f);
            foreach (var r in stone.GetComponentsInChildren<Renderer>())
                r.sharedMaterials = r.sharedMaterials.Select(m => Stone(m)).ToArray();
            stone.transform.position = Vector3.zero;
            cam.fieldOfView = 32f;
            cam.transform.position = new Vector3(1.8f, 1.6f, -4.2f);
            cam.transform.LookAt(new Vector3(0f, 1.0f, 0f));
            Shot(cam, Path.Combine(dir, "mutant_stone_statue.png"));
            Debug.Log($"[Ashcombe] Mutant previews written to {Path.GetFullPath(dir)}");
        }

        static AnimationClip Clip(string path) =>
            AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));

        static Material Lit(Color c)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", 0.2f);
            return m;
        }

        static Material ToUrp(Material src)
        {
            if (src == null) return null;
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetTexture("_BaseMap", src.GetTexture("_MainTex"));
            m.SetColor("_BaseColor", src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white);
            var n = src.GetTexture("_BumpMap");
            if (n != null) { m.SetTexture("_BumpMap", n); m.EnableKeyword("_NORMALMAP"); }
            var mg = src.GetTexture("_MetallicGlossMap");
            if (mg != null) { m.SetTexture("_MetallicGlossMap", mg); m.EnableKeyword("_METALLICSPECGLOSSMAP"); }
            m.SetFloat("_Smoothness", src.HasProperty("_GlossMapScale") ? src.GetFloat("_GlossMapScale") : 0.5f);
            var o = src.GetTexture("_OcclusionMap");
            if (o != null) { m.SetTexture("_OcclusionMap", o); m.EnableKeyword("_OCCLUSIONMAP"); }
            return m;
        }

        static Material Stone(Material urp)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", new Color(0.46f, 0.45f, 0.43f));
            m.SetFloat("_Smoothness", 0.08f);
            var n = urp != null ? urp.GetTexture("_BumpMap") : null;
            if (n != null) { m.SetTexture("_BumpMap", n); m.EnableKeyword("_NORMALMAP"); }
            var o = urp != null ? urp.GetTexture("_OcclusionMap") : null;
            if (o != null) { m.SetTexture("_OcclusionMap", o); m.EnableKeyword("_OCCLUSIONMAP"); }
            return m;
        }

        static void Shot(Camera cam, string path)
        {
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
        }
    }
}
