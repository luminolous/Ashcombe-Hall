using System;
using System.Collections.Generic;
using Ashcombe.AI;
using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Ashcombe.UI
{
    /// <summary>
    /// Full-screen black-void dialogue cutscene played the very first time Yelena touches Eleanor (the green healing
    /// spirit). Keeps the game unpaused (holding active enemies safely like <see cref="CutsceneDirector"/>), smoothly
    /// fades the screen to black with a soft pulsing pale-emerald glow, and waits silently for the player's first click
    /// before revealing the 8-line typewriter dialogue between Yelena (You) and Eleanor.
    /// Attached automatically by <see cref="GameHUD"/>.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class EleanorReunionScreen : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }
        public static event Action Finished;

        const float k_TypeCharsPerSecond = 26f;
        const float k_FadeInSeconds = 0.75f;
        const float k_FadeOutSeconds = 0.55f;
        const float k_ContentFadeSeconds = 0.35f;

        static Texture2D s_GlowTex;

        VisualElement m_Root, m_Glow, m_Box, m_Footer, m_Rule;
        Label m_Speaker, m_Text, m_Step;

        StoryText.DialogueBeat[] m_Lines;
        readonly List<(GhostBrain brain, float prevHold)> m_HeldEnemies = new List<(GhostBrain, float)>();
        int m_Index = -1;
        int m_CharsShown;
        int m_TickCounter;
        float m_TypeTimer;
        float m_RuleAnim = 1f;
        AudioSource m_TypeAudio;
        float m_LineElapsed;
        float m_Fade;
        float m_ContentFade;
        bool m_WaitingFirstClick;
        bool m_Closing;
        float m_FadeOutDur = k_FadeOutSeconds;
        float m_GlowBlend;

        public bool WaitingForFirstClick => m_WaitingFirstClick;
        public int LineIndex => m_Index;
        public int LineCount => m_Lines != null ? m_Lines.Length : 0;
        public string CurrentSpeaker => m_Lines != null && m_Index >= 0 && m_Index < m_Lines.Length ? m_Lines[m_Index].Speaker : "";
        public string CurrentLine => m_Lines != null && m_Index >= 0 && m_Index < m_Lines.Length ? m_Lines[m_Index].Text : "";

        void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            m_Root = root.Q("eleanor-reunion");
            if (m_Root == null) { enabled = false; return; }
            m_Glow = root.Q("reunion-glow");
            m_Box = root.Q("reunion-box") ?? root.Q(className: "reunion-box");
            m_Rule = root.Q("reunion-rule");
            m_Footer = root.Q(className: "reunion-footer");
            m_Speaker = root.Q<Label>("reunion-speaker");
            m_Text = root.Q<Label>("reunion-text");
            m_Step = root.Q<Label>("reunion-step");
            if (m_Text != null) m_Text.enableRichText = true;
            if (m_Glow != null) m_Glow.style.backgroundImage = new StyleBackground(GetGlowTexture());
            if (m_TypeAudio == null)
            {
                m_TypeAudio = gameObject.AddComponent<AudioSource>();
                m_TypeAudio.playOnAwake = false;
                m_TypeAudio.spatialBlend = 0f;
                m_TypeAudio.ignoreListenerPause = true;
            }
            m_Root.style.display = DisplayStyle.None;
            m_Root.style.opacity = 0f;
            GameEvents.EleanorMet += OnEleanorMet;
        }

        void OnDisable()
        {
            GameEvents.EleanorMet -= OnEleanorMet;
            if (IsOpen) CloseImmediate();
        }

        void OnEleanorMet() => Open();

        public void Open()
        {
            if (IsOpen || m_Root == null) return;
            var player = PlayerController.Instance;
            if (player != null)
            {
                var health = player.GetComponent<PlayerHealth>();
                if (health != null && health.IsDead) return;
                player.CancelGlance();
                player.InputLocked = true;
            }

            IsOpen = true;
            m_Closing = false;
            m_WaitingFirstClick = true;
            m_Index = -1;
            m_Fade = 0f;
            m_ContentFade = 0f;
            m_GlowBlend = 0.55f;

            // Keep game unpaused (no timeScale = 0 freeze), safely hold enemies so the player cannot be attacked mid-reunion
            m_HeldEnemies.Clear();
            foreach (var brain in FindObjectsByType<GhostBrain>(FindObjectsSortMode.None))
            {
                m_HeldEnemies.Add((brain, brain.HoldUntil));
                brain.HoldUntil = float.MaxValue;
            }

            PlayerController.LockCursor(false);

            m_Lines = StoryText.EleanorReunionLines(GameState.Exists && GameState.Instance.HasBook);
            m_Root.EnableInClassList("eleanor", false);
            m_Root.style.display = DisplayStyle.Flex;
            m_Root.style.opacity = 0f;
            if (m_Box != null) { m_Box.style.opacity = 0f; m_Box.style.display = DisplayStyle.None; }
            if (m_Footer != null) { m_Footer.style.opacity = 0f; m_Footer.style.display = DisplayStyle.None; }
            if (m_Speaker != null) m_Speaker.text = "";
            if (m_Text != null) m_Text.text = "";

            if (GameAudio.Bank != null && GameAudio.Bank.introSting != null)
                GameAudio.Play2D(GameAudio.Bank.introSting, 0.45f);
        }

        void ShowBeat(int index)
        {
            m_Index = index;
            m_CharsShown = 0;
            m_TickCounter = 0;
            m_TypeTimer = 0f;
            m_LineElapsed = 0f;
            m_RuleAnim = 0f;
            if (m_Rule != null) m_Rule.style.scale = new Scale(new Vector3(0.12f, 1f, 1f));

            var beat = m_Lines[index];
            m_Root.EnableInClassList("eleanor", beat.IsEleanor);
            if (m_Speaker != null) m_Speaker.text = beat.Speaker;
            if (m_Step != null) m_Step.text = $"{index + 1}  /  {m_Lines.Length}";
            ApplyTypedText();
            PlayBeatCue(beat.IsEleanor);
        }

        void ApplyTypedText()
        {
            if (m_Text == null || m_Lines == null || m_Index < 0 || m_Index >= m_Lines.Length) return;
            string full = m_Lines[m_Index].Text;
            if (m_CharsShown >= full.Length)
            {
                m_Text.text = full;
                return;
            }
            m_Text.text = full.Substring(0, m_CharsShown) + "<alpha=#00>" + full.Substring(m_CharsShown);
        }

        void Update()
        {
            if (!IsOpen) return;
            float fadeDt = Mathf.Min(Time.deltaTime, 0.2f);
            float dt = Mathf.Min(Time.deltaTime, 0.05f);

            // Smooth fade in / out
            if (!m_Closing)
            {
                m_Fade = Mathf.MoveTowards(m_Fade, 1f, fadeDt / k_FadeInSeconds);
            }
            else
            {
                m_Fade = Mathf.MoveTowards(m_Fade, 0f, fadeDt / Mathf.Max(0.05f, m_FadeOutDur));
                if (m_Fade <= 0.001f)
                {
                    CloseImmediate();
                    Finished?.Invoke();
                    return;
                }
            }
            m_Root.style.opacity = Smooth(m_Fade);

            // Soft pulsing pale-emerald spirit glow (calm while waiting, brighter when Eleanor speaks)
            if (m_Glow != null)
            {
                float goal = m_WaitingFirstClick
                    ? 0.72f
                    : (m_Lines != null && m_Index >= 0 && m_Index < m_Lines.Length && m_Lines[m_Index].IsEleanor ? 1f : 0.35f);
                m_GlowBlend = Mathf.MoveTowards(m_GlowBlend, goal, dt * 1.4f);
                float breath = 0.88f + 0.12f * Mathf.Sin(Time.time * 1.55f);
                m_Glow.style.opacity = 0.26f * m_GlowBlend * breath;
                float s = 0.96f + 0.05f * Mathf.Sin(Time.time * 1.1f + 0.7f);
                m_Glow.style.scale = new Scale(new Vector3(s, s, 1f));
            }

            if (m_Closing) return;

            // Fade dialogue & footer in only after the player's first click
            if (!m_WaitingFirstClick)
            {
                m_ContentFade = Mathf.MoveTowards(m_ContentFade, 1f, dt / k_ContentFadeSeconds);
                float cf = Smooth(m_ContentFade);
                if (m_Box != null) m_Box.style.opacity = cf;
                if (m_Footer != null) m_Footer.style.opacity = cf;

                if (m_Rule != null && m_RuleAnim < 1f)
                {
                    m_RuleAnim = Mathf.MoveTowards(m_RuleAnim, 1f, dt / 0.34f);
                    float ease = 1f - Mathf.Pow(1f - m_RuleAnim, 3f);
                    m_Rule.style.scale = new Scale(new Vector3(Mathf.Lerp(0.12f, 1f, ease), 1f, 1f));
                }

                // Typewriter reveal
                if (m_Lines != null && m_Index >= 0 && m_Index < m_Lines.Length)
                {
                    m_LineElapsed += dt;
                    string full = m_Lines[m_Index].Text;
                    if (m_CharsShown < full.Length)
                    {
                        m_TypeTimer -= dt;
                        while (m_TypeTimer <= 0f && m_CharsShown < full.Length)
                        {
                            char ch = full[m_CharsShown++];
                            float step = 1f / k_TypeCharsPerSecond;
                            if (ch == '.' || ch == '?' || ch == '!') step *= 4.5f;
                            else if (ch == ',') step *= 2.5f;
                            m_TypeTimer += step;

                            if (!char.IsWhiteSpace(ch))
                            {
                                m_TickCounter++;
                                if (m_TickCounter % 2 == 1) PlayTypeTick(m_Lines[m_Index].IsEleanor);
                            }
                        }
                        ApplyTypedText();
                    }
                }
            }

            // Input: wait until the fade to black is largely settled before accepting clicks
            if (m_Fade < 0.65f) return;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                Skip();
                return;
            }
            bool clicked = mouse != null && mouse.leftButton.wasPressedThisFrame;
            bool keyAdvance = !m_WaitingFirstClick && kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame);
            if (clicked || keyAdvance) Advance();
        }

        /// <summary>First click reveals beat 0; subsequent clicks complete typing or move to the next beat (or close).</summary>
        public void Advance()
        {
            if (!IsOpen || m_Closing || m_Lines == null) return;
            if (m_WaitingFirstClick)
            {
                m_WaitingFirstClick = false;
                m_ContentFade = 0f;
                if (m_Box != null) m_Box.style.display = DisplayStyle.Flex;
                if (m_Footer != null) m_Footer.style.display = DisplayStyle.Flex;
                ShowBeat(0);
                return;
            }
            string full = m_Lines[m_Index].Text;
            if (m_CharsShown < full.Length && m_LineElapsed > 0.12f)
            {
                m_CharsShown = full.Length;
                ApplyTypedText();
                return;
            }
            if (m_Index + 1 < m_Lines.Length)
                ShowBeat(m_Index + 1);
            else
                BeginClose(k_FadeOutSeconds);
        }

        /// <summary>Smoothly skips the rest of the reunion dialogue.</summary>
        public void Skip()
        {
            if (!IsOpen || m_Closing) return;
            BeginClose(0.32f);
        }

        void BeginClose(float seconds)
        {
            m_Closing = true;
            m_FadeOutDur = seconds;
        }

        void CloseImmediate()
        {
            IsOpen = false;
            m_Closing = false;
            m_WaitingFirstClick = false;
            m_Index = -1;
            if (m_Root != null)
            {
                m_Root.style.opacity = 0f;
                m_Root.style.display = DisplayStyle.None;
            }
            foreach (var (brain, prevHold) in m_HeldEnemies)
                if (brain != null) brain.HoldUntil = prevHold;
            m_HeldEnemies.Clear();

            var player = PlayerController.Instance;
            if (player != null)
            {
                var health = player.GetComponent<PlayerHealth>();
                bool dead = health != null && health.IsDead;
                if (!dead && !JournalScreen.IsOpen && !PauseMenu.IsOpen && !EndingScreen.IsShowing)
                {
                    player.InputLocked = false;
                    PlayerController.LockCursor(true);
                }
            }
        }

        void PlayBeatCue(bool isEleanor)
        {
            var clip = GameAudio.Bank != null ? GameAudio.Bank.dialogueCue : null;
            if (clip == null || m_TypeAudio == null) return;
            float vol = (isEleanor ? 0.50f : 0.45f) * GameSettings.SfxVolume;
            if (vol <= 0.001f) return;
            m_TypeAudio.pitch = isEleanor ? 1.18f : 0.96f;
            m_TypeAudio.PlayOneShot(clip, vol);
        }

        void PlayTypeTick(bool isEleanor)
        {
            if (GameAudio.Bank == null || m_TypeAudio == null) return;
            var clip = isEleanor ? (GameAudio.Bank.dialogueEleanorTick ?? GameAudio.Bank.dialogueTick) : GameAudio.Bank.dialogueTick;
            if (clip == null) return;
            float vol = (isEleanor ? 0.50f : 0.56f) * GameSettings.SfxVolume;
            if (vol <= 0.001f) return;
            m_TypeAudio.pitch = isEleanor ? UnityEngine.Random.Range(0.94f, 1.09f) : UnityEngine.Random.Range(0.92f, 1.07f);
            m_TypeAudio.PlayOneShot(clip, vol);
        }

        static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        /// <summary>Soft procedural radial pale-emerald glow texture with linear-safe smooth falloff and dithering.</summary>
        static Texture2D GetGlowTexture()
        {
            if (s_GlowTex != null) return s_GlowTex;
            const int size = 256;
            s_GlowTex = new Texture2D(size, size, TextureFormat.RGBAHalf, false, linear: true)
            {
                name = "EleanorReunionGlow",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color[size * size];
            float half = (size - 1) * 0.5f;
            var rng = new System.Random(1893);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = r >= 1f ? 0f : Mathf.Pow(1f - r, 3.6f);
                    if (a > 0f)
                        a = Mathf.Clamp01(a + ((float)rng.NextDouble() - (float)rng.NextDouble()) * 0.012f);
                    px[y * size + x] = new Color(0.10f, 0.52f, 0.24f, a);
                }
            }
            s_GlowTex.SetPixels(px);
            s_GlowTex.Apply(false, true);
            return s_GlowTex;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            IsOpen = false;
            Finished = null;
        }
    }
}
