using System;
using System.Collections.Generic;
using System.Linq;
using Ashcombe.Core;
using Ashcombe.World;
using UnityEngine;

namespace Ashcombe.Player
{
    /// <summary>What the player holds: one at a time (owner, 2026-10-26), picked with 1 / 2 / 3.</summary>
    public enum Hand { None = 0, Key = 1, Light = 2, Throw = 3 }

    /// <summary>Something that can sit in the bag: a spare key, a battery, Eleanor's card.</summary>
    public interface IBagItem
    {
        string ItemName { get; }
        string ItemDescription { get; }
        Texture2D Icon { get; }
        string CollectId { get; }
        GameObject gameObject { get; }
    }

    /// <summary>
    /// Seven slots (owner, 2026-10-26): three "at hand" — the key slot (one key), the flashlight, one throwable — and a
    /// bag of four (spare keys, batteries, Eleanor's card). Only one of the three is held at a time (1 / 2 / 3; the
    /// same number again puts it away). A door opens only with its key in the key slot *and* in the hand. [R] opens
    /// the inventory (right-click: use a battery, put a key in the key slot). Items are the real objects.
    /// </summary>
    public class PlayerInventory : MonoBehaviour
    {
        public const int BagSize = 4;

        [Tooltip("Where a held key sits, child of the camera pivot. Created automatically if empty.")]
        public Transform keyHoldPoint;

        KeyItem m_KeySlot;
        readonly List<IBagItem> m_Bag = new List<IBagItem>();
        Transform m_BagHolder;
        PlayerController m_Player;
        PlayerThrower m_Thrower;
        PlayerFlashlight m_Flashlight;
        PlayerInputReader m_Input;

        public Hand Active { get; private set; }
        public KeyItem KeySlot => m_KeySlot;
        public IReadOnlyList<IBagItem> Bag => m_Bag;
        public bool BagFull => m_Bag.Count >= BagSize;

        /// <summary>Every key carried: the key slot first, then the bag.</summary>
        public IReadOnlyList<KeyItem> HeldKeys
        {
            get
            {
                var list = new List<KeyItem>();
                if (m_KeySlot != null) list.Add(m_KeySlot);
                list.AddRange(m_Bag.OfType<KeyItem>());
                return list;
            }
        }

        public IReadOnlyCollection<string> Keys => HeldKeys.Select(k => k.keyId).ToList();
        /// <summary>The key in the hand right now (key slot, held), or null.</summary>
        public KeyItem InHand => Active == Hand.Key ? m_KeySlot : null;

        public event Action<string> OnKeyAdded;
        /// <summary>Any change to the slots, the bag or the hand (HUD).</summary>
        public event Action Changed;

        public bool HasKey(string id) => !string.IsNullOrEmpty(id) && HeldKeys.Any(k => k.keyId == id);
        public bool KeyEquipped(string id) => !string.IsNullOrEmpty(id) && m_KeySlot != null && m_KeySlot.keyId == id;
        /// <summary>The right key in the key slot and in the hand: what a locked door needs.</summary>
        public bool HoldsKey(string id) => InHand != null && InHand.keyId == id;

        void Awake()
        {
            m_Player = GetComponent<PlayerController>();
            m_Thrower = GetComponent<PlayerThrower>();
            m_Flashlight = PlayerFlashlight.Of(gameObject); // every player has one (owned once taken from the mantel)
            m_Input = GetComponent<PlayerInputReader>();
            if (keyHoldPoint == null)
            {
                keyHoldPoint = new GameObject("KeyHoldPoint").transform;
                Transform pivot = m_Player != null && m_Player.cameraPivot != null ? m_Player.cameraPivot : transform;
                keyHoldPoint.SetParent(pivot, false);
                keyHoldPoint.localPosition = new Vector3(0.34f, -0.33f, 0.62f);
                keyHoldPoint.localRotation = Quaternion.Euler(-20f, -35f, 10f);
            }
            m_BagHolder = new GameObject("Bag").transform;
            m_BagHolder.SetParent(transform, false);
        }

