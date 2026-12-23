using Ashcombe.Player;
using Ashcombe.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ashcombe.UI
{
    /// <summary>
    /// [R] Inventory (owner, 2026-10-26): the three at-hand slots (key, flashlight, throwable) and the bag of four.
    /// The house keeps moving while it is open (only the player stands still). Right-click a bag item to use it (a
    /// battery fills the flashlight, a key takes the key slot, the card opens in the journal); left-click an at-hand
    /// slot to hold it. [R] / [Esc] closes.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class InventoryScreen : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }

        VisualElement m_Root, m_Hand, m_Bag;
        Label m_Info;
        PlayerInventory m_Inventory;
        bool m_OpenedThisFrame;

        void OnEnable()
        {
            var doc = GetComponent<UIDocument>().rootVisualElement;
            m_Root = doc.Q("inventory-screen");
            m_Hand = doc.Q("inv-hand");
            m_Bag = doc.Q("inv-bag");
            m_Info = doc.Q<Label>("inv-info");
            if (m_Root != null) m_Root.style.display = DisplayStyle.None;
        }

        void OnDisable()
        {
            if (IsOpen) Close();
        }

        void Update()
        {
            if (m_Root == null) return;
            var player = PlayerController.Instance;
            if (player == null) return;
            var input = player.GetComponent<PlayerInputReader>();
            if (input == null) return;
            if (m_Inventory == null)
            {
                m_Inventory = PlayerInventory.Of(player.gameObject);
                m_Inventory.Changed += Rebuild;
            }

            if (IsOpen)
            {
                if (!m_OpenedThisFrame && (input.InventoryPressed || input.PausePressed || PlayerHealth.Of(player.gameObject).IsDead)) Close();
                m_OpenedThisFrame = false;
                return;
            }
            if (input.InventoryPressed && !player.InputLocked && !player.IsHidden && !PlayerHealth.Of(player.gameObject).IsDead) Open();
        }

        void OnDestroy()
        {
            if (m_Inventory != null) m_Inventory.Changed -= Rebuild;
        }

        public void Open()
        {
            var player = PlayerController.Instance;
            if (player == null || IsOpen) return;
            if (m_Inventory == null)
            {
                m_Inventory = PlayerInventory.Of(player.gameObject);
                m_Inventory.Changed += Rebuild;
            }
            IsOpen = true;
            m_OpenedThisFrame = true;
            player.InputLocked = true; // the player stands still; the house does not
            PlayerController.LockCursor(false);
            m_Root.style.display = DisplayStyle.Flex;
            m_Info.text = "";
            Rebuild();
        }

        public void Close()
        {
            IsOpen = false;
            if (m_Root != null) m_Root.style.display = DisplayStyle.None;
            var player = PlayerController.Instance;
            if (player == null) return;
            player.InputLocked = false;
            PlayerController.LockCursor(true);
        }

        void Rebuild()
        {
            if (!IsOpen || m_Inventory == null) return;
            m_Hand.Clear();
            m_Bag.Clear();
            var flashlight = m_Inventory.GetComponent<PlayerFlashlight>();
            var thrower = m_Inventory.GetComponent<PlayerThrower>();

            AddHand(Hand.Key, "1  Key", m_Inventory.KeySlot != null ? m_Inventory.KeySlot.ItemName : "",
                m_Inventory.KeySlot != null ? "Hold it at its lock to open the door." : "Empty: right-click a key in the bag.");
            AddHand(Hand.Light, "2  Flashlight", flashlight != null && flashlight.Owned ? $"Flashlight  {Mathf.RoundToInt(flashlight.Charge * 100f)}%" : "",
                flashlight != null && flashlight.Owned ? "[F] on / off. It drains only while lit. The Bound see you while it shines." : "Empty.");
            AddHand(Hand.Throw, "3  Throw", thrower != null && thrower.IsHolding ? thrower.Held.itemName : "",
                thrower != null && thrower.IsHolding ? "[LMB] throw it to draw them away. One at a time." : "Empty.");

            for (int i = 0; i < PlayerInventory.BagSize; i++)
            {
                var item = i < m_Inventory.Bag.Count ? m_Inventory.Bag[i] : null;
                var slot = Slot($"inv-bag-{i}", "", item != null ? item.Icon : null, item != null ? item.ItemName : "");
                if (item != null)
                {
                    string info = item.ItemName + " — " + item.ItemDescription;
                    slot.RegisterCallback<PointerEnterEvent>(_ => m_Info.text = info);
                    slot.RegisterCallback<PointerDownEvent>(e =>
                    {
                        if (e.button != 1) return;
                        if (item is LoreItem lore)
                        {
                            Close();
                            lore.Read();
                            return;
                        }
                        m_Inventory.UseFromBag(item);
                    });
                }
                m_Bag.Add(slot);
            }
        }

        void AddHand(Hand hand, string label, string name, string info)
        {
            var slot = Slot("inv-hand-" + hand, label, GameHUD.HandIcon(m_Inventory, hand), name);
            slot.EnableInClassList("held", m_Inventory.Active == hand);
            slot.RegisterCallback<PointerEnterEvent>(_ => m_Info.text = info);
            slot.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button == 0 && m_Inventory.Has(hand) && m_Inventory.Active != hand) m_Inventory.Select(hand);
            });
            m_Hand.Add(slot);
        }

        static VisualElement Slot(string name, string label, Texture2D icon, string itemName)
        {
            var slot = new VisualElement { name = name };
            slot.AddToClassList("inv-slot");
            var top = new Label(label) { pickingMode = PickingMode.Ignore };
            top.AddToClassList("inv-slot-label");
            slot.Add(top);
            var pic = new VisualElement { pickingMode = PickingMode.Ignore };
            pic.AddToClassList("inv-icon");
            if (icon != null) pic.style.backgroundImage = new StyleBackground(icon);
            slot.Add(pic);
            var n = new Label(itemName) { pickingMode = PickingMode.Ignore };
            n.AddToClassList("inv-name");
            slot.Add(n);
            return slot;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => IsOpen = false;
    }
}
