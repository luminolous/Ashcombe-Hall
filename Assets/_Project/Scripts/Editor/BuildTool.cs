using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Ashcombe.Editor
{
    /// <summary>
    /// The Windows app: name "Ashcombe Hall - Midnight Adieu" by "Ashcombe Hall Team", the logo as icon and on the
    /// splash, and a one-click build into <c>Builds/Ashcombe Hall - Midnight Adieu/</c> (outside Assets; ignored by
    /// Plastic). Building again replaces it (older builds are deleted), so an update is: build, zip the folder, share.
    /// </summary>
    public static class BuildTool
    {
        public const string Company = "Ashcombe Hall Team";
        public const string Product = "Ashcombe Hall - Midnight Adieu"; // the game is "Ashcombe Hall: Midnight Adieu" (no ':' in Windows file names)
        public const string OutputDir = "Builds/" + Product;
        const string k_Icon = "Assets/_Project/Art/Icon/AshcombeIcon.png";
        const string k_Splash = "Assets/_Project/Art/Icon/SplashLogo.png";

        public static string ExePath => Path.Combine(Directory.GetCurrentDirectory(), OutputDir, Product + ".exe");

        [MenuItem("Ashcombe/Apply Game Identity (name, icon, splash)")]
        public static void ApplyIdentity()
        {
            // Icon (square, transparent) and splash logo (sprite).
            var icon = (TextureImporter)AssetImporter.GetAtPath(k_Icon);
            if (icon != null)
            {
                icon.textureType = TextureImporterType.Default;
                icon.alphaIsTransparency = true;
                icon.mipmapEnabled = false;
                icon.textureCompression = TextureImporterCompression.Uncompressed;
                icon.SaveAndReimport();
            }
            var splash = (TextureImporter)AssetImporter.GetAtPath(k_Splash);
            if (splash != null)
            {
                splash.textureType = TextureImporterType.Sprite;
                splash.spriteImportMode = SpriteImportMode.Single;
                splash.alphaIsTransparency = true;
                splash.mipmapEnabled = false;
                splash.SaveAndReimport();
            }

            PlayerSettings.companyName = Company;
            PlayerSettings.productName = Product;
            if (string.IsNullOrEmpty(PlayerSettings.bundleVersion) || PlayerSettings.bundleVersion == "0.1")
                PlayerSettings.bundleVersion = "1.0";

            var iconTex = AssetDatabase.LoadAssetAtPath<Texture2D>(k_Icon);
            if (iconTex != null)
            {
                PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { iconTex }, IconKind.Any);
                int n = PlayerSettings.GetIconSizes(NamedBuildTarget.Standalone, IconKind.Any).Length;
                PlayerSettings.SetIcons(NamedBuildTarget.Standalone, Enumerable.Repeat(iconTex, n).ToArray(), IconKind.Any);
            }

            var logo = AssetDatabase.LoadAssetAtPath<Sprite>(k_Splash);
            PlayerSettings.SplashScreen.show = true; // the free licence always shows "Made with Unity"; our logo follows it
            PlayerSettings.SplashScreen.backgroundColor = Color.black;
            PlayerSettings.SplashScreen.unityLogoStyle = PlayerSettings.SplashScreen.UnityLogoStyle.LightOnDark;
            PlayerSettings.SplashScreen.drawMode = PlayerSettings.SplashScreen.DrawMode.AllSequential;
            if (logo != null) PlayerSettings.SplashScreen.logos = new[] { PlayerSettings.SplashScreenLogo.Create(2.5f, logo) };

            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = false;
            AssetDatabase.SaveAssets();
            Debug.Log($"[Ashcombe] Identity: {Company} / {Product} {PlayerSettings.bundleVersion}, icon {(iconTex != null ? "set" : "MISSING")}, splash logo {(logo != null ? "set" : "MISSING")}.");
        }

        [MenuItem("Ashcombe/Build Windows (.exe)")]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (Build()) EditorUtility.RevealInFinder(ExePath);
        }

        /// <summary>Batch: identity + build. Optional <c>-version 1.1</c>.</summary>
        public static void BuildBatch()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-version");
            if (i >= 0 && i + 1 < args.Length) PlayerSettings.bundleVersion = args[i + 1];
            if (!Build()) EditorApplication.Exit(1);
        }

        public static bool Build()
        {
            ApplyIdentity();
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            string dir = Path.GetDirectoryName(ExePath);
            // Only one build on disk (owner, 2026-10-26): every older build in Builds/, also under an earlier name, goes first.
            string builds = Path.GetDirectoryName(dir);
            if (Directory.Exists(builds))
                foreach (var old in Directory.GetDirectories(builds)) Directory.Delete(old, true);
            Directory.CreateDirectory(dir);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = ExePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            });
            var s = report.summary;
            // Debug symbols the player never needs: keep the shared folder clean.
            foreach (var junk in Directory.GetDirectories(dir, "*_DoNotShip")) Directory.Delete(junk, true);
            long bytes = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
            Debug.Log($"[Ashcombe] Build {s.result}: {ExePath} | scenes [{string.Join(", ", scenes.Select(Path.GetFileNameWithoutExtension))}] | " +
                      $"{bytes / (1024f * 1024f):0} MB on disk | {s.totalErrors} error(s), {s.totalWarnings} warning(s) | {s.totalTime.TotalMinutes:0.0} min");
            return s.result == BuildResult.Succeeded;
        }
    }
}
