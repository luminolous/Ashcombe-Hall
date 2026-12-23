using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ashcombe.UI
{
    /// <summary>
    /// In-game HUD (UI Toolkit, <c>_Project/UI/GameHUD.uxml</c>): health and stamina bars, red/green screen flash on
    /// damage/heal, short messages (pickups, checkpoints), and the game over screen with Retry / Quit.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class GameHUD : MonoBehaviour
    {
        public float flashFade = 1.6f;
        public float toastSeconds = 3f;

        VisualElement m_HpFill, m_StaminaFill, m_DamageFlash, m_HealFlash, m_GameOver, m_Root;
        PlayerCaughtHandler m_Caught;
        Label m_HpValue, m_Reason, m_Toast, m_EffigyTimer, m_Objective, m_HealPop;
        float m_HealPopUntil = -1f;
        Ashcombe.AI.EffigyAwakener m_Awakener;
        Ashcombe.World.CollapsePhase m_Collapse;
        float m_FullStrengthUntil = -1f;
        Button m_Retry;
        VisualElement m_Crosshair, m_Interact, m_HoldHint, m_Hotbar, m_LightRow, m_LightFill;
        Label m_InteractText, m_HoldThrow, m_HoldDrop, m_HoldLmb, m_HoldQ, m_Resume;
        PlayerFlashlight m_Flashlight;
        static Texture2D s_BottleIcon;
        PlayerInteractor m_Interactor;
        PlayerThrower m_Thrower;
        PlayerInventory m_Keys;
        float m_ToastUntil = -1f;
        PlayerController m_Player;
        PlayerHealth m_Health;
        float m_Damage, m_Heal;

        void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            m_Root = root.Q("hud-root") ?? root;
            if (GetComponent<InventoryScreen>() == null) gameObject.AddComponent<InventoryScreen>(); // [R], on every HUD
            m_HpFill = root.Q("hp-fill");
            m_StaminaFill = root.Q("stamina-fill");
            m_DamageFlash = root.Q("damage-flash");
            m_HealFlash = root.Q("heal-flash");
            m_GameOver = root.Q("game-over");
            m_HpValue = root.Q<Label>("hp-value");
            m_HealPop = root.Q<Label>("heal-pop");
            m_Reason = root.Q<Label>("game-over-reason");
            m_Toast = root.Q<Label>("toast");
            m_EffigyTimer = root.Q<Label>("effigy-timer");
            m_EffigyTimer.text = "";
            m_Objective = root.Q<Label>("objective");
            m_Crosshair = root.Q("crosshair");
            m_Interact = root.Q("interact");
            m_InteractText = root.Q<Label>("interact-text");
            m_HoldHint = root.Q("hold-hint");
            m_HoldThrow = root.Q<Label>("hold-throw");
            m_HoldLmb = root.Q<Label>("hold-lmb");
            m_HoldQ = root.Q<Label>("hold-q");
            m_HoldDrop = root.Q<Label>("hold-drop");
            m_Hotbar = root.Q("hotbar");
            m_LightRow = root.Q("light-row");
            m_LightFill = root.Q("light-fill");
            m_Resume = root.Q<Label>("resume-hint");
            m_Retry = root.Q<Button>("retry");
            m_Retry.clicked += Checkpoint.Retry;
            root.Q<Button>("quit").clicked += Quit;
            m_GameOver.style.display = DisplayStyle.None;
            PlayerCaughtHandler.ShowGameOver += ShowGameOver;
            GameState.Toast += ShowToast;
        }

        void OnDisable()
        {
            PlayerCaughtHandler.ShowGameOver -= ShowGameOver;
            GameState.Toast -= ShowToast;
            if (m_Health != null) m_Health.Changed -= OnHealthChanged;
            if (m_Keys != null) m_Keys.Changed -= RebuildHotbar;
            if (m_Flashlight != null) m_Flashlight.Changed -= RebuildHotbar;
        }

        void Update()
        {
            if (m_Player == null && PlayerController.Instance != null)
            {
                m_Player = PlayerController.Instance;
                m_Caught = m_Player.GetComponent<PlayerCaughtHandler>();
                m_Health = PlayerHealth.Of(m_Player.gameObject);
                m_Health.Changed += OnHealthChanged;
                m_Interactor = m_Player.GetComponent<PlayerInteractor>();
                m_Thrower = m_Player.GetComponent<PlayerThrower>();
                m_Keys = PlayerInventory.Of(m_Player.gameObject);
                m_Keys.Changed += RebuildHotbar;
                m_Flashlight = PlayerFlashlight.Of(m_Player.gameObject);
                m_Flashlight.Changed += RebuildHotbar;
                RebuildHotbar();
            }
            if (m_Player == null) return;

            // The Effigy's jumpscare gets the whole screen.
            bool scaring = m_Caught != null && m_Caught.Scaring;
            m_Root.EnableInClassList("scaring", scaring);
            m_Hotbar.style.display = !scaring && !m_Health.IsDead ? DisplayStyle.Flex : DisplayStyle.None;
            m_LightRow.style.display = m_Flashlight != null && m_Flashlight.Owned ? DisplayStyle.Flex : DisplayStyle.None;
            if (m_Flashlight != null && m_Flashlight.Owned)
            {
                m_LightFill.style.width = Length.Percent(m_Flashlight.Charge * 100f);
                m_LightFill.EnableInClassList("low", m_Flashlight.Charge < m_Flashlight.lowBattery);
            }
            m_HpFill.style.width = Length.Percent(m_Health.Normalized * 100f);
            m_HpValue.text = Mathf.CeilToInt(m_Health.Current).ToString();
            m_StaminaFill.style.width = Length.Percent(m_Player.StaminaNormalized * 100f);
            m_StaminaFill.EnableInClassList("exhausted", m_Player.IsExhausted);

            m_Damage = Mathf.MoveTowards(m_Damage, 0f, Time.deltaTime / flashFade);
            m_Heal = Mathf.MoveTowards(m_Heal, 0f, Time.deltaTime / flashFade);
            m_DamageFlash.style.opacity = m_Damage;
            m_HealFlash.style.opacity = m_Heal;

            UpdateAim();
            UpdateEffigyTimer();
            m_Objective.text = ObjectiveText(GameState.Instance);

            if (m_HealPop != null) m_HealPop.style.opacity = Mathf.Clamp01((m_HealPopUntil - Time.unscaledTime) / 0.6f);

            float t = m_ToastUntil - Time.unscaledTime;
            m_Toast.style.opacity = Mathf.Clamp01(t / 0.5f);
        }

        /// <summary>Crosshair, "[E] what it does" under it, and the held item's controls.</summary>
        void UpdateAim()
        {
            bool free = !m_Player.InputLocked && !m_Health.IsDead && m_GameOver.style.display != DisplayStyle.Flex;
            bool locked = UnityEngine.Cursor.lockState == CursorLockMode.Locked;
            var target = free && m_Interactor != null ? m_Interactor.Current : null;

            m_Crosshair.style.display = free && !m_Player.IsHidden ? DisplayStyle.Flex : DisplayStyle.None;
            m_Crosshair.EnableInClassList("active", target != null);

            m_Interact.style.display = target != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (target != null)
            {
                string prompt = target.Prompt;
                m_InteractText.text = prompt;
                m_Interact.EnableInClassList("locked", prompt.StartsWith("Locked"));
            }

            // What the hand holds decides the hint: [LMB] throw + [Q] drop, [Q] drop the key, [F] the light.
            var hand = free && !m_Player.IsHidden && m_Keys != null ? m_Keys.Active : Hand.None;
            bool bottle = hand == Hand.Throw && m_Thrower != null && m_Thrower.IsHolding;
            var key = hand == Hand.Key ? m_Keys.InHand : null;
            bool light = hand == Hand.Light;
            m_HoldHint.style.display = bottle || key != null || light ? DisplayStyle.Flex : DisplayStyle.None;
            m_HoldLmb.style.display = m_HoldThrow.style.display = bottle || light ? DisplayStyle.Flex : DisplayStyle.None;
            m_HoldQ.style.display = m_HoldDrop.style.display = bottle || key != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (bottle) { m_HoldLmb.text = "LMB"; m_HoldThrow.text = "Throw the " + m_Thrower.Held.itemName; }
            if (light) { m_HoldLmb.text = "F"; m_HoldThrow.text = m_Flashlight != null && m_Flashlight.IsOn ? "Light off" : "Light on"; }
            m_HoldDrop.text = bottle ? "Drop" : key != null ? "Drop the " + key.displayName : "Drop";

            m_Resume.style.display = free && !locked ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>Icon of what is in an at-hand slot (null = empty).</summary>
        public static Texture2D HandIcon(PlayerInventory inv, Hand hand)
        {
            switch (hand)
            {
                case Hand.Key: return inv.KeySlot != null ? inv.KeySlot.icon : null;
                case Hand.Light:
                    var light = inv.GetComponent<PlayerFlashlight>();
                    return light != null && light.Owned ? light.Icon : null;
                case Hand.Throw:
                    var thrower = inv.GetComponent<PlayerThrower>();
                    if (thrower == null || !thrower.IsHolding) return null;
                    if (s_BottleIcon == null) s_BottleIcon = Resources.Load<Texture2D>("Icons/Bottle");
                    return s_BottleIcon;
            }
            return null;
        }

        /// <summary>1 / 2 / 3 at the bottom: key, flashlight, throwable; the one held outlined.</summary>
        void RebuildHotbar()
        {
            if (m_Keys == null) return;
            m_Hotbar.Clear();
            foreach (var hand in new[] { Hand.Key, Hand.Light, Hand.Throw })
            {
                var slot = new VisualElement { name = "hot-" + hand, pickingMode = PickingMode.Ignore };
                slot.AddToClassList("hot-slot");
                var icon = HandIcon(m_Keys, hand);
                slot.EnableInClassList("held", m_Keys.Active == hand);
                slot.EnableInClassList("empty", icon == null);
                var pic = new VisualElement { pickingMode = PickingMode.Ignore };
                pic.AddToClassList("hot-icon");
                if (icon != null) pic.style.backgroundImage = new StyleBackground(icon);
                slot.Add(pic);
                var num = new Label(((int)hand).ToString()) { pickingMode = PickingMode.Ignore };
                num.AddToClassList("hot-num");
                slot.Add(num);
                m_Hotbar.Add(slot);
            }
        }

        /// <summary>Countdown to the Effigy's next beat (wakes, then grows stronger); both are checkpoints.</summary>
        void UpdateEffigyTimer()
        {
            if (m_Collapse == null) m_Collapse = FindAnyObjectByType<Ashcombe.World.CollapsePhase>();
            if (m_Collapse != null && m_Collapse.Active)
            {
                int secs = Mathf.CeilToInt(m_Collapse.SecondsLeft);
                m_EffigyTimer.text = $"The house falls in {secs / 60}:{secs % 60:00}";
                m_EffigyTimer.EnableInClassList("urgent", true);
                return;
            }
            if (m_Awakener == null) m_Awakener = FindAnyObjectByType<Ashcombe.AI.EffigyAwakener>();
            if (m_Awakener == null || m_Awakener.effigy == null) { m_EffigyTimer.text = ""; return; }

            float left;
            string what;
            if (!m_Awakener.IsAwake) { left = m_Awakener.SecondsUntilWake; what = "The Effigy wakes in"; }
            else if (!m_Awakener.IsEmpowered) { left = m_Awakener.SecondsUntilEmpower; what = "The Effigy grows stronger in"; }
            else
            {
                if (m_FullStrengthUntil < 0f) m_FullStrengthUntil = Time.unscaledTime + 6f;
                m_EffigyTimer.text = Time.unscaledTime < m_FullStrengthUntil ? "The Effigy is at full strength" : "";
                m_EffigyTimer.EnableInClassList("urgent", true);
                return;
            }
            int s = Mathf.CeilToInt(left);
            m_EffigyTimer.text = $"{what} {s / 60}:{s % 60:00}";
            m_EffigyTimer.EnableInClassList("urgent", left <= 30f);
        }

        /// <summary>Story Bible: Take the Book, then Escape through the Foyer (or Unmake the Book when Truth is open).</summary>
        static string ObjectiveText(GameState s)
        {
            if (s.BookUnmade) return StoryText.ObjectiveCollapse;
            string main = !s.HasBook ? StoryText.ObjectiveFindBook
                : Ashcombe.Puzzles.SigilCircle.CanUnmake(s) ? StoryText.ObjectiveEscapeOrUnmake : StoryText.ObjectiveEscape;
            // Second line until the player has touched her (the green spirit).
            return s.IsCollected(StoryText.FoundEleanorId) ? main : main + "\n" + StoryText.ObjectiveFindEleanor;
        }

        void ShowToast(string message)
        {
            m_Toast.text = message;
            // Longer lines stay up longer (about 3 words a second).
            float read = message.Split(' ').Length / 3f;
            m_ToastUntil = Time.unscaledTime + Mathf.Max(toastSeconds, read);
        }

        void OnHealthChanged(float delta, Component source)
        {
            // Red edges only for a Volac's burst (owner): the Effigy's jumpscare stays clean.
            if (delta < 0f && source is Ashcombe.AI.KamikazeEye) m_Damage = 1f;
            else if (delta > 0f)
            {
                m_Heal = 1f;
                if (m_HealPop != null)
                {
                    m_HealPop.text = $"+{Mathf.RoundToInt(delta)}";
                    m_HealPopUntil = Time.unscaledTime + 2.2f;
                }
            }
        }

        void ShowGameOver(string reason)
        {
            m_Reason.text = reason;
            m_Retry.text = Checkpoint.Has ? "Retry from checkpoint" : "Restart";
            m_GameOver.style.display = DisplayStyle.Flex;
        }

        /// <summary>Owner: Quit leads back to the main menu (the menu has its own Quit).</summary>
        static void Quit() => SceneFlow.ToMainMenu();
    }
}