        void Update()
        {
            if (m_Player == null || m_Input == null || m_Player.InputLocked || m_Player.IsHidden) return;
            int slot = m_Input.SlotPressed;
            if (slot > 0) Select((Hand)slot);
        }

        // Only what is in the hand is drawn; nothing while hidden in a wardrobe.
        void LateUpdate()
        {
            if (Active == Hand.Key && m_KeySlot == null) SetActive(Hand.None);
            if (Active == Hand.Throw && (m_Thrower == null || !m_Thrower.IsHolding)) SetActive(Hand.None);
            if (Active == Hand.Light && (m_Flashlight == null || !m_Flashlight.Owned)) SetActive(Hand.None);
            bool hidden = m_Player != null && m_Player.IsHidden;
            if (m_KeySlot != null) m_KeySlot.SetVisible(!hidden && Active == Hand.Key);
            foreach (var k in m_Bag.OfType<KeyItem>()) k.SetVisible(false);
            if (m_Thrower != null && m_Thrower.Held != null)
                foreach (var r in m_Thrower.Held.GetComponentsInChildren<Renderer>()) r.enabled = !hidden && Active == Hand.Throw;
        }

        // ---------- The hand ----------

        /// <summary>1 / 2 / 3: hold that one; the same again puts it away. An empty slot does nothing.</summary>
        public void Select(Hand hand)
        {
            if (hand == Active) hand = Hand.None;
            if (hand != Hand.None && !Has(hand)) return;
            SetActive(hand);
        }

        public bool Has(Hand hand) => hand switch
        {
            Hand.Key => m_KeySlot != null,
            Hand.Light => m_Flashlight != null && m_Flashlight.Owned,
            Hand.Throw => m_Thrower != null && m_Thrower.IsHolding,
            _ => true,
        };

        void SetActive(Hand hand)
        {
            if (Active == hand) return;
            Active = hand;
            Changed?.Invoke();
        }

        /// <summary>A newly taken at-hand item is held at once if the hand was empty.</summary>
        public void HoldIfFree(Hand hand)
        {
            if (Active == Hand.None) SetActive(hand);
            else Changed?.Invoke();
        }

        // ---------- Keys ----------

        /// <summary>Picked up from the world: the key slot if it is free, else the bag. False if there is no room.</summary>
        public bool Take(KeyItem key, bool quiet = false)
        {
            if (key == null) return false;
            if (key == m_KeySlot || m_Bag.Contains(key)) return true;
            if (m_KeySlot == null)
            {
                m_KeySlot = key;
                key.OnTaken(keyHoldPoint);
                HoldIfFree(Hand.Key);
            }
            else if (!BagFull)
            {
                m_Bag.Add(key);
                key.OnTaken(m_BagHolder);
                key.SetVisible(false);
                Changed?.Invoke();
            }
            else
            {
                if (!quiet) GameState.ShowToast("Your bag is full.");
                return false;
            }
            OnKeyAdded?.Invoke(key.keyId);
            return true;
        }

        /// <summary>Checkpoint restore: the key object with that id comes back (into the key slot if free).</summary>
        public void AddKey(string id)
        {
            if (string.IsNullOrEmpty(id) || HasKey(id)) return;
            var key = FindObjectsByType<KeyItem>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(k => k.keyId == id);
            if (key == null) return;
            key.gameObject.SetActive(true);
            Take(key, quiet: true);
        }

        /// <summary>Right-click a key in the bag: it takes the key slot, the one there goes into the bag.</summary>
        public void EquipKey(KeyItem key)
        {
            if (key == null || !m_Bag.Contains(key)) return;
            int index = m_Bag.IndexOf(key);
            m_Bag.RemoveAt(index);
            if (m_KeySlot != null)
            {
                m_Bag.Insert(index, m_KeySlot);
                m_KeySlot.OnTaken(m_BagHolder);
                m_KeySlot.SetVisible(false);
            }
            m_KeySlot = key;
            key.OnTaken(keyHoldPoint);
            Changed?.Invoke();
        }

