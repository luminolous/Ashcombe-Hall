using Ashcombe.Player;
using Ashcombe.Puzzles;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Ashcombe.UI
{
    /// <summary>
    /// Keypad for a <see cref="CodeLock"/> (mouse or number keys, Enter / Backspace / Esc). The house does not stop
    /// while you type: enemies keep moving.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class KeypadScreen : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }

        VisualElement m_Root;
        Label m_Display;
        CodeLock m_Lock;
        string m_Entry = "";

        void OnEnable()
        {
            var doc = GetComponent<UIDocument>().rootVisualElement;
            m_Root = doc.Q("keypad");
            m_Display = doc.Q<Label>("keypad-display");
            for (int i = 0; i <= 9; i++)
            {
                int d = i;
                doc.Q<Button>($"key-{i}").clicked += () => Type(d);
            }
            doc.Q<Button>("key-clear").clicked += Clear;
            doc.Q<Button>("key-enter").clicked += Enter;
            m_Root.style.display = DisplayStyle.None;
            CodeLock.KeypadRequested += Open;
        }

        void OnDisable()
        {
            CodeLock.KeypadRequested -= Open;
            if (IsOpen) Close();
        }

        void Open(CodeLock codeLock)
        {
            var player = PlayerController.Instance;
            if (player == null || player.InputLocked) return;
            m_Lock = codeLock;
            m_Entry = "";
            Refresh();
            IsOpen = true;
            player.InputLocked = true;
            PlayerController.LockCursor(false);
            m_Root.style.display = DisplayStyle.Flex;
        }

        void Close()
        {
            IsOpen = false;
            m_Root.style.display = DisplayStyle.None;
            var player = PlayerController.Instance;
            if (player != null)
            {
                var health = player.GetComponent<PlayerHealth>();
                if (health == null || !health.IsDead)
                {
                    player.InputLocked = false;
                    PlayerController.LockCursor(true);
                }
            }
        }

        void Update()
        {
            if (!IsOpen) return;
            var player = PlayerController.Instance;
            var health = player != null ? player.GetComponent<PlayerHealth>() : null;
            if (player == null || (health != null && health.IsDead)) { Close(); return; }

            var kb = Keyboard.current;
            if (kb == null) return;
            for (int i = 0; i <= 9; i++)
                if (kb[DigitKey(i)].wasPressedThisFrame || kb[(Key)((int)Key.Numpad0 + i)].wasPressedThisFrame) Type(i);
            if (kb.backspaceKey.wasPressedThisFrame) Clear();
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) Enter();
            if (kb.escapeKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame) Close();
        }

        /// <summary>Top-row key of a digit. The Key enum runs Digit1..Digit9, Digit0 (then LeftShift), unlike the numpad.</summary>
        static Key DigitKey(int digit) => digit == 0 ? Key.Digit0 : (Key)((int)Key.Digit1 + digit - 1);

        void Type(int digit)
        {
            if (m_Lock == null || m_Entry.Length >= m_Lock.digits) return;
            m_Entry += digit.ToString();
            Refresh();
        }

        void Clear()
        {
            m_Entry = "";
            Refresh();
        }

        void Enter()
        {
            if (m_Lock == null || m_Entry.Length < m_Lock.digits) return;
            if (m_Lock.Submit(m_Entry))
            {
                var door = m_Lock.Door;
                Close();
                if (Ashcombe.Core.CutsceneDirector.Instance != null && door != null)
                    Ashcombe.Core.CutsceneDirector.Instance.PlayRitualDoorUnlock(door);
            }
            else Clear();
        }

        void Refresh()
        {
            int n = m_Lock != null ? m_Lock.digits : 4;
            m_Display.text = string.Join(" ", m_Entry.PadRight(n, '_').ToCharArray());
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => IsOpen = false;
    }
}
