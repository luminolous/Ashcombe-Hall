using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Ashcombe.Core
{
    /// <summary>
    /// Applies <see cref="GameSettings"/> brightness (a global post-exposure Volume) and fullscreen in every scene.
    /// Created automatically at startup and kept across scene loads; nothing to place in a scene.
    /// </summary>
    public class DisplaySettings : MonoBehaviour
    {
        static DisplaySettings s_Instance;

        ColorAdjustments m_Adjust;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (s_Instance != null) return;
            var go = new GameObject("Display Settings");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<DisplaySettings>();
        }

        void Awake()
        {
            var volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Brightness (runtime)";
            m_Adjust = profile.Add<ColorAdjustments>(true);
            m_Adjust.active = true;
            volume.sharedProfile = profile;

            GameSettings.Changed += Apply;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Apply();
            EnablePostProcessing();
        }

        void OnDestroy()
        {
            GameSettings.Changed -= Apply;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (s_Instance == this) s_Instance = null;
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode) => EnablePostProcessing();

        void Apply()
        {
            m_Adjust.postExposure.Override(GameSettings.PostExposure);
            var mode = GameSettings.Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            if (!Application.isEditor && Screen.fullScreenMode != mode) Screen.fullScreenMode = mode;
        }

        /// <summary>The exposure only shows on cameras that render post processing.</summary>
        static void EnablePostProcessing()
        {
            foreach (var cam in FindObjectsByType<Camera>(FindObjectsSortMode.None))
            {
                var data = cam.GetUniversalAdditionalCameraData();
                if (data != null && data.renderType == CameraRenderType.Base) data.renderPostProcessing = true;
            }
        }

        /// <summary>For tests: the exposure currently applied.</summary>
        public static float AppliedExposure => s_Instance != null ? s_Instance.m_Adjust.postExposure.value : 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_Instance = null;
    }
}
