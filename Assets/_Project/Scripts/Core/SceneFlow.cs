using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ashcombe.Core
{
    /// <summary>Scene names and the ways between them: main menu ↔ Ashcombe Hall, quitting.</summary>
    public static class SceneFlow
    {
        public const string MenuScene = "MainMenu";
        public const string GameScene = "Ashcombe";

        public static bool CanLoad(string scene) => Application.CanStreamedLevelBeLoaded(scene);

        /// <summary>Leave the game for the main menu (game over, ending, pause). Progress is dropped.</summary>
        public static void ToMainMenu()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Checkpoint.Clear();
            if (CanLoad(MenuScene)) SceneManager.LoadScene(MenuScene);
            else QuitGame(); // menu not in the build (test scenes)
        }

        public static void QuitGame()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Checkpoint.Clear();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
