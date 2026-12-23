using Ashcombe.Core;
using Ashcombe.Player;
using Ashcombe.Puzzles;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Ashcombe.UI
{
    /// <summary>
    /// The choice in the circle with the Book (Story Bible): read the final page aloud (always), unmake the Book
    /// (only with all five notes and the sigils in order), or step away (= keep the Book: the Escape path).
    /// The house keeps moving while you decide.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class AltarChoiceScreen : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }

        VisualElement m_Root;
        Button m_Unmake;
        SigilCircle m_Circle;

        void OnEnable()
        {
            var doc = GetComponent<UIDocument>().rootVisualElement;
            m_Root = doc.Q("altar-choice");
            var read = doc.Q<Button>("choice-read");
            m_Unmake = doc.Q<Button>("choice-unmake");
            var leave = doc.Q<Button>("choice-leave");
            read.text = StoryText.ChoiceRead;
            m_Unmake.text = StoryText.ChoiceUnmake;
            leave.text = StoryText.ChoiceLeave;
            read.clicked += () => { var c = m_Circle; Close(); if (c != null) c.ChooseRead(); };
            m_Unmake.clicked += () =>
            {
                var c = m_Circle;
                Close();
                if (c == null) return;
                if (CutsceneDirector.Instance != null) CutsceneDirector.Instance.PlayUnmakeLiber(() => c.ChooseUnmake());
                else c.ChooseUnmake();
            };
            leave.clicked += Close;
            m_Root.style.display = DisplayStyle.None;
            SigilCircle.ChoiceRequested += Open;
        }

        void OnDisable()
        {
            SigilCircle.ChoiceRequested -= Open;
            if (IsOpen) Close();
        }

        void Open(SigilCircle circle)
        {
            var player = PlayerController.Instance;
            if (player == null || player.InputLocked) return;
            m_Circle = circle;
            m_Unmake.style.display = SigilCircle.CanUnmake(GameState.Instance) ? DisplayStyle.Flex : DisplayStyle.None;
            IsOpen = true;
            player.InputLocked = true;
            PlayerController.LockCursor(false);
            m_Root.style.display = DisplayStyle.Flex;
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            m_Root.style.display = DisplayStyle.None;
            var player = PlayerController.Instance;
            var health = player != null ? player.GetComponent<PlayerHealth>() : null;
            if (player != null && (health == null || !health.IsDead))
            {
                player.InputLocked = false;
                PlayerController.LockCursor(true);
            }
        }

        void Update()
        {
            if (!IsOpen) return;
            var player = PlayerController.Instance;
            var health = player != null ? player.GetComponent<PlayerHealth>() : null;
            if (player == null || (health != null && health.IsDead)) { Close(); return; }
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) Close();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => IsOpen = false;
    }
}
