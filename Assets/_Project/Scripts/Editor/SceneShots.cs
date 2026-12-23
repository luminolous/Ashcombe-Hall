using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Ashcombe.Editor
{
    /// <summary>
    /// Diagnostic: renders a menu scene (3D backdrop + its canvases) to PNGs without saving anything.
    /// Batch args: -scene &lt;path&gt; -out &lt;dir&gt; [-show "Name,Name"] [-hide "Name,Name"] [-tag label].
    /// </summary>
    public static class SceneShots
    {
        public static void RunBatch()
        {
            string scenePath = Arg("-scene"), outDir = Arg("-out") ?? "Temp/Shots", tag = Arg("-tag") ?? "shot";
            var scene = EditorSceneManager.OpenScene(scenePath);
            var all = Resources.FindObjectsOfTypeAll<Transform>().Where(t => t.gameObject.scene == scene).ToList();
            foreach (var n in Split(Arg("-show")))
                foreach (var t in all.Where(t => t.name == n)) t.gameObject.SetActive(true);
            foreach (var n in Split(Arg("-hide")))
                foreach (var t in all.Where(t => t.name == n)) t.gameObject.SetActive(false);

            var cam = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).FirstOrDefault();
            if (cam == null) cam = new GameObject("Shot Camera").AddComponent<Camera>();
            var rt = new RenderTexture(1920, 1080, 24);
            cam.targetTexture = rt;
            cam.aspect = 1920f / 1080f;
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.isRootCanvas))
            {
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = cam;
                c.planeDistance = cam.nearClipPlane + 0.5f;
            }
            Canvas.ForceUpdateCanvases();
            cam.Render();
            Canvas.ForceUpdateCanvases();
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            tex.Apply();
            Directory.CreateDirectory(outDir);
            File.WriteAllBytes(Path.Combine(outDir, tag + ".png"), tex.EncodeToPNG());
            Debug.Log("[Ashcombe] Shot saved: " + Path.Combine(outDir, tag + ".png"));
        }

        static string[] Split(string s) => string.IsNullOrEmpty(s) ? new string[0] : s.Split(',');

        static string Arg(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
