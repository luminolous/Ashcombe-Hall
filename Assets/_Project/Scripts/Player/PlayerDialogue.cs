using System.Collections.Generic;
using Ashcombe.AI;
using Ashcombe.Core;
using Ashcombe.Puzzles;
using Ashcombe.UI;
using Ashcombe.World;
using UnityEngine;

namespace Ashcombe.Player
{
    /// <summary>
    /// Drives Yelena's inner-monologue dialogue lines across story beats, threats, and first-time discoveries,
    /// including gentle camera glances toward key objects (first unlit candle, Music Box, Eleanor's card, Eleanor).
    /// Attached automatically by <see cref="GameHUD"/>; seen one-shot IDs persist via <see cref="GameState"/>.
    /// </summary>
    public class PlayerDialogue : MonoBehaviour
    {
        public const string IdOpening = "Dlg_Opening";
        public const string IdRulesClosed = "Dlg_RulesClosed";
        public const string IdFirstCandle = "Dlg_FirstCandle";
        public const string IdFirstVolacChase = "Dlg_FirstVolacChase";
        public const string IdFirstVolacBurst = "Dlg_FirstVolacBurst";
        public const string IdNearMusicBox = "Dlg_NearMusicBox";
        public const string IdMusicBoxPlaying = "Dlg_MusicBoxPlaying";
        public const string IdFirstWatcherScream = "Dlg_FirstWatcherScream";
        public const string IdNearCard = "Dlg_NearCard";
        public const string IdCardRead = "Dlg_CardRead";
        public const string IdSeeEleanor = "Dlg_SeeEleanor";
        public const string IdEffigyAwake = "Dlg_EffigyAwake";
        public const string IdEffigyEmpowered = "Dlg_EffigyEmpowered";
        public const string IdEnterRitualWing = "Dlg_EnterRitualWing";
        public const string IdAllNotes = "Dlg_AllNotes";
        public const string IdBookTaken = "Dlg_BookTaken";
        public const string IdCollapse = "Dlg_Collapse";

        [Header("Discovery Glance Ranges (metres)")]
        public float candleRange = 4.2f;
        public float musicBoxRange = 4.5f;
        public float cardRange = 3.8f;
        public float eleanorRange = 8.5f;
        [Tooltip("Only glance at discoveries within this angle of Yelena's forward gaze (degrees).")]
        public float glanceFieldAngle = 115f;
        public float situationalCooldown = 45f;

        PlayerController m_Player;
        PlayerHealth m_Health;
        PlayerFlashlight m_Flashlight;
        GameHUD m_Hud;
        MusicBox m_MusicBox;
        LoreItem m_Card;
        HealingSpirit m_Spirit;
        CollapsePhase m_Collapse;
        readonly List<CandleLight> m_HouseCandles = new List<CandleLight>();
        readonly List<TransitionDoor> m_WatchedDoors = new List<TransitionDoor>();

        float m_NextScan;
        float m_LastBatteryLine = -999f;
        float m_LastHealthLine = -999f;
        bool m_SceneCached;

        void OnEnable()
        {
            CutsceneDirector.OpeningFinished += OnOpeningFinished;
            JournalScreen.Closed += OnJournalClosed;
            MusicBox.Started += OnMusicBoxStarted;
            GameEvents.ChaseStarted += OnChaseStarted;
            GameEvents.SharedAlert += OnSharedAlert;
            GameEvents.BookTaken += OnBookTaken;
            EffigyAwakener.Awakened += OnEffigyAwakened;
            EffigyAwakener.Empowered += OnEffigyEmpowered;
            GameState.Instance.Changed += OnStateChanged;
        }

        void OnDisable()
        {
            CutsceneDirector.OpeningFinished -= OnOpeningFinished;
            JournalScreen.Closed -= OnJournalClosed;
            MusicBox.Started -= OnMusicBoxStarted;
            GameEvents.ChaseStarted -= OnChaseStarted;
            GameEvents.SharedAlert -= OnSharedAlert;
            GameEvents.BookTaken -= OnBookTaken;
            EffigyAwakener.Awakened -= OnEffigyAwakened;
            EffigyAwakener.Empowered -= OnEffigyEmpowered;
            if (GameState.Exists) GameState.Instance.Changed -= OnStateChanged;
            if (m_Health != null) m_Health.Changed -= OnHealthChanged;
            foreach (var d in m_WatchedDoors)
                if (d != null) d.OnTransitioned -= OnDoorTransitioned;
            m_WatchedDoors.Clear();
        }

