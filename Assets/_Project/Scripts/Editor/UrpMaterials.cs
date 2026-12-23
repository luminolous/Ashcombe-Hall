using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ashcombe.Editor
{
    /// <summary>
    /// Store assets that ship Built-in materials (Standard, or a custom built-in shader) render pink in URP. This makes
    /// a URP/Lit copy once under <c>_Project/Art/Materials/Converted</c> (the vendor's own material is left alone) and
    /// swaps it in on the renderers we place.
    /// </summary>
    internal static class UrpMaterials
    {
        const string k_Dir = "Assets/_Project/Art/Materials/Converted";

        internal static bool IsUrp(Material m) => m != null && m.shader != null && m.shader.name.StartsWith("Universal Render Pipeline");

        internal static Material Convert(Material src)
        {
            if (src == null || IsUrp(src)) return src;
            DoorTools.EnsureFolder(k_Dir);
            string path = $"{k_Dir}/{src.name}_URP.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = src.name + "_URP" };
            m.SetTexture("_BaseMap", Tex(src, "_MainTex"));
            m.SetColor("_BaseColor", src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white);
            var normal = Tex(src, "_BumpMap") ?? Tex(src, "_Normal");
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); }

            var metalGloss = Tex(src, "_MetallicGlossMap");
            if (metalGloss != null)
            {
                m.SetTexture("_MetallicGlossMap", metalGloss);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_Smoothness", src.HasProperty("_GlossMapScale") ? src.GetFloat("_GlossMapScale") : 1f);
            }
            else if (Tex(src, "_ORM") != null)
            {
                // AO / roughness / metallic packed for a custom shader: wood and cardboard, matte, not metal.
                m.SetFloat("_Metallic", 0f);
                m.SetFloat("_Smoothness", 0.22f);
            }
            else
            {
                m.SetFloat("_Metallic", src.HasProperty("_Metallic") ? src.GetFloat("_Metallic") : 0f);
                m.SetFloat("_Smoothness", src.HasProperty("_Glossiness") ? src.GetFloat("_Glossiness") : 0.4f);
            }
            var occlusion = Tex(src, "_OcclusionMap");
            if (occlusion != null) { m.SetTexture("_OcclusionMap", occlusion); m.EnableKeyword("_OCCLUSIONMAP"); }
            var emission = Tex(src, "_EmissionMap");
            if (emission != null && src.IsKeywordEnabled("_EMISSION"))
            {
                m.SetTexture("_EmissionMap", emission);
                m.SetColor("_EmissionColor", src.HasProperty("_EmissionColor") ? src.GetColor("_EmissionColor") : Color.white);
                m.EnableKeyword("_EMISSION");
            }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>Every non-URP material on <paramref name="go"/>'s renderers → its URP copy.</summary>
        internal static int ConvertRenderers(GameObject go)
        {
            int n = 0;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                if (mats.All(IsUrp)) continue;
                Undo.RecordObject(r, "URP materials");
                r.sharedMaterials = mats.Select(Convert).ToArray();
                n++;
            }
            return n;
        }

        static Texture Tex(Material m, string prop) => m.HasProperty(prop) ? m.GetTexture(prop) : null;
    }
}