        public void EquipKey(string id)
        {
            var key = m_Bag.OfType<KeyItem>().FirstOrDefault(k => k.keyId == id);
            if (key != null) EquipKey(key);
        }

        /// <summary>[Q] with the key in hand: it goes on the floor in front of the player.</summary>
        public bool DropInHand()
        {
            var key = InHand;
            if (key == null || m_Player == null) return false;
            m_KeySlot = null;
            key.OnDropped(DropPoint(), Quaternion.Euler(0f, m_Player.transform.eulerAngles.y + 90f, 0f));
            SetActive(Hand.None);
            Changed?.Invoke();
            return true;
        }

        /// <summary>A door took the key: it is gone for good.</summary>
        public void UseKey(string id)
        {
            if (m_KeySlot != null && m_KeySlot.keyId == id)
            {
                m_KeySlot.OnUsed();
                m_KeySlot = null;
                SetActive(Hand.None);
            }
            Changed?.Invoke();
        }

        // ---------- Bag ----------

        /// <summary>A battery, Eleanor's card... False (and a toast) when the bag is full.</summary>
        public bool PutInBag(IBagItem item, bool quiet = false)
        {
            if (item == null) return false;
            if (m_Bag.Contains(item)) return true;
            if (BagFull)
            {
                if (!quiet) GameState.ShowToast("Your bag is full.");
                return false;
            }
            m_Bag.Add(item);
            Changed?.Invoke();
            return true;
        }

        /// <summary>Right-click a battery: the flashlight is full again; the battery is used up.</summary>
        public bool UseBattery(BatteryItem battery)
        {
            if (battery == null || !m_Bag.Contains(battery)) return false;
            if (m_Flashlight == null || !m_Flashlight.Owned)
            {
                GameState.ShowToast("You have nothing to put it in.");
                return false;
            }
            if (m_Flashlight.Charge >= 0.999f)
            {
                GameState.ShowToast("The flashlight is already full.");
                return false;
            }
            m_Bag.Remove(battery);
            battery.Consume();
            m_Flashlight.Refill();
            GameState.ShowToast("A fresh battery. The beam is strong again.");
            GameAudio.Play2D(GameAudio.Bank != null ? GameAudio.Bank.keyPickup : null, 0.7f);
            Changed?.Invoke();
            return true;
        }

        /// <summary>Right-click in the bag: whatever that item does.</summary>
        public void UseFromBag(IBagItem item)
        {
            switch (item)
            {
                case BatteryItem b: UseBattery(b); break;
                case KeyItem k: EquipKey(k); break;
                case LoreItem l: l.Read(); break;
            }
        }

        Vector3 DropPoint()
        {
            Vector3 forward = Vector3.ProjectOnPlane(m_Player.LookDirection, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.01f) forward = transform.forward;
            Vector3 eye = m_Player.EyePosition;
            float dist = 1f;
            if (Physics.Raycast(eye, forward, out RaycastHit wall, 1.2f, GameLayers.SightBlockerMask, QueryTriggerInteraction.Ignore))
                dist = Mathf.Max(0.1f, wall.distance - 0.25f);
            Vector3 above = eye + forward * dist;
            return Physics.Raycast(above, Vector3.down, out RaycastHit floor, 4f, GameLayers.SightBlockerMask, QueryTriggerInteraction.Ignore)
                ? floor.point
                : new Vector3(above.x, transform.position.y, above.z);
        }

        /// <summary>The player's inventory, added on first use if the prefab doesn't have one yet.</summary>
        public static PlayerInventory Of(GameObject player)
        {
            var inv = player.GetComponent<PlayerInventory>();
            return inv != null ? inv : player.AddComponent<PlayerInventory>();
        }
    }
}
