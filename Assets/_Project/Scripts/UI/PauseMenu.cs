using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Ashcombe.UI
{
    /// <summary>
    /// Pause menu ([Esc] / pad Start, <c>pause</c> in GameHUD.uxml): Resume, Settings, Main Menu, Quit. Stops time
    /// and the world's sounds. Esc first closes whatever screen is open (journal, keypad, altar); it only pauses
    /// when nothing else is using the input.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class PauseMenu : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }

        VisualElement m_Root, m_Main;
        SettingsPanel m_Settings;
        bool m_LockedLastFrame, m_InSettings;
        float m_TimeScale = 1f;

        void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            m_Root = root.Q("pause");
            if (m_Root == null) { enabled = false; return; }
            m_Main = m_Root.Q("pause-main");
            m_Root.Q<Button>("pause-resume").clicked += Resume;
            m_Root.Q<Button>("pause-settings").clicked += () => ShowSettings(true);
            m_Root.Q<Button>("pause-menu").clicked += () => { Close(); SceneFlow.ToMainMenu(); };
            m_Root.Q<Button>("pause-quit").clicked += SceneFlow.QuitGame;
            m_Settings = new SettingsPanel(m_Root.Q("settings-panel"), () => ShowSettings(false));
            m_Root.style.display = DisplayStyle.None;
            PlayerController.PauseMenuPresent = true;
        }

        void OnDisable()
        {
            PlayerController.PauseMenuPresent = false;
            if (IsOpen) Close();
        }

        void Update()
        {
            bool esc = (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                       || (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame);
            var player = PlayerController.Instance;

            if (IsOpen)
            {
                if (esc)
                {
                    if (m_InSettings) ShowSettings(false);
                    else Resume();
                }
                return;
            }

            // A screen that closed on this same Esc (journal, keypad, altar, reunion) still counts as busy.
            bool locked = player == null || player.InputLocked || CutsceneDirector.IsPlaying || EleanorReunionScreen.IsOpen;
            bool busy = locked || m_LockedLastFrame || EndingScreen.IsShowing || EndingScreen.TruthCardShowing
                        || PlayerHealth.Of(player.gameObject).IsDead;
            m_LockedLastFrame = locked;
            if (esc && !busy) Open();
        }

        public void Open()
        {
            var player = PlayerController.Instance;
            if (IsOpen || player == null) return;
            IsOpen = true;
            m_TimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            player.InputLocked = true;
            PlayerController.LockCursor(false);
            ShowSettings(false);
            m_Root.style.display = DisplayStyle.Flex;
        }

        public void Resume()
        {
            if (!IsOpen) return;
            Close();
            var player = PlayerController.Instance;
            if (player != null)
            {
                player.InputLocked = false;
                PlayerController.LockCursor(true);
            }
            m_LockedLastFrame = true; // the Esc that closed us must not reopen us
        }

        void Close()
        {
            IsOpen = false;
            GameSettings.Save();
            Time.timeScale = m_TimeScale;
            AudioListener.pause = false;
            if (m_Root != null) m_Root.style.display = DisplayStyle.None;
        }

        void ShowSettings(bool show)
        {
            m_InSettings = show;
            m_Main.style.display = show ? DisplayStyle.None : DisplayStyle.Flex;
            m_Settings.Root.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (show) m_Settings.Refresh();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => IsOpen = false;
    }
}
