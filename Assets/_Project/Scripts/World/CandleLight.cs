using Ashcombe.Core;
using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// Snuffable candle. Snuffing darkens the area (Rule 2 helps the player) but a ghost that
    /// sees an unlit candle knows something is wrong and relights it (Rule 4).
    /// Toggles every Light and ParticleSystem (flame) under it unless set explicitly.
    /// </summary>
    public class CandleLight : MemoryObject, IInteractable
    {
        [Tooltip("Lights toggled by this candle. Empty = all Lights in children.")]
        public Light[] lights;
        [Tooltip("Flame VFX toggled with the light. Empty = all ParticleSystems in children.")]
        public GameObject[] flames;
        [Tooltip("State the house expects (lit).")]
        public bool expectedLit = true;
        public bool startsLit = true;
        [Tooltip("Servants notice and put right this candle (Rule 4). Off for the house candles of the mirror " +
                 "puzzle: they start dark and the player lights them one by one.")]
        public bool watched = true;
        public float noiseRadius = 1.2f;

        public AudioSource audioSource;
        [Tooltip("Looping flame sound, plays while lit (wired by GameAudio).")]
        public AudioSource burnAudio;

        public bool IsLit { get; private set; }
        public override bool IsDisturbed => watched && IsLit != expectedLit;

        /// <summary>Stable id from the position (names repeat), for checkpoints.</summary>
        public string SaveId => $"{Mathf.RoundToInt(transform.position.x * 10f)},{Mathf.RoundToInt(transform.position.z * 10f)}";

        /// <summary>Checkpoint restore: set the state without noise or memory.</summary>
        public void RestoreLit(bool lit) => SetLit(lit);
        public string Prompt => IsLit ? "Snuff candle" : "Light candle";

        public override Vector3 NoticePoint =>
            lights != null && lights.Length > 0 && lights[0] != null ? lights[0].transform.position : transform.position + Vector3.up;

        void Awake()
        {
            if (lights == null || lights.Length == 0) lights = GetComponentsInChildren<Light>(true);
            if (flames == null || flames.Length == 0)
            {
                var systems = GetComponentsInChildren<ParticleSystem>(true);
                flames = new GameObject[systems.Length];
                for (int i = 0; i < systems.Length; i++) flames[i] = systems[i].gameObject;
            }
            SetLit(startsLit);
        }

        public bool CanInteract(GameObject interactor) => true;

        public void Interact(GameObject interactor)
        {
            SetLit(!IsLit);
            if (audioSource != null) audioSource.Play();
            NoiseSystem.Emit(NoticePoint, noiseRadius, NoiseType.Interaction, gameObject);
            MarkChanged();
        }

        public override void Restore() => SetLit(expectedLit);

        void SetLit(bool lit)
        {
            IsLit = lit;
            foreach (var l in lights)
                if (l != null) l.enabled = lit;
            foreach (var f in flames)
                if (f != null) f.SetActive(lit);
            if (burnAudio != null)
            {
                if (lit && !burnAudio.isPlaying) burnAudio.Play();
                else if (!lit) burnAudio.Stop();
            }
        }

        /// <summary>Hooks up the flame loop after load (GameAudio) and starts it if the candle already burns.</summary>
        public void SetBurnAudio(AudioSource source)
        {
            burnAudio = source;
            if (burnAudio != null && IsLit) burnAudio.Play();
        }
    }
}
