using Ashcombe.Core;
using UnityEngine;

namespace Ashcombe.Editor
{
    /// <summary>One-off (2026-10-25): screenshot tests left per-difficulty gallery marks in the editor's PlayerPrefs. Removes them all.</summary>
    public static class GalleryCleanup
    {
        public static void ClearDifficultyMarksBatch()
        {
            int n = 0;
            foreach (Ending e in System.Enum.GetValues(typeof(Ending)))
            foreach (Difficulty d in System.Enum.GetValues(typeof(Difficulty)))
            {
                string key = Ashcombe.UI.EndingScreen.PrefKey(e, d);
                if (!PlayerPrefs.HasKey(key)) continue;
                PlayerPrefs.DeleteKey(key);
                n++;
            }
            PlayerPrefs.Save();
            Debug.Log($"[Ashcombe] Gallery: {n} per-difficulty mark(s) left by tests removed.");
        }
    }
}
