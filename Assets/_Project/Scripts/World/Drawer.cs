using Ashcombe.Core;
using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// A drawer of the dining-room sideboard (owner, 2026-10-25): [E] slides it out or back. What lies in it (Note 3,
    /// the storage key, a bottle) is its child, so it comes out with it; while shut, the cabinet body blocks the aim.
    /// Rule 4: the house expects drawers shut, so a servant that sees one left open comes over and pushes it back.
    /// </summary>
    public class Drawer : MemoryObject, IInteractable
    {
        [Tooltip("Slide from shut to open, in the parent's space.")]
        public Vector3 openOffset = new Vector3(0f, 0f, 0.45f);
        public float slideSpeed = 1.6f;
        public float noiseRadius = 3f;
        [Tooltip("Shown in the prompt, e.g. \"top drawer\".")]
        public string drawerName = "drawer";

        public AudioSource audioSource;

        public bool IsOpen { get; private set; }
        public override bool IsDisturbed => IsOpen;
        public string Prompt => (IsOpen ? "Close the " : "Open the ") + drawerName;

        Vector3 m_Shut;
        float m_T, m_Target;
        bool m_HasShut;

        public override Vector3 NoticePoint
        {
            get
            {
                var r = GetComponentInChildren<Renderer>();
                return r != null ? r.bounds.center : transform.position;
            }
        }

        void Awake()
        {
            m_Shut = transform.localPosition;
            m_HasShut = true;
            SetContentLights(false);
        }

        void Update()
        {
            if (Mathf.Approximately(m_T, m_Target)) return;
            m_T = Mathf.MoveTowards(m_T, m_Target, slideSpeed * Time.deltaTime / Mathf.Max(0.01f, openOffset.magnitude));
            transform.localPosition = m_Shut + openOffset * Mathf.SmoothStep(0f, 1f, m_T);
            SetContentLights(m_T > 0.3f);
        }

        // A pickup's glint inside a shut drawer would shine through the cabinet (house lights cast no shadows).
        void SetContentLights(bool on)
        {
            foreach (var l in GetComponentsInChildren<Light>(true))
                if (l.enabled != on) l.enabled = on;
        }

        public bool CanInteract(GameObject interactor) => true;

        public void Interact(GameObject interactor)
        {
            SetOpen(!IsOpen);
            NoiseSystem.Emit(NoticePoint, noiseRadius, NoiseType.Interaction, gameObject);
            if (audioSource != null && audioSource.clip != null) audioSource.Play();
            MarkChanged();
        }

        public void SetOpen(bool open)
        {
            if (!m_HasShut) Awake();
            IsOpen = open;
            m_Target = open ? 1f : 0f;
        }

        /// <summary>Snap without sliding (checkpoint restore, tests).</summary>
        public void SnapOpen(bool open)
        {
            SetOpen(open);
            m_T = m_Target;
            transform.localPosition = m_Shut + openOffset * m_T;
            SetContentLights(open);
        }

        public override void Restore()
        {
            SetOpen(false);
            if (audioSource != null && audioSource.clip != null) audioSource.Play();
        }
    }
}
