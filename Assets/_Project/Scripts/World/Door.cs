using System.Linq;
using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;
using UnityEngine.AI;

namespace Ashcombe.World
{
    /// <summary>
    /// Hinged door. Opens away from whoever uses it. A closed door blocks sight; ghosts pass
    /// through doors (they are spirits — the NavMesh ignores the Interactable layer).
    /// Rule 4: a door left in the wrong state is noticed by ghosts.
    /// </summary>
    public class Door : MemoryObject, IInteractable
    {
        [Tooltip("Rotating part. Its children hold the panel and colliders.")]
        public Transform hinge;
        public float openAngle = 95f;
        public float swingSpeed = 180f;
        [Tooltip("State the house expects. Leaving it otherwise raises suspicion.")]
        public bool expectedOpen;
        public bool startsOpen;
        public float noiseRadius = 3.75f;

        [Header("Lock")]
        [Tooltip("Locked doors can't be opened by the player until Unlock() is called (key, code, story).")]
        public bool locked;
        public string lockedPrompt = "Locked";
        [Tooltip("Noise of rattling a locked handle.")]
        public float rattleNoiseRadius = 2.25f;
        [Tooltip("Key id that unlocks this door when the player carries it (empty = only Unlock() from script).")]
        public string requiredKey = "";
        [Tooltip("Unlocking removes the door entirely (it was barred, not just shut).")]
        public bool vanishOnUnlock;
        [Tooltip("While locked, ghosts can't path through either (they normally pass doors).")]
        public bool blockGhostsWhileLocked = true;
        public float unlockNoiseRadius = 4f;

        public AudioSource audioSource;

        public bool IsOpen { get; private set; }
        public override bool IsDisturbed => IsOpen != expectedOpen;
        public string Prompt => locked ? LockedPrompt() : IsOpen ? "Close door" : "Open door";

        /// <summary>"Unlock" with the right key in hand; otherwise what is missing (owner, 2026-10-26).</summary>
        string LockedPrompt()
        {
            var player = PlayerController.Instance;
            if (player == null || string.IsNullOrEmpty(requiredKey)) return lockedPrompt;
            var inv = PlayerInventory.Of(player.gameObject);
            if (inv.HoldsKey(requiredKey)) return "Unlock";
            var key = inv.HeldKeys.FirstOrDefault(k => k.keyId == requiredKey);
            if (key == null) return lockedPrompt;
            return inv.KeyEquipped(requiredKey) ? $"Locked — hold the {key.displayName} [1]" : $"Locked — put the {key.displayName} in the key slot [R]";
        }

        /// <summary>Raised when the player tries a locked door (UI hint, puzzle hooks).</summary>
        public event System.Action<Door> OnLockedAttempt;
        public event System.Action<Door> OnUnlocked;

        NavMeshObstacle m_Block;

        public override Vector3 NoticePoint
        {
            get
            {
                var r = GetComponentInChildren<Renderer>();
                return r != null ? r.bounds.center : transform.position + Vector3.up;
            }
        }

        float m_TargetAngle;
        float m_Angle;

        void Awake()
        {
            if (hinge == null) hinge = transform;
            IsOpen = startsOpen;
            m_TargetAngle = m_Angle = startsOpen ? openAngle : 0f;
            ApplyAngle();
            if (locked && blockGhostsWhileLocked) CreateGhostBlock();
        }

        /// <summary>Carves the doorway out of the NavMesh so ghosts stay on their side while it's locked.</summary>
        void CreateGhostBlock()
        {
            var col = GetComponentInChildren<Collider>();
            if (col == null) return;
            Bounds b = col.bounds;
            var go = new GameObject("GhostBlock");
            go.transform.SetParent(transform, false);
            go.transform.position = b.center;
            go.transform.rotation = Quaternion.identity;
            m_Block = go.AddComponent<NavMeshObstacle>();
            m_Block.shape = NavMeshObstacleShape.Box;
            m_Block.size = new Vector3(Mathf.Max(b.size.x, 0.6f), b.size.y, Mathf.Max(b.size.z, 0.6f));
            m_Block.carving = true;
        }

        void Update()
        {
            if (Mathf.Approximately(m_Angle, m_TargetAngle)) return;
            m_Angle = Mathf.MoveTowards(m_Angle, m_TargetAngle, swingSpeed * Time.deltaTime);
            ApplyAngle();
        }

        void ApplyAngle() => hinge.localRotation = Quaternion.Euler(0f, m_Angle, 0f);

        public bool CanInteract(GameObject interactor) => true;

        public void Interact(GameObject interactor)
        {
            if (locked)
            {
                var inv = PlayerInventory.Of(interactor);
                if (inv.HoldsKey(requiredKey))
                {
                    var usedKey = inv.KeySlot;
                    bool cutsceneStarted = CutsceneDirector.Instance != null
                        && CutsceneDirector.Instance.PlayKeyDoorUnlock(this, interactor, usedKey);
                    inv.UseKey(requiredKey); // the lock keeps the key
                    Unlock();
                    if (!cutsceneStarted)
                        GameAudio.PlayAt(GameAudio.Bank != null ? GameAudio.Bank.unlockKey : null, NoticePoint);
                    NoiseSystem.Emit(NoticePoint, unlockNoiseRadius, NoiseType.Interaction, gameObject);
                    if (vanishOnUnlock)
                    {
                        if (!cutsceneStarted && audioSource != null && audioSource.clip != null)
                            AudioSource.PlayClipAtPoint(audioSource.clip, NoticePoint, audioSource.volume);
                        gameObject.SetActive(false);
                    }
                    else if (!cutsceneStarted && audioSource != null) audioSource.Play();
                    return;
                }
                NoiseSystem.Emit(NoticePoint, rattleNoiseRadius, NoiseType.Interaction, gameObject);
                OnLockedAttempt?.Invoke(this);
                return;
            }

            if (IsOpen) Close();
            else Open(interactor.transform.position);

            if (audioSource != null) audioSource.Play();
            NoiseSystem.Emit(NoticePoint, noiseRadius, NoiseType.Interaction, gameObject);
            MarkChanged();
        }

        /// <summary>Swing away from <paramref name="from"/>.</summary>
        public void Open(Vector3 from)
        {
            // +angle swings the panel toward -forward, so open positive when the user is in front.
            Vector3 local = transform.InverseTransformPoint(from);
            m_TargetAngle = local.z >= 0f ? openAngle : -openAngle;
            IsOpen = true;
        }

        public void Unlock()
        {
            if (!locked) return;
            locked = false;
            if (m_Block != null) Destroy(m_Block.gameObject);
            GameState.Instance.RecordDoorUnlocked(name);
            OnUnlocked?.Invoke(this);
        }

        public void Close()
        {
            m_TargetAngle = 0f;
            IsOpen = false;
        }

        public override void Restore()
        {
            if (expectedOpen) Open(transform.position + transform.forward);
            else Close();
            if (audioSource != null) audioSource.Play();
        }
    }
}
