using System.Collections;
using System.Linq;
using Ashcombe.AI;
using Ashcombe.Player;
using Ashcombe.Puzzles;
using Ashcombe.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ashcombe.Core
{
    /// <summary>
    /// Wires the <see cref="SoundBank"/> into the scene when the level starts: footsteps, doors, wardrobes, candles,
    /// lamp hum, eyes, gargoyle, the Effigy's voice, puzzles, ambience, UI clicks, game over and ending music.
    /// Works on whatever is in the scene (objects added by hand get sound too). Missing clips stay silent.
    /// Owner (2026-10-20): music only on the ending screen (and the menu later); in the house, ambience only.
    /// </summary>
    public class GameAudio : MonoBehaviour
    {
        public SoundBank bank;

        public static SoundBank Bank { get; private set; }

        AudioSource m_Ambience, m_Music, m_Ui;
        readonly System.Collections.Generic.Dictionary<AudioSource, float> m_Base =
            new System.Collections.Generic.Dictionary<AudioSource, float>();

        void Awake() => Bank = bank;

        void OnEnable()
        {
            PlayerCaughtHandler.GameOverShown += OnGameOver;
            GameEvents.EndingRequested += OnEnding;
            GameSettings.Changed += ApplyVolumes;
        }

        void OnDisable()
        {
            PlayerCaughtHandler.GameOverShown -= OnGameOver;
            GameEvents.EndingRequested -= OnEnding;
            GameSettings.Changed -= ApplyVolumes;
        }

        void Start()
        {
            if (bank == null) return;
            m_Ambience = Source2D("Ambience", bank.ambience, bank.ambienceVolume, loop: true);
            if (m_Ambience != null) m_Ambience.Play();
            m_Music = Source2D("Music", bank.music, bank.musicVolume, loop: true);
            m_Ui = Source2D("UI", null, bank.uiVolume, loop: false);
            if (m_Ui != null) m_Ui.ignoreListenerPause = true;

            WirePlayer();
            WireWorld();
            WireEnemies();
            WirePuzzles();
            WireUi();

            // Settings: every effect source scales with the SFX volume (authored volume kept as the base).
            foreach (var src in FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (src != m_Music && src.GetComponent<EnemyVoice>() == null) m_Base[src] = src.volume;
            ApplyVolumes();
        }

        void ApplyVolumes()
        {
            float sfx = GameSettings.SfxVolume;
            foreach (var kv in m_Base)
                if (kv.Key != null) kv.Key.volume = kv.Value * sfx;
            if (m_Music != null && m_Music.isPlaying && bank != null) m_Music.volume = MusicTarget;
        }

        float MusicTarget => bank.musicVolume * GameSettings.MusicVolume;

        // ---------- Wiring ----------

        void WirePlayer()
        {
            var player = PlayerController.Instance;
            if (player == null || bank.footsteps == null || player.footstepAudio != null) return;
            player.footstepAudio = Source3D(player.gameObject, bank.footsteps, 0.55f, 1f, 8f, loop: true, spatial: 0f);
        }

        void WireWorld()
        {
            foreach (var d in FindObjectsByType<Door>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (d.audioSource == null) d.audioSource = Source3D(d.gameObject, bank.doorOpen, 0.8f, 1.5f, 15f);
            foreach (var d in FindObjectsByType<TransitionDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (d.audioSource == null) d.audioSource = Source3D(d.gameObject, bank.doorOpen, 0.8f, 1.5f, 15f);
            foreach (var w in FindObjectsByType<HidingSpot>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (w.doorAudio == null) w.doorAudio = Source3D(w.gameObject, bank.wardrobe, 0.7f, 1.5f, 12f);
            // Sideboard drawers: the wardrobe's wooden creak, quieter and higher.
            foreach (var d in FindObjectsByType<Drawer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (d.audioSource == null)
                {
                    d.audioSource = Source3D(d.gameObject, bank.wardrobe, 0.45f, 1f, 8f);
                    if (d.audioSource != null) d.audioSource.pitch = 1.3f;
                }
            // Throwable detaches its impact source and destroys it after playing: keep it on a child.
            foreach (var t in FindObjectsByType<Throwable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.impactAudio == null && bank.bottleShatter != null)
                {
                    var child = new GameObject("Impact Audio");
                    child.transform.SetParent(t.transform, false);
                    t.impactAudio = Source3D(child, bank.bottleShatter, 0.9f, 2f, 25f);
                }
            foreach (var c in FindObjectsByType<CandleLight>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (c.burnAudio == null) c.SetBurnAudio(Source3D(c.gameObject, bank.candleBurn, 0.45f, 0.6f, 4f, loop: true));
            foreach (var c in FindObjectsByType<CollapsePhase>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (c.rumble == null) c.rumble = Source3D(c.gameObject, bank.collapseRumble, 0.8f, 1f, 10f, loop: true, spatial: 0f);
            foreach (var s in FindObjectsByType<HealingSpirit>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (s.healAudio == null) s.healAudio = Source3D(s.gameObject, bank.heal, 0.9f, 1f, 10f);

            WireLamps();
        }

        /// <summary>
        /// Lamp hum, short range (owner). The tutorial wall lamps already carry a buzz and a flame loop (20 m,
        /// custom rolloff): those are pulled in close; every other lamp light gets its own hum.
        /// </summary>
        void WireLamps()
        {
            var handled = new System.Collections.Generic.HashSet<Light>();
            foreach (var src in FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (src.clip == null || src.GetComponentInParent<CandleLight>(true) != null) continue;
                if (bank.candleBurn != null && src.clip == bank.candleBurn) Shorten(src, 0.6f, 4f, Mathf.Min(src.volume, 0.25f));
                if (bank.lightHum == null || src.clip != bank.lightHum) continue;
                Shorten(src, 0.5f, 3f, 0.22f);
                var light = src.GetComponentInChildren<Light>(true);
                if (light == null) light = src.GetComponentInParent<Light>(true);
                foreach (var l in src.GetComponentsInChildren<Light>(true)) handled.Add(l);
                if (light != null) handled.Add(light);
                if (src.GetComponent<LightHum>() == null) src.gameObject.AddComponent<LightHum>().Begin(light, src);
                LampCount++;
            }

            if (bank.lightHum == null) return;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.type == LightType.Directional || handled.Contains(l) || !IsLamp(l)) continue;
                var src = Source3D(l.gameObject, bank.lightHum, 0.22f, 0.5f, 3f, loop: true);
                src.time = Random.value * bank.lightHum.length * 0.9f;
                l.gameObject.AddComponent<LightHum>().Begin(l, src);
                LampCount++;
            }
        }

        static void Shorten(AudioSource src, float min, float max, float volume)
        {
            src.rolloffMode = AudioRolloffMode.Linear;
            src.spatialBlend = 1f;
            src.minDistance = min;
            src.maxDistance = max;
            src.volume = volume;
            src.dopplerLevel = 0f;
        }

        public int LampCount { get; private set; }

        /// <summary>
        /// Electric lamps only: the tutorial's flickering lamps and anything named "Lamp" (monster lamps, the exit
        /// lamp). Not candles, the gargoyle's gaze or fx lights.
        /// </summary>
        static bool IsLamp(Light l)
        {
            if (l.GetComponentInParent<CandleLight>(true) != null || l.GetComponentInParent<ProximityCandle>(true) != null
                || l.GetComponentInParent<Gargoyle>(true) != null) return false;
            for (var t = l.transform; t != null; t = t.parent)
            {
                if (t.GetComponents<MonoBehaviour>().Any(m => m != null && m.GetType().Name == "LightFlicker")) return true;
                if (t.name.IndexOf("lamp", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        void WireEnemies()
        {
            foreach (var eye in FindObjectsByType<KamikazeEye>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (eye.burstAudio == null && bank.eyeBurst != null) eye.burstAudio = Source3D(eye.gameObject, bank.eyeBurst, 1f, 2f, 25f);
                if (bank.eyeHover != null && eye.GetComponent<EnemyVoice>() == null)
                {
                    // A hover sound already placed on the eye model by hand: the voice takes over from it.
                    foreach (var old in eye.GetComponentsInChildren<AudioSource>(true))
                        if (old.clip == bank.eyeHover) old.enabled = false;
                    var v = eye.gameObject.AddComponent<EnemyVoice>();
                    v.idle = v.search = v.chase = bank.eyeHover;
                    v.volume = 0.5f;
                    v.maxDistance = 16f; // steep custom fall-off (EnemyVoice): clear within ~5 m, a whisper at the edge
                }
            }
            foreach (var g in FindObjectsByType<Gargoyle>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (g.screamAudio == null) g.screamAudio = Source3D(g.gameObject, bank.gargoyleScream, 0.7f, 3f, 60f); // owner: 30% quieter

            var awakener = FindAnyObjectByType<EffigyAwakener>(FindObjectsInactive.Include);
            if (awakener != null)
            {
                if (awakener.wakeAudio == null) awakener.wakeAudio = Source3D(awakener.gameObject, bank.effigyWake, 1f, 3f, 40f);
                if (awakener.effigy != null && awakener.effigy.GetComponent<EnemyVoice>() == null)
                {
                    var v = awakener.effigy.gameObject.AddComponent<EnemyVoice>();
                    v.idle = bank.effigyIdle;
                    v.search = bank.effigySearch;
                    v.chase = bank.effigyChase;
                    v.volume = 0.9f;
                    v.maxDistance = 26f;
                }
            }
        }

        void WirePuzzles()
        {
            foreach (var m in FindObjectsByType<MusicBox>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (m.tune == null) m.tune = Source3D(m.gameObject, bank.musicBoxTune, 0.9f, 1.5f, 25f); // 7.1 s, plays once inside the 8 s tune
            foreach (var s in FindObjectsByType<SigilCircle>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (s.gong == null) s.gong = Source3D(s.gameObject, bank.gong, 1f, 3f, 40f);
            foreach (var c in FindObjectsByType<CodeLock>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (c.clunk == null) c.clunk = Source3D(c.gameObject, bank.wrongCode, 0.8f, 1.5f, 12f);
        }

        void WireUi()
        {
            if (m_Ui == null) return;
            foreach (var doc in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
                doc.rootVisualElement?.Query<Button>().ForEach(b =>
                {
                    b.RegisterCallback<ClickEvent>(_ => PlayUi(bank.uiClick));
                    b.RegisterCallback<PointerEnterEvent>(_ => PlayUi(bank.uiHover));
                });
        }

        void PlayUi(AudioClip clip)
        {
            if (clip != null && m_Ui != null) m_Ui.PlayOneShot(clip);
        }

        // ---------- Screens ----------

        void OnGameOver(string reason)
        {
            SilenceWorld();
            if (m_Ambience != null) m_Ambience.Stop();
            Play2D(bank != null ? bank.gameOver : null, 1f);
        }

        void OnEnding(Ending ending)
        {
            if (bank == null) return;
            SilenceWorld();
            if (m_Ambience != null) StartCoroutine(FadeOut(m_Ambience, 1.5f));
            Play2D(ending == Ending.Possessed ? bank.endingBad : bank.endingGood, 1f);
            if (m_Music != null) StartCoroutine(MusicAfter(2.5f));
        }

        /// <summary>Screen up: the house goes quiet (enemy voices, candles, lamps, rumble).</summary>
        void SilenceWorld()
        {
            foreach (var v in FindObjectsByType<EnemyVoice>(FindObjectsSortMode.None)) v.enabled = false;
            foreach (var src in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
                if (src.loop && src.transform.parent != transform) src.Stop();
        }

        IEnumerator MusicAfter(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            m_Music.volume = 0f;
            m_Music.Play();
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 3f)
            {
                m_Music.volume = t * MusicTarget;
                yield return null;
            }
            m_Music.volume = MusicTarget;
        }

        static IEnumerator FadeOut(AudioSource s, float seconds)
        {
            float v = s.volume;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / seconds)
            {
                s.volume = v * (1f - t);
                yield return null;
            }
            s.Stop();
        }

        public bool AmbiencePlaying => m_Ambience != null && m_Ambience.isPlaying;
        public bool MusicPlaying => m_Music != null && m_Music.isPlaying;

        // ---------- Helpers ----------

        AudioSource Source2D(string name, AudioClip clip, float volume, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.clip = clip;
            s.volume = volume;
            s.loop = loop;
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            return s;
        }

        /// <summary>A 3D source on <paramref name="host"/> (null clip = silent slot, nothing created).</summary>
        static AudioSource Source3D(GameObject host, AudioClip clip, float volume, float minDistance, float maxDistance,
            bool loop = false, float spatial = 1f)
        {
            if (clip == null) return null;
            var s = host.AddComponent<AudioSource>();
            s.clip = clip;
            s.volume = volume;
            s.loop = loop;
            s.playOnAwake = false;
            s.spatialBlend = spatial;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = minDistance;
            s.maxDistance = maxDistance;
            s.dopplerLevel = 0f;
            return s;
        }

        /// <summary>One-shot at a point (for things that vanish as they make the sound: keys, notes).</summary>
        public static void PlayAt(AudioClip clip, Vector3 position, float volume = 1f)
        {
            if (clip != null) AudioSource.PlayClipAtPoint(clip, position, volume * GameSettings.SfxVolume);
        }

        public static void PlayAtPitched(AudioClip clip, Vector3 position, float volume = 1f, float pitch = 1f)
        {
            if (clip == null) return;
            var go = new GameObject("One Shot 3D");
            go.transform.position = position;
            var s = go.AddComponent<AudioSource>();
            s.clip = clip;
            s.volume = volume * GameSettings.SfxVolume;
            s.pitch = Mathf.Clamp(pitch, 0.25f, 3f);
            s.spatialBlend = 1f;
            s.minDistance = 2f;
            s.maxDistance = 18f;
            s.Play();
            Destroy(go, clip.length / Mathf.Max(0.25f, s.pitch) + 0.15f);
        }

        public static void Play2D(AudioClip clip, float volume = 1f)
        {
            if (clip == null) return;
            var go = new GameObject("One Shot");
            var s = go.AddComponent<AudioSource>();
            s.clip = clip;
            s.volume = volume * GameSettings.SfxVolume;
            s.spatialBlend = 0f;
            s.ignoreListenerPause = true;
            s.Play();
            Destroy(go, clip.length + 0.1f);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Bank = null;
    }
}
