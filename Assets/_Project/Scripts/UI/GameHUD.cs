using System.Collections.Generic;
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

        VisualElement m_HpFill, m_StaminaFill, m_DamageFlash, m_HealFlash, m_HidingVignette, m_GameOver, m_Root;
        PlayerCaughtHandler m_Caught;
        Label m_HpValue, m_Reason, m_Toast, m_EffigyTimer, m_Objective, m_HealPop;
        float m_HealPopUntil = -1f;
        Ashcombe.AI.EffigyAwakener m_Awakener;
        Ashcombe.World.CollapsePhase m_Collapse;
        float m_FullStrengthUntil = -1f;
        Button m_Retry;
        VisualElement m_Crosshair, m_Interact, m_HoldHint, m_Hotbar, m_LightRow, m_LightFill, m_Dialogue, m_DialogueRule;
        VisualElement m_MicMeter, m_MicIcon, m_MicFill, m_MicThreshold;
        Label m_InteractText, m_HoldThrow, m_HoldDrop, m_HoldLmb, m_HoldQ, m_Resume, m_DialogueSpeaker, m_DialogueText;
        PlayerMicrophone m_Mic;
        static Texture2D s_MicIconTex;
        float m_HidingFade;
        string m_DialogueFullLine = "";
        int m_DialogueCharsShown;
        int m_DialogueTickCounter;
        float m_DialogueTypeTimer;
        float m_DialogueHoldRemaining;
        float m_DialogueRuleAnim;
        float m_DialogueEndedAt = -999f;
        bool m_DialogueShowing;
        AudioSource m_DialogueAudio;

        const float k_TypeCharsPerSecond = 26f;

        /// <summary>The subtitle line currently shown for Yelena, or empty when hidden.</summary>
        public string CurrentDialogue => m_DialogueShowing ? m_DialogueFullLine : "";
        public bool IsDialogueActive => m_DialogueShowing;
        public float SecondsSinceDialogueEnded => m_DialogueShowing ? 0f : Time.time - m_DialogueEndedAt;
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
            if (GetComponent<PlayerDialogue>() == null) gameObject.AddComponent<PlayerDialogue>();
            if (GetComponent<EleanorReunionScreen>() == null) gameObject.AddComponent<EleanorReunionScreen>();
            m_Mic = GetComponent<PlayerMicrophone>() ?? gameObject.AddComponent<PlayerMicrophone>();
            m_HpFill = root.Q("hp-fill");
            m_StaminaFill = root.Q("stamina-fill");
            m_DamageFlash = root.Q("damage-flash");
            m_HealFlash = root.Q("heal-flash");
            m_HidingVignette = root.Q("hiding-vignette");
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
            m_MicMeter = root.Q("mic-meter");
            m_MicIcon = root.Q("mic-icon");
            m_MicFill = root.Q("mic-fill");
            m_MicThreshold = root.Q("mic-threshold");
            if (m_MicIcon != null) m_MicIcon.style.backgroundImage = new StyleBackground(GetMicIconTexture());
            m_Dialogue = root.Q("dialogue");
            m_DialogueRule = root.Q(className: "dialogue-rule");
            m_DialogueSpeaker = root.Q<Label>("dialogue-speaker");
            m_DialogueText = root.Q<Label>("dialogue-text");
            if (m_DialogueText != null) m_DialogueText.enableRichText = true;
            if (m_DialogueAudio == null)
            {
                m_DialogueAudio = gameObject.AddComponent<AudioSource>();
                m_DialogueAudio.playOnAwake = false;
                m_DialogueAudio.spatialBlend = 0f;
            }
            m_LightRow = root.Q("light-row");
            m_LightFill = root.Q("light-fill");
            m_Resume = root.Q<Label>("resume-hint");
            m_Retry = root.Q<Button>("retry");
            m_Retry.clicked += Checkpoint.Retry;
            root.Q<Button>("quit").clicked += Quit;
            m_GameOver.style.display = DisplayStyle.None;
            PlayerCaughtHandler.ShowGameOver += ShowGameOver;
            GameState.Toast += ShowToast;
            GameState.Dialogue += EnqueueDialogue;
        }

        void OnDisable()
        {
            PlayerCaughtHandler.ShowGameOver -= ShowGameOver;
            GameState.Toast -= ShowToast;
            GameState.Dialogue -= EnqueueDialogue;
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
            if (m_HidingVignette != null)
            {
                float targetV = m_Player.IsHidden && !scaring && !m_Health.IsDead ? 0.62f : 0f;
                m_HidingFade = Mathf.MoveTowards(m_HidingFade, targetV, Time.deltaTime * 2.5f);
                m_HidingVignette.style.opacity = m_HidingFade;
            }
            UpdateMicMeter(scaring);

            UpdateAim();
            UpdateEffigyTimer();
            m_Objective.text = ObjectiveText(GameState.Instance);

            if (m_HealPop != null) m_HealPop.style.opacity = Mathf.Clamp01((m_HealPopUntil - Time.unscaledTime) / 0.6f);

            float t = m_ToastUntil - Time.unscaledTime;
            m_Toast.style.opacity = Mathf.Clamp01(t / 0.5f);

            UpdateDialogue(scaring);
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

        void EnqueueDialogue(string speaker, string line, bool urgent)
        {
            if (string.IsNullOrEmpty(line) || m_Dialogue == null) return;
            if (m_DialogueShowing && m_DialogueFullLine == line) return;
            // Latest-wins: no stale FIFO queue delay; new dialogue replaces the previous line immediately.
            ShowDialogueNow(speaker, line);
        }

        void ShowDialogueNow(string speaker, string line)
        {
            if (m_DialogueSpeaker != null)
                m_DialogueSpeaker.text = string.IsNullOrEmpty(speaker) ? StoryText.ProtagonistLabel : speaker;
            m_DialogueFullLine = line;
            m_DialogueCharsShown = 0;
            m_DialogueTickCounter = 0;
            m_DialogueTypeTimer = 0f;
            m_DialogueRuleAnim = 0f;
            int words = line.Split(' ').Length;
            // Crisp post-typing hold so lines never linger and pile up on new beats.
            m_DialogueHoldRemaining = Mathf.Clamp(1.4f + words * 0.12f, 1.8f, 2.5f);
            m_DialogueShowing = true;
            if (m_DialogueRule != null) m_DialogueRule.style.scale = new Scale(new Vector3(0.12f, 1f, 1f));
            ApplyDialogueTypedText();
            PlayDialogueCue();
        }

        void ApplyDialogueTypedText()
        {
            if (m_DialogueText == null) return;
            if (string.IsNullOrEmpty(m_DialogueFullLine))
            {
                m_DialogueText.text = "";
                return;
            }
            if (m_DialogueCharsShown >= m_DialogueFullLine.Length)
            {
                m_DialogueText.text = m_DialogueFullLine;
                return;
            }
            // Hide untyped characters via <alpha=#00> so centered text and divider width never jitter while typing.
            m_DialogueText.text = m_DialogueFullLine.Substring(0, m_DialogueCharsShown)
                                  + "<alpha=#00>"
                                  + m_DialogueFullLine.Substring(m_DialogueCharsShown);
        }

        void UpdateDialogue(bool scaring)
        {
            if (m_Dialogue == null) return;
            bool suppressed = scaring
                              || CutsceneDirector.IsPlaying
                              || EleanorReunionScreen.IsOpen
                              || JournalScreen.IsOpen
                              || PauseMenu.IsOpen
                              || EndingScreen.IsShowing
                              || EndingScreen.TruthCardShowing
                              || (m_Health != null && m_Health.IsDead);

            if (suppressed)
            {
                m_Dialogue.EnableInClassList("shown", false);
                return;
            }

            if (m_DialogueShowing)
            {
                m_Dialogue.EnableInClassList("shown", true);

                // Smooth horizontal line expansion from centre outward to catch the player's peripheral vision
                if (m_DialogueRule != null && m_DialogueRuleAnim < 1f)
                {
                    m_DialogueRuleAnim = Mathf.MoveTowards(m_DialogueRuleAnim, 1f, Time.deltaTime / 0.34f);
                    float ease = 1f - Mathf.Pow(1f - m_DialogueRuleAnim, 3f);
                    m_DialogueRule.style.scale = new Scale(new Vector3(Mathf.Lerp(0.12f, 1f, ease), 1f, 1f));
                }

                if (m_DialogueCharsShown < m_DialogueFullLine.Length)
                {
                    m_DialogueTypeTimer -= Time.deltaTime;
                    while (m_DialogueTypeTimer <= 0f && m_DialogueCharsShown < m_DialogueFullLine.Length)
                    {
                        char ch = m_DialogueFullLine[m_DialogueCharsShown++];
                        float step = 1f / k_TypeCharsPerSecond;
                        if (ch == '.' || ch == '?' || ch == '!') step *= 4.5f;
                        else if (ch == ',') step *= 2.5f;
                        m_DialogueTypeTimer += step;

                        if (!char.IsWhiteSpace(ch))
                        {
                            m_DialogueTickCounter++;
                            if (m_DialogueTickCounter % 2 == 1) PlayDialogueTick();
                        }
                    }
                    ApplyDialogueTypedText();
                }
                else
                {
                    m_DialogueHoldRemaining -= Time.deltaTime;
                    if (m_DialogueHoldRemaining <= 0f)
                    {
                        m_DialogueShowing = false;
                        m_DialogueFullLine = "";
                        m_DialogueEndedAt = Time.time;
                        m_Dialogue.EnableInClassList("shown", false);
                    }
                }
            }
        }

        void PlayDialogueCue()
        {
            var clip = GameAudio.Bank != null ? GameAudio.Bank.dialogueCue : null;
            if (clip == null || m_DialogueAudio == null) return;
            float vol = 0.55f * GameSettings.SfxVolume;
            if (vol <= 0.001f) return;
            m_DialogueAudio.pitch = Random.Range(0.97f, 1.03f);
            m_DialogueAudio.PlayOneShot(clip, vol);
        }

        void PlayDialogueTick()
        {
            var clip = GameAudio.Bank != null ? GameAudio.Bank.dialogueTick : null;
            if (clip == null || m_DialogueAudio == null) return;
            float vol = 0.58f * GameSettings.SfxVolume;
            if (vol <= 0.001f) return;
            m_DialogueAudio.pitch = Random.Range(0.92f, 1.07f);
            m_DialogueAudio.PlayOneShot(clip, vol);
        }

        void UpdateMicMeter(bool scaring)
        {
            if (m_MicMeter == null || m_Mic == null) return;
            bool show = !scaring && m_Mic.IsActive;
            m_MicMeter.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) return;
            if (m_MicFill != null) m_MicFill.style.height = Length.Percent(Mathf.Clamp01(m_Mic.Level) * 100f);
            if (m_MicThreshold != null) m_MicThreshold.style.bottom = Length.Percent(m_Mic.alertThreshold * 100f);
            m_MicMeter.EnableInClassList("loud", m_Mic.IsLoud);
        }

        /// <summary>Clean minimalist microphone icon texture (capsule + cradle + stand).</summary>
        static Texture2D GetMicIconTexture()
        {
            if (s_MicIconTex != null) return s_MicIconTex;
            const int s = 64;
            s_MicIconTex = new Texture2D(s, s, TextureFormat.RGBA32, false)
            {
                name = "MicIcon",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color[s * s];
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float u = (x + 0.5f) / s;
                    float v = (y + 0.5f) / s; // 0 = bottom, 1 = top
                    float cx = u - 0.5f;
                    bool on = false;

                    // Capsule head (rounded vertical pill: v in [0.42, 0.88], half-width 0.14)
                    float capY = Mathf.Clamp(v, 0.54f, 0.76f);
                    float capDist = Mathf.Sqrt(cx * cx + (v - capY) * (v - capY));
                    if (capDist <= 0.135f) on = true;

                    // U-cradle arc around lower half of capsule (centred at v=0.55, radius ~0.23, thickness 0.045)
                    if (v <= 0.60f && v >= 0.30f)
                    {
                        float dy = v - 0.55f;
                        float r = Mathf.Sqrt(cx * cx + dy * dy);
                        if (Mathf.Abs(r - 0.235f) <= 0.032f && dy <= 0.05f) on = true;
                    }
                    // Vertical side arms of the U-cradle
                    if (v >= 0.55f && v <= 0.62f && Mathf.Abs(Mathf.Abs(cx) - 0.235f) <= 0.032f) on = true;

                    // Vertical stand stem (v in [0.16, 0.33])
                    if (v >= 0.16f && v <= 0.33f && Mathf.Abs(cx) <= 0.035f) on = true;

                    // Horizontal base bar (v in [0.12, 0.18], half-width 0.17)
                    if (v >= 0.12f && v <= 0.18f && Mathf.Abs(cx) <= 0.17f) on = true;

                    px[y * s + x] = on ? Color.white : Color.clear;
                }
            }
            s_MicIconTex.SetPixels(px);
            s_MicIconTex.Apply(false, true);
            return s_MicIconTex;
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
