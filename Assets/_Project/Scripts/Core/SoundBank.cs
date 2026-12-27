using UnityEngine;

namespace Ashcombe.Core
{
    /// <summary>
    /// Every sound the game uses, in one asset (<c>_Project/Data/SoundBank.asset</c>). <see cref="GameAudio"/> wires
    /// them into the scene at runtime. An empty slot simply stays silent; fill it and it plays, no setup needed.
    /// Noise for the AI is separate (NoiseSystem): these clips are only what the player hears.
    /// </summary>
    [CreateAssetMenu(menuName = "Ashcombe/Sound Bank", fileName = "SoundBank")]
    public class SoundBank : ScriptableObject
    {
        [Header("Player")]
        public AudioClip footsteps;
        [Tooltip("The flashlight switched on / off.")]
        public AudioClip flashlightClick;
        public AudioClip keyPickup;
        public AudioClip pagePickup;
        public AudioClip heal;
        [Tooltip("Heavy thud when the player collapses to the floor on death.")]
        public AudioClip bodyFall;

        [Header("House")]
        public AudioClip ambience;
        public AudioClip doorOpen;
        [Tooltip("A locked door opened with its key (Eleanor's bedroom).")]
        public AudioClip unlockKey;
        public AudioClip wardrobe;
        public AudioClip candleBurn;
        public AudioClip lightHum;
        public AudioClip bottleShatter;

        [Header("Enemies")]
        public AudioClip eyeHover;
        public AudioClip eyeBurst;
        public AudioClip gargoyleScream;
        public AudioClip effigyIdle;
        public AudioClip effigySearch;
        public AudioClip effigyChase;
        public AudioClip effigyWake;
        [Tooltip("Caught by the Effigy: the jumpscare sting (2D, loud).")]
        public AudioClip jumpscare;

        [Header("Puzzles")]
        public AudioClip musicBoxTune;
        public AudioClip gong;
        [Tooltip("A correct sigil plaque pressed in the Ritual Circle (pitched up 1..4).")]
        public AudioClip sigilPress;
        [Tooltip("All four sigil plaques solved in order in the Ritual Circle.")]
        public AudioClip sigilSolved;
        public AudioClip wrongCode;
        [Tooltip("The right code on the Ritual Wing lock.")]
        public AudioClip codeAccepted;
        public AudioClip collapseRumble;

        [Header("Screens")]
        [Tooltip("Atmospheric gothic swell for the intro narration and objective beats.")]
        public AudioClip introSting;
        [Tooltip("Heavy manor front door closing behind the player at the start of the Foyer cutscene.")]
        public AudioClip frontDoorClose;
        [Tooltip("Soft gothic chime cue played when a new dialogue line appears.")]
        public AudioClip dialogueCue;
        [Tooltip("Crisp vintage typewriter + warm woodwind voice tick for Yelena's dialogue.")]
        public AudioClip dialogueTick;
        [Tooltip("Ethereal glass-harmonic spirit voice tick for Eleanor's dialogue.")]
        public AudioClip dialogueEleanorTick;
        public AudioClip gameOver;
        public AudioClip endingGood;
        public AudioClip endingBad;
        public AudioClip music;
        public AudioClip uiClick;
        public AudioClip uiHover;

        [Header("Mix")]
        [Range(0f, 1f)] public float ambienceVolume = 0.35f;
        [Range(0f, 1f)] public float musicVolume = 0.6f;
        [Range(0f, 1f)] public float uiVolume = 0.5f;
    }
}
