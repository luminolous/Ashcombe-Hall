using System;
using Ashcombe.Core;
using Ashcombe.World;
using UnityEngine;

namespace Ashcombe.Player
{
    /// <summary>
    /// The flashlight (owner, 2026-10-26). Found on the Foyer mantel at 80%; works only while held ([2], or [F] takes
    /// it out and switches it on). Drains only while on: a full battery lasts <see cref="batterySeconds"/>; batteries
    /// from the bag fill it again. Under 15% it sputters; empty, it dies. While it is on the player counts as lit
    /// (Rule 2: the Bound see what the light shows them), and a Volac facing the beam comes to see what it is.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public class PlayerFlashlight : MonoBehaviour
    {
        public static PlayerFlashlight Instance { get; private set; }

        [Tooltip("Seconds of light from a full battery.")]
        public float batterySeconds = 150f;
        [Range(0f, 1f)] public float lowBattery = 0.15f;
        public float range = 30f;
        public float spotAngle = 72f;
        public float innerSpotAngle = 42f;
        public float intensity = 18f;
        public Color color = new Color(1f, 0.95f, 0.84f);
        [Tooltip("Length of the flashlight in the hand, metres.")]
        public float inHandLength = 0.3f;
        [Tooltip("Beam strength during the Effigy's jumpscare (its face is under a metre away), times intensity.")]
        [Range(0.05f, 1f)] public float scareIntensity = 0.28f;
        [Tooltip("Where the flashlight sits during the jumpscare (camera pivot space): the lower right corner of the squeezed view.")]
        public Vector3 scareHoldPosition = new Vector3(0.17f, -0.12f, 0.34f);
        [Tooltip("How far the flashlight trembles in the hand during the jumpscare, metres.")]
        public float scareTremble = 0.012f;

        public bool Owned { get; private set; }
        public bool IsOn { get; private set; }
        /// <summary>The Effigy's jumpscare with the light on: the beam stays on its face (owner, 2026-10-26).</summary>
        public bool Scaring => m_ScareFace != null;
        /// <summary>Battery, 0..1.</summary>
        public float Charge { get; private set; }
        public Texture2D Icon { get; private set; }
        public Light Beam => m_Beam;
        public Vector3 BeamOrigin => m_Beam != null ? m_Beam.transform.position : transform.position;
        public Vector3 BeamForward => m_Beam != null ? m_Beam.transform.forward : transform.forward;

        public event Action Changed;

        PlayerController m_Player;
        PlayerInputReader m_Input;
        PlayerInventory m_Inventory;
        Light m_Beam;
        Transform m_Hold;
        GameObject m_Model;
        float m_Flicker;
        Transform m_ScareFace;
        Vector3 m_HoldPos;
        Vector3 m_BeamPos;
        Quaternion m_HoldRot;

        void Awake()
        {
            Instance = this;
            m_Player = GetComponent<PlayerController>();
            m_Input = GetComponent<PlayerInputReader>();
            m_Inventory = PlayerInventory.Of(gameObject);
            Transform pivot = m_Player.cameraPivot != null ? m_Player.cameraPivot : transform;

            m_Beam = new GameObject("Flashlight Beam").AddComponent<Light>();
            m_Beam.transform.SetParent(pivot, false);
            m_Beam.transform.localPosition = new Vector3(0.22f, -0.2f, 0.35f);
            m_BeamPos = m_Beam.transform.localPosition;
            m_Beam.type = LightType.Spot;
            m_Beam.range = range;
            m_Beam.spotAngle = spotAngle;
            m_Beam.innerSpotAngle = innerSpotAngle;
            m_Beam.intensity = intensity;
            m_Beam.color = color;
            m_Beam.shadows = LightShadows.Soft;
            m_Beam.enabled = false;

            m_Hold = new GameObject("FlashlightHoldPoint").transform;
            m_Hold.SetParent(pivot, false);
            m_Hold.localPosition = new Vector3(0.3f, -0.34f, 0.55f);
            m_Hold.localRotation = Quaternion.Euler(4f, -6f, 0f);
            m_HoldPos = m_Hold.localPosition;
            m_HoldRot = m_Hold.localRotation;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Taken from the mantel: into the flashlight slot, in the hand if it was empty.</summary>
        public void Give(FlashlightPickup item, float charge)
        {
            Owned = true;
            Charge = Mathf.Clamp01(charge);
            Icon = item.icon;
            if (item.cookie != null) m_Beam.cookie = item.cookie;
            m_Model = item.TakeModel(m_Hold, inHandLength);
            m_Inventory.HoldIfFree(Hand.Light);
            Changed?.Invoke();
        }

        public void Refill()
        {
            Charge = 1f;
            Changed?.Invoke();
        }

        /// <summary>Checkpoint restore.</summary>
        public void SetCharge(float charge)
        {
            Charge = Mathf.Clamp01(charge);
            Changed?.Invoke();
        }

        /// <summary>
        /// Caught by the Effigy: if the light is on it stays on, steady on <paramref name="face"/>, and the flashlight
        /// stays in the hand, trembling. Off, nothing changes (the scare stays dark). Returns whether it is lit.
        /// </summary>
        public bool BeginScare(Transform face)
        {
            if (!IsOn || face == null) return false;
            m_ScareFace = face;
            m_Beam.intensity = intensity * scareIntensity;
            // Into the corner of the view, the beam from its lens: the face is lit from the front, not the shoulder.
            m_Beam.transform.localPosition = scareHoldPosition + new Vector3(0f, 0.02f, 0.12f);
            if (m_Model != null) m_Model.SetActive(true);
            return true;
        }

        /// <summary>The hard cut to black: the light goes with everything else (no click: it is silence).</summary>
        public void EndScare()
        {
            if (m_ScareFace == null) return;
            m_ScareFace = null;
            m_Hold.localPosition = m_HoldPos;
            m_Hold.localRotation = m_HoldRot;
            m_Beam.transform.localRotation = Quaternion.identity;
            m_Beam.transform.localPosition = m_BeamPos;
            IsOn = false;
            m_Beam.enabled = false;
            m_Beam.intensity = intensity;
            if (m_Model != null) m_Model.SetActive(false);
            Changed?.Invoke();
        }

        void Update()
        {
            if (!Owned) return;
            if (m_ScareFace != null)
            {
                SyncScareAim();
                return;
            }
            bool held = m_Inventory.Active == Hand.Light && !m_Player.IsHidden && !PlayerHealth.Of(gameObject).IsDead;
            if (m_Model != null) m_Model.SetActive(held);
            if (!held && IsOn) SetOn(false);

            if (m_Input != null && !m_Player.InputLocked && !m_Player.IsHidden && m_Input.FlashlightPressed)
            {
                if (m_Inventory.Active != Hand.Light)
                {
                    m_Inventory.Select(Hand.Light);
                    SetOn(true);
                }
                else SetOn(!IsOn);
            }

            if (!IsOn) return;
            Charge = Mathf.Max(0f, Charge - Time.deltaTime / Mathf.Max(1f, batterySeconds));
            if (Charge <= 0f)
            {
                SetOn(false);
                GameState.ShowToast("The flashlight dies.");
                return;
            }
            // Low battery: the beam sputters.
            float k = 1f;
            if (Charge < lowBattery)
            {
                m_Flicker -= Time.deltaTime;
                if (m_Flicker <= 0f) m_Flicker = UnityEngine.Random.Range(0.05f, 0.5f);
                k = m_Flicker < 0.08f ? UnityEngine.Random.Range(0.05f, 0.4f) : Mathf.Lerp(0.45f, 1f, Charge / lowBattery);
            }
            m_Beam.intensity = intensity * k;
        }

        void LateUpdate()
        {
            // Keep the flashlight beam locked dead-center on the Effigy's face AFTER Jumpscare updates positions.
            if (Owned && m_ScareFace != null) SyncScareAim();
        }

        /// <summary>Immediately aligns the beam and trembling hand to the Effigy's face on the current frame.</summary>
        public void SyncScareAim()
        {
            if (m_ScareFace == null) return;
            // No drain, no flicker: a steady beam on the face, a shaking hand.
            Vector3 toFace = m_ScareFace.position - m_Beam.transform.position;
            if (toFace.sqrMagnitude > 0.0001f)
                m_Beam.transform.rotation = Quaternion.LookRotation(toFace);
            float t = Time.time * 22f;
            m_Hold.localPosition = scareHoldPosition + new Vector3(Mathf.PerlinNoise(t, 0.1f) - 0.5f, Mathf.PerlinNoise(0.3f, t) - 0.5f, 0f) * (2f * scareTremble);
            Vector3 holdToFace = m_ScareFace.position - m_Hold.position;
            if (holdToFace.sqrMagnitude > 0.0001f)
                m_Hold.rotation = Quaternion.LookRotation(holdToFace)
                    * Quaternion.Euler((Mathf.PerlinNoise(t, 0.7f) - 0.5f) * 5f, (Mathf.PerlinNoise(0.9f, t) - 0.5f) * 5f, 0f);
        }

        public void SetOn(bool on)
        {
            if (on && (!Owned || Charge <= 0f))
            {
                if (Owned) GameState.ShowToast("The battery is dead.");
                return;
            }
            if (IsOn == on) return;
            IsOn = on;
            m_Beam.enabled = on;
            m_Beam.intensity = intensity;
            GameAudio.Play2D(GameAudio.Bank != null ? GameAudio.Bank.flashlightClick : null, 0.5f);
            Changed?.Invoke();
        }

        public static PlayerFlashlight Of(GameObject player)
        {
            var f = player.GetComponent<PlayerFlashlight>();
            return f != null ? f : player.AddComponent<PlayerFlashlight>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Instance = null;
    }
}