        void Update()
        {
            if (m_Player == null && PlayerController.Instance != null) BindPlayer(PlayerController.Instance);
            if (!m_SceneCached) CacheSceneTargets();
            if (m_Player == null) return;

            if (m_Collapse != null && m_Collapse.Active && !EndingScreen.TruthCardShowing)
                SpeakOnce(IdCollapse, StoryText.DlgCollapse, urgent: true);

            if (Time.time < m_NextScan) return;
            m_NextScan = Time.time + 0.2f;

            CheckSituational();
            CheckDiscoveries();
        }

        void BindPlayer(PlayerController player)
        {
            m_Player = player;
            m_Health = PlayerHealth.Of(player.gameObject);
            m_Health.Changed += OnHealthChanged;
            m_Flashlight = PlayerFlashlight.Of(player.gameObject);
            m_Hud = GetComponent<GameHUD>() ?? FindAnyObjectByType<GameHUD>();
        }

        void CacheSceneTargets()
        {
            m_SceneCached = true;
            m_MusicBox = FindAnyObjectByType<MusicBox>(FindObjectsInactive.Include);
            m_Card = FindAnyObjectByType<LoreItem>(FindObjectsInactive.Include);
            m_Collapse = FindAnyObjectByType<CollapsePhase>(FindObjectsInactive.Include);
            var spawner = FindAnyObjectByType<HealingSpiritSpawner>(FindObjectsInactive.Include);
            m_Spirit = spawner != null && spawner.spirit != null
                ? spawner.spirit
                : FindAnyObjectByType<HealingSpirit>(FindObjectsInactive.Include);

            m_HouseCandles.Clear();
            var cipher = FindAnyObjectByType<CandleCipher>(FindObjectsInactive.Include);
            var foyer = GameObject.Find("Room_Start");
            Vector3 foyerCenter = foyer != null ? foyer.transform.position : new Vector3(-34.5f, 0f, -30.6f);
            foreach (var c in FindObjectsByType<CandleLight>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (c.transform.root.name.StartsWith("Ritual Wing")) continue;
                // Keep the 3 bedroom mirror candles out of the first-candle glance so they don't pull eyes off the mirror.
                if (cipher != null && c.transform.IsChildOf(cipher.transform)) continue;
                // Skip Foyer candles so the first 10 seconds don't pile up candle dialogue on top of Opening + Rules.
                if (c.transform.root.name.StartsWith("Room_Start")) continue;
                Vector3 dFoyer = c.transform.position - foyerCenter;
                dFoyer.y = 0f;
                if (dFoyer.magnitude < 11f) continue;
                m_HouseCandles.Add(c);
            }

            foreach (var d in FindObjectsByType<TransitionDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (d.name == "Door_ToRitualWing" || (d.destination != null && d.destination.position.x > 80f))
                {
                    d.OnTransitioned += OnDoorTransitioned;
                    m_WatchedDoors.Add(d);
                }
            }
        }

        // ---------- Event Triggers ----------

        void OnOpeningFinished() => SpeakOnce(IdOpening, StoryText.DlgOpening, urgent: true);

        void OnJournalClosed(int page)
        {
            if (Checkpoint.Restoring) return;
            if (page == -1 && GameState.Instance.HasRules)
                SpeakOnce(IdRulesClosed, StoryText.DlgRulesClosed);
            else if (page == -3 && GameState.Instance.IsCollected(StoryText.CardId))
                SpeakOnce(IdCardRead, StoryText.DlgCardRead);
        }

        void OnMusicBoxStarted(MusicBox box) => SpeakOnce(IdMusicBoxPlaying, StoryText.DlgMusicBoxPlaying, urgent: true);

        void OnChaseStarted(Component ghost)
        {
            if (m_Player != null) m_Player.CancelGlance();
            if (ghost != null && ghost.GetComponent<KamikazeEye>() != null)
                SpeakOnce(IdFirstVolacChase, StoryText.DlgFirstVolacChase, urgent: true);
        }

        void OnSharedAlert(Component source, Vector3 pos)
        {
            if (m_Player != null) m_Player.CancelGlance();
            SpeakOnce(IdFirstWatcherScream, StoryText.DlgFirstWatcherScream, urgent: true);
        }

