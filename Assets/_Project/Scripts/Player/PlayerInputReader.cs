using UnityEngine;
using UnityEngine.InputSystem;

namespace Ashcombe.Player
{
    /// <summary>
    /// Owns the player's input actions. Bindings are built in code so the component
    /// works with zero inspector setup and does not touch the shared .inputactions asset.
    /// </summary>
    public class PlayerInputReader : MonoBehaviour
    {
        InputAction m_Move;
        InputAction m_LookMouse;
        InputAction m_LookStick;
        InputAction m_Sprint;
        InputAction m_Jump;
        InputAction m_Crouch;
        InputAction m_Interact;
        InputAction m_Throw;
        InputAction m_Drop;
        InputAction m_Pause;
        InputAction m_Journal;
        InputAction m_Slot1, m_Slot2, m_Slot3, m_Flashlight, m_Inventory;

        public Vector2 Move => m_Move.ReadValue<Vector2>();
        /// <summary>Mouse delta in pixels this frame.</summary>
        public Vector2 LookMouse => m_LookMouse.ReadValue<Vector2>();
        /// <summary>Gamepad right stick, -1..1 (rate, multiply by deltaTime).</summary>
        public Vector2 LookStick => m_LookStick.ReadValue<Vector2>();
        public bool SprintHeld => m_Sprint.IsPressed();
        public bool JumpPressed => m_Jump.WasPressedThisFrame();
        public bool CrouchPressed => m_Crouch.WasPressedThisFrame();
        public bool InteractPressed => m_Interact.WasPressedThisFrame();
        public bool ThrowPressed => m_Throw.WasPressedThisFrame();
        public bool DropPressed => m_Drop.WasPressedThisFrame();
        public bool PausePressed => m_Pause.WasPressedThisFrame();
        public bool JournalPressed => m_Journal.WasPressedThisFrame();
        /// <summary>1 / 2 / 3: hold the key, the flashlight, the throwable (0 = none this frame).</summary>
        public int SlotPressed => m_Slot1.WasPressedThisFrame() ? 1 : m_Slot2.WasPressedThisFrame() ? 2 : m_Slot3.WasPressedThisFrame() ? 3 : 0;
        public bool FlashlightPressed => m_Flashlight.WasPressedThisFrame();
        public bool InventoryPressed => m_Inventory.WasPressedThisFrame();

        void Awake()
        {
            m_Move = new InputAction("Move", InputActionType.Value);
            m_Move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            m_Move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            m_Move.AddBinding("<Gamepad>/leftStick");

            m_LookMouse = new InputAction("LookMouse", InputActionType.Value, "<Mouse>/delta");
            m_LookStick = new InputAction("LookStick", InputActionType.Value, "<Gamepad>/rightStick");

            m_Sprint = new InputAction("Sprint", InputActionType.Button);
            m_Sprint.AddBinding("<Keyboard>/leftShift");
            m_Sprint.AddBinding("<Gamepad>/leftStickPress");

            m_Jump = new InputAction("Jump", InputActionType.Button);
            m_Jump.AddBinding("<Keyboard>/space");
            m_Jump.AddBinding("<Gamepad>/buttonWest");

            m_Crouch = new InputAction("Crouch", InputActionType.Button);
            m_Crouch.AddBinding("<Keyboard>/c");
            m_Crouch.AddBinding("<Keyboard>/leftCtrl");
            m_Crouch.AddBinding("<Gamepad>/buttonEast");

            m_Interact = new InputAction("Interact", InputActionType.Button);
            m_Interact.AddBinding("<Keyboard>/e");
            m_Interact.AddBinding("<Gamepad>/buttonSouth");

            m_Throw = new InputAction("Throw", InputActionType.Button);
            m_Throw.AddBinding("<Mouse>/leftButton");
            m_Throw.AddBinding("<Gamepad>/rightTrigger");

            m_Drop = new InputAction("Drop", InputActionType.Button);
            m_Drop.AddBinding("<Keyboard>/q");
            m_Drop.AddBinding("<Gamepad>/buttonNorth");

            m_Journal = new InputAction("Journal", InputActionType.Button);
            m_Journal.AddBinding("<Keyboard>/tab");
            m_Journal.AddBinding("<Gamepad>/select");

            m_Slot1 = new InputAction("Slot1", InputActionType.Button, "<Keyboard>/1");
            m_Slot1.AddBinding("<Gamepad>/dpad/left");
            m_Slot2 = new InputAction("Slot2", InputActionType.Button, "<Keyboard>/2");
            m_Slot2.AddBinding("<Gamepad>/dpad/up");
            m_Slot3 = new InputAction("Slot3", InputActionType.Button, "<Keyboard>/3");
            m_Slot3.AddBinding("<Gamepad>/dpad/right");
            m_Flashlight = new InputAction("Flashlight", InputActionType.Button, "<Keyboard>/f");
            m_Flashlight.AddBinding("<Gamepad>/leftShoulder");
            m_Inventory = new InputAction("Inventory", InputActionType.Button, "<Keyboard>/r");
            m_Inventory.AddBinding("<Gamepad>/dpad/down");

            m_Pause = new InputAction("Pause", InputActionType.Button);
            m_Pause.AddBinding("<Keyboard>/escape");
            m_Pause.AddBinding("<Gamepad>/start");
        }

        InputAction[] All => new[] { m_Move, m_LookMouse, m_LookStick, m_Sprint, m_Jump, m_Crouch, m_Interact, m_Throw, m_Drop, m_Pause, m_Journal,
            m_Slot1, m_Slot2, m_Slot3, m_Flashlight, m_Inventory };

        void OnEnable()
        {
            foreach (var a in All) a.Enable();
        }

        void OnDisable()
        {
            foreach (var a in All) a.Disable();
        }

        void OnDestroy()
        {
            foreach (var a in All) a.Dispose();
        }
    }
}
