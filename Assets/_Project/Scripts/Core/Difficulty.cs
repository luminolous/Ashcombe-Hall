using Ashcombe.AI;
using Ashcombe.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ashcombe.Core
{
    public enum Difficulty { Normal, Hard, Hardcore }

    /// <summary>The numbers a difficulty changes (Normal = as authored, all 1 / unchanged).</summary>
    public struct DifficultyProfile
    {
        public float senseRange;       // sight (dark + lit) and hearing, every enemy
        public float suspicionGain;    // sight and noise gains
        public float suspicionDecay;   // how fast suspicion falls
        public float effigyWake, effigyEmpower; // seconds from the start
        public float eyeDamage;        // fraction of max HP per burst
        public float eyeRespawn;       // seconds
        public float spiritHeal;       // fraction of max HP
        public float spiritRespawn;    // seconds
        public float collapseSeconds;  // Truth: time to reach the front door
        public bool checkpoints;
    }

    /// <summary>
    /// Normal / Hard / Hardcore (owner, 2026-10-25), chosen after Play. Hardcore = Hard's healing but sharper enemies,
    /// an earlier Effigy and no checkpoints. Applied to whatever is in a scene when it loads (enemies included while
    /// inactive); remembered between sessions as the last choice. The Effigy timer stays on the HUD in every mode.
    /// </summary>
    public static class GameDifficulty
    {
        const string k_Pref = "Ashcombe.Difficulty";
        static Difficulty? s_Current;

        public static Difficulty Current
        {
            get
            {
                s_Current ??= (Difficulty)Mathf.Clamp(PlayerPrefs.GetInt(k_Pref, 0), 0, 2);
                return s_Current.Value;
            }
            set
            {
                s_Current = value;
                PlayerPrefs.SetInt(k_Pref, (int)value);
                PlayerPrefs.Save();
            }
        }

        public static DifficultyProfile Profile => For(Current);

        public static DifficultyProfile For(Difficulty d) => d switch
        {
            Difficulty.Hard => new DifficultyProfile
            {
                senseRange = 1.2f, suspicionGain = 1.25f, suspicionDecay = 0.8f, effigyWake = 120f, effigyEmpower = 420f,
                eyeDamage = 0.4f, eyeRespawn = 25f, spiritHeal = 0.35f, spiritRespawn = 90f, collapseSeconds = 80f, checkpoints = true,
            },
            Difficulty.Hardcore => new DifficultyProfile
            {
                senseRange = 1.4f, suspicionGain = 1.5f, suspicionDecay = 0.65f, effigyWake = 60f, effigyEmpower = 300f,
                eyeDamage = 0.5f, eyeRespawn = 20f, spiritHeal = 0.35f, spiritRespawn = 90f, collapseSeconds = 70f, checkpoints = false,
            },
            _ => new DifficultyProfile
            {
                senseRange = 1f, suspicionGain = 1f, suspicionDecay = 1f, effigyWake = 180f, effigyEmpower = 600f,
                eyeDamage = 0.3f, eyeRespawn = 40f, spiritHeal = 0.5f, spiritRespawn = 60f, collapseSeconds = 90f, checkpoints = true,
            },
        };

        public static string Name(Difficulty d) => d.ToString();

        public static string Description(Difficulty d) => d switch
        {
            Difficulty.Hard => "The Bound see and hear further and forget slower. The Effigy wakes at minute 2. Less healing.",
            Difficulty.Hardcore => "Sharper still, the Effigy wakes at minute 1, and there are no checkpoints. Death means starting over.",
            _ => "The house as it was meant to be played. The Effigy wakes at minute 3. Checkpoints when it wakes.",
        };

        /// <summary>Applies the current difficulty to the scene that just loaded (once per load).</summary>
        public static void Apply(Scene scene)
        {
            var p = Profile;
            foreach (var perception in Object.FindObjectsByType<GhostPerception>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (perception.gameObject.scene != scene) continue;
                perception.litViewDistance *= p.senseRange;
                perception.darkViewDistance *= p.senseRange;
                perception.hearingMultiplier *= p.senseRange;
            }
            foreach (var s in Object.FindObjectsByType<SuspicionMeter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (s.gameObject.scene != scene) continue;
                s.sightGainPerSecond *= p.suspicionGain;
                s.footstepGain *= p.suspicionGain;
                s.impactGain *= p.suspicionGain;
                s.interactionGain *= p.suspicionGain;
                s.puzzleGain *= p.suspicionGain;
                s.decayPerSecond *= p.suspicionDecay;
            }
            foreach (var a in Object.FindObjectsByType<EffigyAwakener>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (a.gameObject.scene != scene) continue;
                a.wakeAfterSeconds = p.effigyWake;
                a.empowerAfterSeconds = p.effigyEmpower;
            }
            foreach (var eye in Object.FindObjectsByType<KamikazeEye>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (eye.gameObject.scene != scene) continue;
                eye.damageFraction = p.eyeDamage;
                eye.respawnSeconds = p.eyeRespawn;
            }
            foreach (var spirit in Object.FindObjectsByType<HealingSpirit>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (spirit.gameObject.scene == scene) spirit.healFraction = p.spiritHeal;
            foreach (var spawner in Object.FindObjectsByType<HealingSpiritSpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (spawner.gameObject.scene == scene) spawner.respawnSeconds = p.spiritRespawn;
            foreach (var c in Object.FindObjectsByType<CollapsePhase>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (c.gameObject.scene == scene) c.timeLimit = p.collapseSeconds;
        }

        // sceneLoaded runs after Awake and before Start: the Effigy's timer and the spirit spawner start with these values.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook()
        {
            s_Current = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Apply(scene);
    }
}