        void OnHealthChanged(float delta, Component source)
        {
            if (delta < 0f && m_Player != null) m_Player.CancelGlance();
            if (delta < 0f && m_Health != null && !m_Health.IsDead && source is KamikazeEye)
                SpeakOnce(IdFirstVolacBurst, StoryText.DlgFirstVolacBurst, urgent: true);
        }

        void OnEffigyAwakened(EffigyAwakener a)
        {
            if (!Checkpoint.Restoring) SpeakOnce(IdEffigyAwake, StoryText.DlgEffigyAwake, urgent: true);
        }

        void OnEffigyEmpowered(EffigyAwakener a)
        {
            if (!Checkpoint.Restoring) SpeakOnce(IdEffigyEmpowered, StoryText.DlgEffigyEmpowered, urgent: true);
        }

        void OnDoorTransitioned(TransitionDoor door, PlayerController player) =>
            SpeakOnce(IdEnterRitualWing, StoryText.DlgEnterRitualWing, urgent: true);

        void OnStateChanged()
        {
            if (Checkpoint.Restoring) return;
            if (GameState.Instance.AllNotes)
                SpeakOnce(IdAllNotes, StoryText.DlgAllNotes);
        }

        void OnBookTaken()
        {
            string line = GameState.Instance.AllNotes ? StoryText.DlgBookTakenReady : StoryText.DlgBookTaken;
            SpeakOnce(IdBookTaken, line, urgent: true);
        }

        // ---------- Proximity Discoveries (+ Smooth Camera Glance) ----------

        void CheckDiscoveries()
        {
            if (!CanGlanceNow()) return;

            // 1. Eleanor (Healing Spirit) — highest emotional priority
            if (m_Spirit != null && m_Spirit.gameObject.activeInHierarchy && !GameState.Instance.HasSeenDialogue(IdSeeEleanor))
            {
                Vector3 target = m_Spirit.transform.position + Vector3.up * 1.15f;
                if (TryDiscovery(target, m_Spirit.transform, eleanorRange, minDistance: 0.6f))
                {
                    TriggerGlanceDialogue(IdSeeEleanor, StoryText.DlgSeeEleanor, target, 1.45f, -4.0f, urgent: true);
                    return;
                }
            }

            // 2. Eleanor's card by the bathroom sink
            if (m_Card != null && m_Card.gameObject.activeInHierarchy && !GameState.Instance.HasSeenDialogue(IdNearCard))
            {
                Vector3 target = m_Card.transform.position + Vector3.up * 0.08f;
                if (TryDiscovery(target, m_Card.transform, cardRange, minDistance: 0.7f))
                {
                    TriggerGlanceDialogue(IdNearCard, StoryText.DlgNearCard, target, 1.3f, -3.8f, urgent: false);
                    return;
                }
            }

            // 3. Music box in the kitchen
            if (m_MusicBox != null && m_MusicBox.gameObject.activeInHierarchy
                && m_MusicBox.Current == MusicBox.State.Closed
                && !GameState.Instance.HasSeenDialogue(IdNearMusicBox))
            {
                Vector3 target = m_MusicBox.transform.position + Vector3.up * 0.24f;
                if (TryDiscovery(target, m_MusicBox.transform, musicBoxRange, minDistance: 0.9f))
                {
                    TriggerGlanceDialogue(IdNearMusicBox, StoryText.DlgNearMusicBox, target, 1.3f, -3.5f, urgent: false);
                    return;
                }
            }

            // 4. First unlit house candle (outside Foyer, and waits until HUD is calm so early lines never pile up)
            if (!GameState.Instance.HasSeenDialogue(IdFirstCandle)
                && (m_Hud == null || (!m_Hud.IsDialogueActive && m_Hud.SecondsSinceDialogueEnded >= 2.0f)))
            {
                CandleLight closest = null;
                float bestSqr = candleRange * candleRange;
                Vector3 eye = m_Player.EyePosition;
                for (int i = 0; i < m_HouseCandles.Count; i++)
                {
                    var c = m_HouseCandles[i];
                    if (c == null || !c.isActiveAndEnabled || c.IsLit) continue;
                    Vector3 target = c.transform.position + Vector3.up * 0.3f;
                    float sqr = (target - eye).sqrMagnitude;
                    if (sqr < bestSqr && TryDiscovery(target, c.transform, candleRange, minDistance: 0.9f))
                    {
                        bestSqr = sqr;
                        closest = c;
                    }
                }
                if (closest != null)
                {
                    Vector3 target = closest.transform.position + Vector3.up * 0.3f;
                    TriggerGlanceDialogue(IdFirstCandle, StoryText.DlgFirstCandle, target, 1.2f, -3.0f, urgent: false);
                }
            }
        }

