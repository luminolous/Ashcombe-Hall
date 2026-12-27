using System;
using UnityEngine;

namespace Ashcombe.Core
{
    /// <summary>
    /// Player options (Settings in the main menu and the pause menu), kept in PlayerPrefs:
    /// music / SFX volume, mouse sensitivity, brightness and fullscreen. Systems read these values and listen to
    /// <see cref="Changed"/> (GameAudio, PlayerController, <see cref="DisplaySettings"/>).
    /// </summary>
    public static class GameSettings
    {
        const string k_Prefix = "Ashcombe.Settings.";

        public const float MinMouse = 0.25f, MaxMouse = 3f;
        public const float MinMicSens = 1f, MaxMicSens = 2.5f;

        public static event Action Changed;

        static bool s_Loaded;
        static float s_Music, s_Sfx, s_Mouse, s_Brightness, s_MicSensitivity;
        static bool s_Fullscreen;

        /// <summary>0..1, multiplies the menu and ending music.</summary>
        public static float MusicVolume { get { Load(); return s_Music; } set => Set(ref s_Music, Mathf.Clamp01(value), "Music"); }

        /// <summary>0..1, multiplies every sound effect and the ambience.</summary>
        public static float SfxVolume { get { Load(); return s_Sfx; } set => Set(ref s_Sfx, Mathf.Clamp01(value), "Sfx"); }

        /// <summary>Multiplier on the player's look speed (1 = default).</summary>
        public static float MouseSensitivity { get { Load(); return s_Mouse; } set => Set(ref s_Mouse, Mathf.Clamp(value, MinMouse, MaxMouse), "Mouse"); }

        /// <summary>-1..1 (0 = as authored). Applied as post exposure by <see cref="DisplaySettings"/>.</summary>
        public static float Brightness { get { Load(); return s_Brightness; } set => Set(ref s_Brightness, Mathf.Clamp(value, -1f, 1f), "Brightness"); }

        public static bool Fullscreen
        {
            get { Load(); return s_Fullscreen; }
            set
            {
                Load();
                if (s_Fullscreen == value) return;
                s_Fullscreen = value;
                PlayerPrefs.SetInt(k_Prefix + "Fullscreen", value ? 1 : 0);
                Changed?.Invoke();
            }
        }

        /// <summary>Multiplier on microphone input gain while hiding (1.0x–2.5x; cannot be lowered below 1.0x).</summary>
        public static float MicSensitivity
        {
            get { Load(); return s_MicSensitivity; }
            set => Set(ref s_MicSensitivity, Mathf.Clamp(value, MinMicSens, MaxMicSens), "MicSensitivity");
        }

        /// <summary>Exposure in EV for the brightness slider (-1..+1 → -1.2..+1.5 EV).</summary>
        public static float PostExposure => Brightness < 0f ? Brightness * 1.2f : Brightness * 1.5f;

        public static void Save() => PlayerPrefs.Save();

        public static void ResetToDefaults()
        {
            foreach (var k in new[] { "Music", "Sfx", "Mouse", "Brightness", "Fullscreen", "MicSensitivity" })
                PlayerPrefs.DeleteKey(k_Prefix + k);
            s_Loaded = false;
            Load();
            Changed?.Invoke();
        }

        static void Load()
        {
            if (s_Loaded) return;
            s_Loaded = true;
            s_Music = PlayerPrefs.GetFloat(k_Prefix + "Music", 0.8f);
            s_Sfx = PlayerPrefs.GetFloat(k_Prefix + "Sfx", 1f);
            s_Mouse = PlayerPrefs.GetFloat(k_Prefix + "Mouse", 1f);
            s_Brightness = PlayerPrefs.GetFloat(k_Prefix + "Brightness", 0f);
            s_Fullscreen = PlayerPrefs.GetInt(k_Prefix + "Fullscreen", 1) == 1;
            s_MicSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(k_Prefix + "MicSensitivity", 1f), MinMicSens, MaxMicSens);
        }

        static void Set(ref float field, float value, string key)
        {
            Load();
            if (Mathf.Approximately(field, value)) return;
            field = value;
            PlayerPrefs.SetFloat(k_Prefix + key, value);
            Changed?.Invoke();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Changed = null;
            s_Loaded = false;
        }
    }
}
