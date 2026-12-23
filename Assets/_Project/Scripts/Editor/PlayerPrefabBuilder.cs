using UnityEditor;
using UnityEngine;

namespace Ashcombe.Editor
{
    /// <summary>
    /// Saves the first-person player (same setup as the test scenes) as
    /// Assets/_Project/Prefabs/Player.prefab, ready to drop into any level.
    /// The prefab contains its own Main Camera + AudioListener: remove the scene's old camera.
    /// </summary>
    public static class PlayerPrefabBuilder
    {
        const string k_PrefabPath = "Assets/_Project/Prefabs/Player.prefab";

        [MenuItem("Ashcombe/Create Player Prefab")]
        public static void Build()
        {
            var temp = TestSceneBuilder.BuildPlayer(Vector3.zero);
            try
            {
                var prefab = PrefabUtility.SaveAsPrefabAsset(temp, k_PrefabPath, out bool ok);
                if (ok)
                {
                    Debug.Log($"[Ashcombe] Player prefab saved to {k_PrefabPath}.");
                    EditorGUIUtility.PingObject(prefab);
                }
                else
                {
                    Debug.LogError($"[Ashcombe] Failed to save {k_PrefabPath}.");
                }
            }
            finally
            {
                Object.DestroyImmediate(temp);
            }
        }
    }
}
