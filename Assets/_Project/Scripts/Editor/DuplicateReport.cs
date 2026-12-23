using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Ashcombe.Editor
{
    /// <summary>Diagnostic: how copies of a root object stacked by a scene merge differ (no changes made).</summary>
    public static class DuplicateReport
    {
        public static void RunBatch()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_3DStealthGame/Scenes/Ashcombe.unity");
            var lines = new List<string>();
            foreach (var group in scene.GetRootGameObjects().GroupBy(g => g.name).Where(g => g.Count() > 1 && !g.Key.StartsWith("Ritual")))
            {
                var copies = group.ToList();
                var maps = copies.Select(Map).ToList();
                lines.Add($"== {group.Key} x{copies.Count}: children {string.Join(" / ", maps.Select(m => m.Count))}");
                for (int i = 1; i < copies.Count; i++)
                {
                    var a = maps[0];
                    var b = maps[i];
                    foreach (var k in a.Keys.Except(b.Keys).Take(8)) lines.Add($"   only in #0: {k} {a[k]}");
                    foreach (var k in b.Keys.Except(a.Keys).Take(8)) lines.Add($"   only in #{i}: {k} {b[k]}");
                    foreach (var k in a.Keys.Intersect(b.Keys).Where(k => a[k] != b[k]).Take(8)) lines.Add($"   #0 vs #{i} {k}: {a[k]} | {b[k]}");
                }
            }
            Debug.Log("[Ashcombe] Duplicate report:\n" + string.Join("\n", lines));
        }

        static Dictionary<string, string> Map(GameObject root)
        {
            var d = new Dictionary<string, string>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                string path = AnimationUtility.CalculateTransformPath(t, root.transform);
                string key = path;
                for (int n = 2; d.ContainsKey(key); n++) key = path + "#" + n;
                Vector3 p = t.localPosition, e = t.localEulerAngles, s = t.localScale;
                d[key] = $"p({p.x:F2},{p.y:F2},{p.z:F2}) r{e.y:F0} s({s.x:F2},{s.y:F2},{s.z:F2}) {(t.gameObject.activeSelf ? "on" : "off")}";
            }
            return d;
        }
    }
}