        void TriggerGlanceDialogue(string id, string line, Vector3 target, float duration, float fovDelta, bool urgent)
        {
            if (!SpeakOnce(id, line, urgent)) return;
            // Only turn the camera if Yelena isn't already staring right at the object.
            Vector3 toTarget = (target - m_Player.EyePosition).normalized;
            if (Vector3.Angle(m_Player.LookDirection, toTarget) > 8f)
                m_Player.GlanceAt(target, duration, fovDelta);
        }

        bool CanGlanceNow()
        {
            if (m_Player == null || m_Player.InputLocked || m_Player.IsHidden || m_Player.IsGlancing) return false;
            if (m_Health != null && m_Health.IsDead) return false;
            if (CutsceneDirector.IsPlaying || EleanorReunionScreen.IsOpen || JournalScreen.IsOpen || PauseMenu.IsOpen
                || EndingScreen.IsShowing || EndingScreen.TruthCardShowing) return false;
            if (AnyEnemyChasing()) return false;
            return true;
        }

        bool TryDiscovery(Vector3 target, Transform targetRoot, float maxDistance, float minDistance)
        {
            Vector3 eye = m_Player.EyePosition;
            Vector3 delta = target - eye;
            float dist = delta.magnitude;
            if (dist > maxDistance || dist < minDistance) return false;

            // Must be within peripheral/forward view so Yelena doesn't snap 180° behind her back.
            Vector3 flatFwd = m_Player.transform.forward;
            flatFwd.y = 0f;
            Vector3 flatDelta = delta;
            flatDelta.y = 0f;
            if (flatFwd.sqrMagnitude > 0.001f && flatDelta.sqrMagnitude > 0.001f)
            {
                if (Vector3.Angle(flatFwd, flatDelta) > glanceFieldAngle) return false;
            }

            return HasClearSight(eye, target, targetRoot);
        }

        static bool HasClearSight(Vector3 eye, Vector3 target, Transform targetRoot)
        {
            if (!Physics.Linecast(eye, target, out RaycastHit hit, GameLayers.SightBlockerMask, QueryTriggerInteraction.Ignore))
                return true;
            if (targetRoot != null && (hit.transform == targetRoot || hit.transform.IsChildOf(targetRoot)))
                return true;
            // Allow glancing if the ray clips the rim of the furniture right next to a small prop (e.g. sink/table).
            return Vector3.Distance(hit.point, target) <= 0.42f;
        }

        static bool AnyEnemyChasing()
        {
            for (int i = 0; i < GhostBrain.All.Count; i++)
            {
                var b = GhostBrain.All[i];
                if (b != null && b.isActiveAndEnabled && b.CurrentStateId == GhostStateId.Chase)
                    return true;
            }
            return false;
        }

        // ---------- Situational Reactions ----------

        void CheckSituational()
        {
            if (m_Player == null || m_Player.InputLocked || m_Health == null || m_Health.IsDead) return;
            if (CutsceneDirector.IsPlaying || EleanorReunionScreen.IsOpen || JournalScreen.IsOpen || PauseMenu.IsOpen || EndingScreen.IsShowing) return;

            if (m_Flashlight != null && m_Flashlight.Owned && m_Flashlight.IsOn
                && m_Flashlight.Charge > 0f && m_Flashlight.Charge < m_Flashlight.lowBattery
                && Time.time - m_LastBatteryLine >= situationalCooldown)
            {
                m_LastBatteryLine = Time.time;
                GameState.ShowDialogue(StoryText.DlgLowBattery);
            }

            if (m_Health.Normalized <= 0.30f && Time.time - m_LastHealthLine >= situationalCooldown)
            {
                m_LastHealthLine = Time.time;
                GameState.ShowDialogue(StoryText.DlgLowHealth);
            }
        }

        static bool SpeakOnce(string id, string line, bool urgent = false)
        {
            if (!GameState.Instance.MarkDialogueSeen(id)) return false;
            GameState.ShowDialogue(line, urgent);
            return true;
        }
    }
}
