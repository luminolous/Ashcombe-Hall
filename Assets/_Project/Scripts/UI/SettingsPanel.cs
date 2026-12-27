using System;
using Ashcombe.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ashcombe.UI
{
    /// <summary>
    /// Binds a <c>SettingsPanel.uxml</c> instance to <see cref="GameSettings"/> (used by the main menu and the pause
    /// menu). Changes apply at once; Back saves and calls <c>onBack</c>.
    /// </summary>
    public class SettingsPanel
    {
        readonly VisualElement m_Root;
        readonly Slider m_Music, m_Sfx, m_Mouse, m_Brightness, m_MicSens;
        readonly Label m_MusicValue, m_SfxValue, m_MouseValue, m_BrightnessValue, m_MicSensValue;
        readonly Toggle m_Fullscreen;

        public VisualElement Root => m_Root;

        public SettingsPanel(VisualElement root, Action onBack)
        {
            m_Root = root;
            m_Music = root.Q<Slider>("settings-music");
            m_Sfx = root.Q<Slider>("settings-sfx");
            m_Mouse = root.Q<Slider>("settings-mouse");
            m_Brightness = root.Q<Slider>("settings-brightness");
            m_MusicValue = root.Q<Label>("settings-music-value");
            m_SfxValue = root.Q<Label>("settings-sfx-value");
            m_MouseValue = root.Q<Label>("settings-mouse-value");
            m_BrightnessValue = root.Q<Label>("settings-brightness-value");
            m_Fullscreen = root.Q<Toggle>("settings-fullscreen");
            m_MicSens = root.Q<Slider>("settings-mic-sens");
            m_MicSensValue = root.Q<Label>("settings-mic-sens-value");

            m_Music.RegisterValueChangedCallback(e => { GameSettings.MusicVolume = e.newValue; Refresh(); });
            m_Sfx.RegisterValueChangedCallback(e => { GameSettings.SfxVolume = e.newValue; Refresh(); });
            m_Mouse.RegisterValueChangedCallback(e => { GameSettings.MouseSensitivity = e.newValue; Refresh(); });
            m_Brightness.RegisterValueChangedCallback(e => { GameSettings.Brightness = e.newValue; Refresh(); });
            m_Fullscreen.RegisterValueChangedCallback(e => GameSettings.Fullscreen = e.newValue);
            if (m_MicSens != null) m_MicSens.RegisterValueChangedCallback(e => { GameSettings.MicSensitivity = e.newValue; Refresh(); });
            root.Q<Button>("settings-reset").clicked += () => { GameSettings.ResetToDefaults(); Refresh(); };
            root.Q<Button>("settings-back").clicked += () =>
            {
                GameSettings.Save();
                onBack?.Invoke();
            };
            Refresh();
        }

        /// <summary>Show the stored values (call when the panel opens).</summary>
        public void Refresh()
        {
            m_Music.SetValueWithoutNotify(GameSettings.MusicVolume);
            m_Sfx.SetValueWithoutNotify(GameSettings.SfxVolume);
            m_Mouse.SetValueWithoutNotify(GameSettings.MouseSensitivity);
            m_Brightness.SetValueWithoutNotify(GameSettings.Brightness);
            m_Fullscreen.SetValueWithoutNotify(GameSettings.Fullscreen);
            if (m_MicSens != null) m_MicSens.SetValueWithoutNotify(GameSettings.MicSensitivity);
            if (m_MicSensValue != null) m_MicSensValue.text = GameSettings.MicSensitivity.ToString("0.0") + "x";
            m_MusicValue.text = Mathf.RoundToInt(GameSettings.MusicVolume * 100f) + "%";
            m_SfxValue.text = Mathf.RoundToInt(GameSettings.SfxVolume * 100f) + "%";
            m_MouseValue.text = GameSettings.MouseSensitivity.ToString("0.0") + "x";
            int b = Mathf.RoundToInt(GameSettings.Brightness * 100f);
            m_BrightnessValue.text = b > 0 ? "+" + b : b.ToString();
        }
    }
}
