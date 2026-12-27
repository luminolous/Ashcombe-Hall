using System;
using System.Collections;
using Ashcombe.Core;
using Ashcombe.World;
using UnityEngine;

namespace Ashcombe.Player
{
    public enum Gait
    {
        Crouch,
        Walk,
        Run
    }

    /// <summary>
    /// First-person movement with three gaits. Each gait has its own speed and footstep
    /// noise radius (Rule 1: "Walk, never run"). Also owns mouse look and the hidden state
    /// used by hiding spots.
    /// </summary>
    [RequireComponent(typeof(CharacterController), typeof(PlayerInputReader))]
    public class PlayerController : MonoBehaviour
    {
        [Serializable]
        public struct GaitSettings
        {
            public float speed;
            [Tooltip("Radius in metres within which a ghost can hear a footstep.")]
            public float noiseRadius;
            [Tooltip("Seconds between footsteps (noise events and head bob cycle).")]
            public float stepInterval;
            [Tooltip("Vertical head bob amplitude in metres.")]
            public float bobAmplitude;
        }

        public static PlayerController Instance { get; private set; }

        [Header("Gaits")]
        public GaitSettings crouch = new GaitSettings { speed = 1.5f, noiseRadius = 1.5f, stepInterval = 0.75f, bobAmplitude = 0.022f };
        public GaitSettings walk = new GaitSettings { speed = 3.0f, noiseRadius = 5.25f, stepInterval = 0.55f, bobAmplitude = 0.045f };
        public GaitSettings run = new GaitSettings { speed = 6.3f, noiseRadius = 13.5f, stepInterval = 0.33f, bobAmplitude = 0.08f };

        [Header("Stamina")]
        public float maxStamina = 100f;
        [Tooltip("Stamina per second while running.")]
        public float sprintStaminaCost = 20f;
        public float jumpStaminaCost = 22f;
        [Tooltip("Stamina per second regained while not running or jumping.")]
        public float staminaRegen = 25f;
        [Tooltip("Seconds after running/jumping before stamina starts to refill.")]
        public float staminaRegenDelay = 1f;
        [Tooltip("Once empty, running is blocked until stamina is back to this.")]
        public float exhaustedRecover = 25f;

        [Header("Jump")]
        public float jumpHeight = 1.3f;
        [Tooltip("Noise radius of landing from a jump or fall (Rule 1: every sound carries).")]
        public float landNoiseRadius = 6.5f;
        [Tooltip("Air time below this lands silently (steps, small drops).")]
        public float minAirTimeForNoise = 0.25f;

        [Header("Look")]
        [Tooltip("Camera pivot at eye height, child of the player.")]
        public Transform cameraPivot;
        [Tooltip("Degrees per pixel of mouse movement.")]
        public float mouseSensitivity = 0.12f;
        [Tooltip("Degrees per second at full gamepad stick.")]
        public float stickSensitivity = 160f;
        public float pitchLimit = 80f;
        [Tooltip("While hidden, how far (degrees) the view can turn away from the hiding spot's opening.")]
        public float hiddenYawLimit = 50f;

        [Header("Body")]
        public float standingHeight = 2.7f;
        [Header("Camera feel (owner, 2026-10-25)")]
        [Tooltip("Extra field of view while running, degrees.")]
        public float sprintFovBoost = 6f;
        [Tooltip("Side-to-side sway of the head bob, as a fraction of its height.")]
        public float bobSway = 0.6f;
        [Tooltip("Roll of the head with each step, degrees at a run.")]
        public float bobRoll = 0.6f;
        [Tooltip("Lean while strafing, degrees.")]
        public float strafeRoll = 1.2f;
        [Tooltip("Breathing while standing still: height, metres (x3 when out of breath).")]
        public float breathAmplitude = 0.006f;
        [Tooltip("Dip of the view on landing per second in the air, metres (capped at 0.2).")]
        public float landKick = 0.35f;

        public float crouchHeight = 1.65f;
        public float standingEyeHeight = 2.4f;
        public float crouchEyeHeight = 1.45f;
        [Tooltip("Eye height while hiding inside a wardrobe (aligned with the slatted door peepholes).")]
        public float hidingEyeHeight = 1.85f;
        public float heightLerpSpeed = 10f;
        public float acceleration = 12f;

        [Header("Audio (optional)")]
        public AudioSource footstepAudio;

        public Gait CurrentGait { get; private set; } = Gait.Walk;
        public bool IsMoving { get; private set; }
        public bool IsHidden { get; private set; }
        public bool IsGlancing => m_Glancing;
        public bool IsThrownFromWardrobe { get; private set; }
        public bool IsCrouching => CurrentGait == Gait.Crouch;
        public GaitSettings CurrentSettings => SettingsFor(CurrentGait);

        public float Stamina { get; private set; }
        public float StaminaNormalized => maxStamina > 0f ? Stamina / maxStamina : 0f;
        /// <summary>Ran the tank dry: no running until <see cref="exhaustedRecover"/> is back.</summary>
        public bool IsExhausted { get; private set; }
        public bool IsGrounded => m_Controller.isGrounded;

        /// <summary>Noise radius of the player's current movement; 0 when standing still or hidden.</summary>
        public float CurrentNoiseRadius => IsMoving && !IsHidden ? CurrentSettings.noiseRadius : 0f;

        /// <summary>World position of the eyes. Ghost sight raycasts should target this and <see cref="ChestPosition"/>.</summary>
        public Vector3 EyePosition => cameraPivot != null ? cameraPivot.position : transform.position + Vector3.up * standingEyeHeight;
        public Vector3 ChestPosition => transform.position + Vector3.up * (m_Controller.height * 0.6f);

        /// <summary>Forward direction the player is looking (includes pitch).</summary>
        public Vector3 LookDirection => cameraPivot != null ? cameraPivot.forward : transform.forward;

        /// <summary>Hide spot currently occupied, null when not hidden.</summary>
        public Component CurrentHideSpot { get; private set; }

        public event Action<bool> OnHiddenChanged;

        /// <summary>Blocks movement and look (transitions, scripted moments). Camera keeps its pose.</summary>
        public bool InputLocked { get; set; }

        CharacterController m_Controller;
        PlayerInputReader m_Input;
        Vector3 m_Velocity;
        float m_VerticalSpeed;
        bool m_CrouchToggled;
        float m_StepTimer;
        float m_BobPhase;
        float m_BobWeight, m_BreathPhase, m_Land, m_LandVelocity, m_Roll, m_BaseFov;
        Camera m_Camera;
        float m_Yaw;
        float m_Pitch;
        float m_HiddenYawCentre;
        float m_EyeHeight;
        float m_LastStaminaUse = -999f;
        float m_AirTime;
        bool m_WasGrounded = true;
        bool m_Glancing;
        Vector3 m_GlanceTarget;
        float m_GlanceElapsed, m_GlanceDuration, m_GlanceFovDelta;
        float m_GlanceStartYaw, m_GlanceStartPitch;

        void Awake()
        {
            Instance = this;
            m_Controller = GetComponent<CharacterController>();
            m_Input = GetComponent<PlayerInputReader>();

            m_Yaw = transform.eulerAngles.y;
            m_EyeHeight = standingEyeHeight;
            Stamina = maxStamina;
            SetBodyHeight(standingHeight);
        }

        void OnEnable() => LockCursor(true);
        void OnDisable() => LockCursor(false);

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            UpdateCursor();

            if (InputLocked)
            {
                IsMoving = false;
                m_Velocity = Vector3.zero;
                if (footstepAudio != null && footstepAudio.isPlaying) footstepAudio.Stop();
                return;
            }

            UpdateLook();

            if (IsHidden)
            {
                IsMoving = false;
                m_Velocity = Vector3.zero;
                m_EyeHeight = Mathf.Lerp(m_EyeHeight, hidingEyeHeight, 1f - Mathf.Exp(-heightLerpSpeed * Time.deltaTime));
                UpdateStamina(); // catching your breath in the wardrobe
                UpdateCamera();
                return;
            }

            UpdateGait();
            UpdateJump();
            UpdateMovement();
            UpdateVoidRescue();
            UpdateStamina();
            UpdateFootsteps();
            UpdateBody();
            UpdateCamera();
        }

        /// <summary>
        /// Smoothly turns Yelena's view toward a discovery target (candle, music box, Eleanor's card, Eleanor)
        /// with a subtle focus zoom, without locking movement or snapping back afterwards.
        /// </summary>
        public void GlanceAt(Vector3 worldTarget, float duration = 1.25f, float fovDelta = -3.5f)
        {
            if (InputLocked || IsHidden) return;
            m_Glancing = true;
            m_GlanceTarget = worldTarget;
            m_GlanceElapsed = 0f;
            m_GlanceDuration = Mathf.Max(0.35f, duration);
            m_GlanceFovDelta = fovDelta;
            m_GlanceStartYaw = m_Yaw;
            m_GlanceStartPitch = m_Pitch;
        }

        public void CancelGlance() => m_Glancing = false;

        // ---------- Look ----------

        void UpdateLook()
        {
            if (m_Glancing)
            {
                // Yield immediately if the player turns away sharply or sprints
                if (m_Input != null && (m_Input.LookMouse.sqrMagnitude > 320f || m_Input.SprintHeld))
                {
                    m_Glancing = false;
                }
                else
                {
                    m_GlanceElapsed += Time.deltaTime;
                    float u = Mathf.Clamp01(m_GlanceElapsed / m_GlanceDuration);
                    Vector3 dir = m_GlanceTarget - EyePosition;
                    if (dir.sqrMagnitude > 0.001f)
                    {
                        float targetYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                        float horiz = Mathf.Sqrt(dir.x * dir.x + dir.z * dir.z);
                        float targetPitch = Mathf.Clamp(-Mathf.Atan2(dir.y, Mathf.Max(0.001f, horiz)) * Mathf.Rad2Deg, -pitchLimit, pitchLimit);

                        // Quintic ease into focus over the first 60%, then softly hold focus
                        float turnT = Mathf.Clamp01(u / 0.62f);
                        float ease = turnT * turnT * turnT * (turnT * (turnT * 6f - 15f) + 10f);
                        float yawDelta = Mathf.DeltaAngle(m_GlanceStartYaw, targetYaw);
                        m_Yaw = m_GlanceStartYaw + yawDelta * ease;
                        m_Pitch = Mathf.Lerp(m_GlanceStartPitch, targetPitch, ease);
                        transform.rotation = Quaternion.Euler(0f, m_Yaw, 0f);
                    }
                    if (u >= 1f) m_Glancing = false;
                    return;
                }
            }

            if (Cursor.lockState != CursorLockMode.Locked) return;

            Vector2 look = (m_Input.LookMouse * mouseSensitivity + m_Input.LookStick * (stickSensitivity * Time.deltaTime))
                           * GameSettings.MouseSensitivity;
            m_Yaw += look.x;
            m_Pitch = Mathf.Clamp(m_Pitch - look.y, -pitchLimit, pitchLimit);

            if (IsHidden)
            {
                float offset = Mathf.Clamp(Mathf.DeltaAngle(m_HiddenYawCentre, m_Yaw), -hiddenYawLimit, hiddenYawLimit);
                m_Yaw = m_HiddenYawCentre + offset;
            }

            transform.rotation = Quaternion.Euler(0f, m_Yaw, 0f);
        }

        void UpdateCursor()
        {
            if (InputLocked) return; // menus (journal) own the cursor
            if (m_Input.PausePressed && !PauseMenuPresent) LockCursor(false);
            else if (Cursor.lockState != CursorLockMode.Locked && m_Input.ThrowPressed) LockCursor(true);
        }

        /// <summary>Set by the pause menu: then Esc opens it instead of just freeing the cursor.</summary>
        public static bool PauseMenuPresent { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetPauseFlag() => PauseMenuPresent = false;

        public static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        // ---------- Movement ----------

        void UpdateGait()
        {
            if (m_Input.CrouchPressed)
            {
                if (m_CrouchToggled && !CanStandUp()) { /* stay crouched under low cover */ }
                else m_CrouchToggled = !m_CrouchToggled;
            }

            bool wantsMove = m_Input.Move.sqrMagnitude > 0.01f;

            // Sprinting cancels crouch, like most stealth games. Needs stamina.
            if (m_Input.SprintHeld && wantsMove && !IsExhausted && Stamina > 0f && (!m_CrouchToggled || CanStandUp()))
            {
                m_CrouchToggled = false;
                CurrentGait = Gait.Run;
            }
            else
            {
                CurrentGait = m_CrouchToggled ? Gait.Crouch : Gait.Walk;
            }
        }

        void UpdateJump()
        {
            if (!m_Input.JumpPressed || !m_Controller.isGrounded || Stamina < jumpStaminaCost) return;
            if (m_CrouchToggled)
            {
                if (!CanStandUp()) return;
                m_CrouchToggled = false;
                CurrentGait = Gait.Walk;
            }
            m_VerticalSpeed = Mathf.Sqrt(2f * jumpHeight * -Physics.gravity.y);
            Stamina -= jumpStaminaCost;
            m_LastStaminaUse = Time.time;
        }

        void UpdateStamina()
        {
            if (CurrentGait == Gait.Run && IsMoving)
            {
                Stamina = Mathf.Max(0f, Stamina - sprintStaminaCost * Time.deltaTime);
                m_LastStaminaUse = Time.time;
            }
            else if (Time.time - m_LastStaminaUse >= staminaRegenDelay && (m_Controller.isGrounded || IsHidden))
            {
                Stamina = Mathf.Min(maxStamina, Stamina + staminaRegen * Time.deltaTime);
            }

            if (Stamina <= 0f) IsExhausted = true;
            else if (IsExhausted && Stamina >= exhaustedRecover) IsExhausted = false;
        }

        void UpdateMovement()
        {
            Vector2 input = Vector2.ClampMagnitude(m_Input.Move, 1f);
            Vector3 wish = transform.right * input.x + transform.forward * input.y;
            Vector3 target = wish * CurrentSettings.speed;

            m_Velocity = Vector3.MoveTowards(m_Velocity, target, acceleration * CurrentSettings.speed * Time.deltaTime);

            if (m_Controller.isGrounded && m_VerticalSpeed < 0f) m_VerticalSpeed = -2f;
            m_VerticalSpeed += Physics.gravity.y * Time.deltaTime;

            m_Controller.Move((m_Velocity + Vector3.up * m_VerticalSpeed) * Time.deltaTime);

            bool grounded = m_Controller.isGrounded;
            if (!grounded) m_AirTime += Time.deltaTime;
            else
            {
                if (!m_WasGrounded && m_AirTime >= minAirTimeForNoise)
                    NoiseSystem.Emit(transform.position, landNoiseRadius, NoiseType.Footstep, gameObject);
                if (!m_WasGrounded && m_AirTime > 0.12f) m_LandVelocity -= Mathf.Min(0.2f, m_AirTime * landKick) * 14f; // the knees take it
                m_AirTime = 0f;
            }
            m_WasGrounded = grounded;

            Vector3 horizontal = m_Controller.velocity;
            horizontal.y = 0f;
            IsMoving = input.sqrMagnitude > 0.01f && horizontal.sqrMagnitude > 0.05f;
        }

        void UpdateFootsteps()
        {
            if (!IsMoving || !m_Controller.isGrounded)
            {
                m_StepTimer = 0f;
                if (footstepAudio != null && footstepAudio.isPlaying) footstepAudio.Stop();
                return;
            }

            if (footstepAudio != null)
            {
                footstepAudio.pitch = walk.stepInterval / CurrentSettings.stepInterval;
                footstepAudio.volume = (Mathf.InverseLerp(0f, run.noiseRadius, CurrentSettings.noiseRadius) * 0.8f + 0.2f) * GameSettings.SfxVolume;
                if (!footstepAudio.isPlaying) footstepAudio.Play();
            }

            m_StepTimer -= Time.deltaTime;
            if (m_StepTimer <= 0f)
            {
                m_StepTimer = CurrentSettings.stepInterval;
                NoiseSystem.Emit(transform.position, CurrentSettings.noiseRadius, NoiseType.Footstep, gameObject);
            }
        }

        // ---------- Body & camera ----------

        void UpdateBody()
        {
            float targetHeight = IsCrouching ? crouchHeight : standingHeight;
            float h = Mathf.MoveTowards(m_Controller.height, targetHeight, heightLerpSpeed * Time.deltaTime);
            if (!Mathf.Approximately(h, m_Controller.height)) SetBodyHeight(h);
        }

        void SetBodyHeight(float h)
        {
            m_Controller.height = h;
            m_Controller.center = new Vector3(0f, h * 0.5f, 0f);
        }

        void UpdateCamera()
        {
            if (cameraPivot == null) return;

            float targetEye = IsCrouching && !IsHidden ? crouchEyeHeight : standingEyeHeight;
            m_EyeHeight = Mathf.Lerp(m_EyeHeight, targetEye, 1f - Mathf.Exp(-heightLerpSpeed * Time.deltaTime));

            float dt = Time.deltaTime;
            // Head bob: one vertical dip per step, a sway to the side per two, eased in and out (no snap when stopping).
            m_BobWeight = Mathf.MoveTowards(m_BobWeight, IsMoving ? 1f : 0f, dt * 4f);
            if (m_BobWeight > 0f) m_BobPhase += dt / CurrentSettings.stepInterval * Mathf.PI;
            else m_BobPhase = 0f;
            float amp = CurrentSettings.bobAmplitude * m_BobWeight;
            float bob = Mathf.Sin(m_BobPhase * 2f) * amp;
            float sway = Mathf.Cos(m_BobPhase) * amp * bobSway;
            float stepRoll = Mathf.Cos(m_BobPhase) * bobRoll * (amp / Mathf.Max(0.001f, run.bobAmplitude));

            // Breathing when still; heavy when out of breath.
            float heavy = IsExhausted ? 3f : 1f;
            m_BreathPhase += dt * (IsExhausted ? 2.6f : 1.4f);
            float breath = Mathf.Sin(m_BreathPhase) * breathAmplitude * heavy * (1f - m_BobWeight);

            // Landing: a damped spring that dips the view and brings it back.
            m_LandVelocity += (-m_Land * 120f - m_LandVelocity * 16f) * dt;
            m_Land += m_LandVelocity * dt;

            // A slight lean into strafing.
            float strafe = m_Input != null && !InputLocked ? Mathf.Clamp(m_Input.Move.x, -1f, 1f) : 0f;
            m_Roll = Mathf.Lerp(m_Roll, -strafe * strafeRoll * (IsMoving ? 1f : 0f), 1f - Mathf.Exp(-6f * dt));

            cameraPivot.localPosition = new Vector3(sway, m_EyeHeight + bob + breath + m_Land, 0f);
            cameraPivot.localRotation = Quaternion.Euler(m_Pitch + breath * 25f, 0f, m_Roll + stepRoll);

            // Wider view at a run.
            if (m_Camera == null)
            {
                m_Camera = cameraPivot.GetComponentInChildren<Camera>();
                if (m_Camera != null) m_BaseFov = m_Camera.fieldOfView;
            }
            if (m_Camera != null)
            {
                float glanceFov = m_Glancing
                    ? m_GlanceFovDelta * Mathf.Sin(Mathf.Clamp01(m_GlanceElapsed / Mathf.Max(0.01f, m_GlanceDuration)) * Mathf.PI)
                    : 0f;
                float fov = m_BaseFov + (CurrentGait == Gait.Run && IsMoving ? sprintFovBoost : 0f) + glanceFov;
                m_Camera.fieldOfView = Mathf.Lerp(m_Camera.fieldOfView, fov, 1f - Mathf.Exp(-6f * dt));
            }
        }

        bool CanStandUp()
        {
            float r = m_Controller.radius * 0.9f;
            Vector3 bottom = transform.position + Vector3.up * (m_Controller.height - r);
            float distance = standingHeight - m_Controller.height;
            return !Physics.SphereCast(bottom, r, Vector3.up, out _, distance, GameLayers.SightBlockerMask, QueryTriggerInteraction.Ignore);
        }

        public GaitSettings SettingsFor(Gait gait) => gait switch
        {
            Gait.Crouch => crouch,
            Gait.Run => run,
            _ => walk
        };

        // ---------- Void rescue ----------

        [Tooltip("Below this height the player has fallen out of the house and is put back where they last stood.")]
        public float voidHeight = -5f;
        Vector3 m_LastSafe;
        bool m_HasSafe;
        float m_SafeTimer;

        /// <summary>Safety net for any hole left in the house: no softlock in the void.</summary>
        void UpdateVoidRescue()
        {
            if (m_Controller.enabled && m_Controller.isGrounded && transform.position.y > voidHeight + 3f)
            {
                m_SafeTimer += Time.deltaTime;
                if (m_SafeTimer >= 0.5f)
                {
                    m_SafeTimer = 0f;
                    m_LastSafe = transform.position;
                    m_HasSafe = true;
                }
            }
            if (transform.position.y < voidHeight && m_HasSafe)
            {
                Teleport(m_LastSafe, transform.rotation);
                Debug.LogWarning($"[Ashcombe] Player fell out of the house; put back at {m_LastSafe}.");
            }
        }

        /// <summary>Tilt the view (degrees, positive = down), e.g. for screenshots and scripted moments.</summary>
        public void SetPitch(float degrees)
        {
            m_Pitch = Mathf.Clamp(degrees, -pitchLimit, pitchLimit);
            UpdateCamera();
        }

        /// <summary>Move instantly to a new pose (door transitions, checkpoints).</summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            if (IsHidden) return;
            CancelGlance();

            bool wasEnabled = m_Controller.enabled;
            m_Controller.enabled = false;
            m_Yaw = rotation.eulerAngles.y;
            m_Pitch = 0f;
            m_Velocity = Vector3.zero;
            m_VerticalSpeed = 0f;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, m_Yaw, 0f));
            m_Controller.enabled = wasEnabled;
            UpdateCamera();
        }

        // ---------- Hiding ----------

        /// <summary>Hide inside a spot: freeze, snap to its inside point facing the opening.</summary>
        public void EnterHiding(Component spot, Vector3 insidePosition, Vector3 facing)
        {
            if (IsHidden) return;
            CancelGlance();

            IsHidden = true;
            IsMoving = false;
            CurrentHideSpot = spot;
            m_Velocity = Vector3.zero;
            m_CrouchToggled = false;
            if (footstepAudio != null) footstepAudio.Stop();

            m_Controller.enabled = false;
            transform.position = insidePosition;

            facing.y = 0f;
            if (facing.sqrMagnitude > 0.0001f)
            {
                m_Yaw = Quaternion.LookRotation(facing).eulerAngles.y;
                transform.rotation = Quaternion.Euler(0f, m_Yaw, 0f);
            }
            m_HiddenYawCentre = m_Yaw;
            m_Pitch = 0f;
            m_EyeHeight = hidingEyeHeight;
            UpdateCamera();

            OnHiddenChanged?.Invoke(true);
        }

        public void ExitHiding(Vector3 exitPosition, Quaternion exitRotation)
        {
            if (!IsHidden) return;

            m_Yaw = exitRotation.eulerAngles.y;
            m_Pitch = 0f;
            transform.SetPositionAndRotation(exitPosition, Quaternion.Euler(0f, m_Yaw, 0f));
            m_Controller.enabled = true;

            IsHidden = false;
            CurrentHideSpot = null;
            OnHiddenChanged?.Invoke(false);
        }

        /// <summary>
        /// Cinematic sequence when a Volac catches Yelena inside a wardrobe: flings the doors open, throws her
        /// out onto the room floor staring up at the hovering Volac, waits while it bursts, then scrambles back up.
        /// Runs on PlayerController so the recovery completes cleanly after the Volac deactivates.
        /// </summary>
        public void PlayWardrobeThrowOut(HidingSpot spot, Transform attacker, float postFloorHold, Action onLandedOnFloor)
        {
            if (IsThrownFromWardrobe || spot == null)
            {
                onLandedOnFloor?.Invoke();
                return;
            }
            StartCoroutine(WardrobeThrowSequence(spot, attacker, postFloorHold, onLandedOnFloor));
        }

        IEnumerator WardrobeThrowSequence(HidingSpot spot, Transform attacker, float postFloorHold, Action onLandedOnFloor)
        {
            IsThrownFromWardrobe = true;
            CancelGlance();
            InputLocked = true;
            IsMoving = false;
            m_Velocity = Vector3.zero;
            if (footstepAudio != null && footstepAudio.isPlaying) footstepAudio.Stop();

            var health = PlayerHealth.Of(gameObject);
            var cam = cameraPivot != null ? cameraPivot.GetComponentInChildren<Camera>() : null;
            Vector3 camRestLocal = cam != null ? cam.transform.localPosition : Vector3.zero;

            // Phase 1: Doors fling wide open; brief shock rattle facing the Volac outside
            spot.ForceOpenDoors();
            Vector3 startPos = transform.position;
            const float doorPhase = 0.24f;
            for (float t = 0f; t < doorPhase; t += Time.deltaTime)
            {
                if (cam != null)
                    cam.transform.localPosition = camRestLocal + UnityEngine.Random.insideUnitSphere * 0.024f;
                yield return null;
            }
            if (cam != null) cam.transform.localPosition = camRestLocal;

            // Phase 2: Thrown out of the wardrobe onto a guaranteed clear floor spot, rolling & looking up at the Volac
            Pose exit = spot.ForceEject(this);
            Vector3 outDir = exit.rotation * Vector3.forward;
            outDir.y = 0f;
            outDir = outDir.sqrMagnitude > 0.001f ? outDir.normalized : transform.forward;

            // Push slightly farther into the room if clear (never through walls or furniture)
            Vector3 landPos = exit.position;
            const float extraThrow = 0.55f;
            int solid = GameLayers.SolidMask;
            if (!Physics.SphereCast(exit.position + Vector3.up * 1.1f, 0.42f, outDir, out _, extraThrow + 0.15f, solid, QueryTriggerInteraction.Ignore))
                landPos = exit.position + outDir * extraThrow;

            // Face back toward the Volac / wardrobe while landing on your back-side
            Vector3 lookSource = attacker != null ? attacker.position : spot.InsidePosition;
            Vector3 faceDir = lookSource - landPos;
            faceDir.y = 0f;
            Quaternion landBodyRot = faceDir.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(faceDir.normalized)
                : Quaternion.LookRotation(-outDir);
            Quaternion startBodyRot = transform.rotation;

            float floorEye = 0.38f;
            float startEye = hidingEyeHeight;
            const float fallDur = 0.54f;
            bool thudPlayed = false;

            m_Controller.enabled = false;
            for (float t = 0f; t < fallDur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / fallDur);
                float slide = 1f - Mathf.Pow(1f - u, 2.4f);
                transform.position = Vector3.Lerp(startPos, landPos, slide);
                transform.rotation = Quaternion.Slerp(startBodyRot, landBodyRot, Mathf.SmoothStep(0f, 1f, u));

                // Gravity drop + subtle impact bounce
                float drop;
                if (u < 0.78f)
                {
                    float g = u / 0.78f;
                    drop = g * g;
                }
                else
                {
                    if (!thudPlayed)
                    {
                        thudPlayed = true;
                        var clip = GameAudio.Bank != null ? GameAudio.Bank.bodyFall : null;
                        if (clip != null) GameAudio.Play2D(clip, 0.9f);
                    }
                    float b = (u - 0.78f) / 0.22f;
                    drop = 1f - Mathf.Sin(b * Mathf.PI) * 0.07f;
                }

                float eyeY = Mathf.LerpUnclamped(startEye, floorEye, drop);
                float pitch = Mathf.Lerp(0f, -26f, Mathf.SmoothStep(0f, 1f, u));
                float roll = Mathf.Lerp(0f, 26f, Mathf.SmoothStep(0f, 1f, u));
                if (cameraPivot != null)
                {
                    cameraPivot.localPosition = new Vector3(0f, eyeY, 0f);
                    cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, roll);
                }
                if (cam != null)
                {
                    float shake = u >= 0.78f ? (1f - (u - 0.78f) / 0.22f) * 0.045f : 0.015f;
                    cam.transform.localPosition = camRestLocal + UnityEngine.Random.insideUnitSphere * shake;
                }
                yield return null;
            }

            transform.SetPositionAndRotation(landPos, landBodyRot);
            m_Controller.enabled = true;
            if (cam != null) cam.transform.localPosition = camRestLocal;

            // Signal the Volac that Yelena has hit the floor -> it swells and bursts right above her!
            onLandedOnFloor?.Invoke();

            // Phase 3: Lie on the floor staring up at the Volac while it swells and explodes
            float hold = Mathf.Max(0.25f, postFloorHold);
            for (float t = 0f; t < hold; t += Time.deltaTime)
            {
                if (health != null && health.IsDead)
                {
                    IsThrownFromWardrobe = false;
                    yield break; // PlayerCaughtHandler takes over from the floor
                }
                if (attacker != null && attacker.gameObject.activeInHierarchy && cameraPivot != null)
                {
                    Vector3 aim = (attacker.position + Vector3.up * 1.45f) - cameraPivot.position;
                    if (aim.sqrMagnitude > 0.01f)
                    {
                        Quaternion targetLook = Quaternion.LookRotation(aim.normalized) * Quaternion.Euler(0f, 0f, 26f);
                        cameraPivot.rotation = Quaternion.Slerp(cameraPivot.rotation, targetLook, 1f - Mathf.Exp(-10f * Time.deltaTime));
                    }
                }
                if (cam != null)
                    cam.transform.localPosition = camRestLocal + UnityEngine.Random.insideUnitSphere * 0.014f;
                yield return null;
            }
            if (cam != null) cam.transform.localPosition = camRestLocal;

            if (health != null && health.IsDead)
            {
                IsThrownFromWardrobe = false;
                yield break;
            }

            // Phase 4: Survived the burst -> scramble smoothly back up to standing FPS control
            const float standDur = 0.56f;
            float riseFromY = cameraPivot != null ? cameraPivot.localPosition.y : floorEye;
            Quaternion riseFromRot = cameraPivot != null ? cameraPivot.localRotation : Quaternion.Euler(-26f, 0f, 26f);
            for (float t = 0f; t < standDur; t += Time.deltaTime)
            {
                if (health != null && health.IsDead)
                {
                    IsThrownFromWardrobe = false;
                    yield break;
                }
                float u = Mathf.Clamp01(t / standDur);
                float ease = u * u * u * (u * (u * 6f - 15f) + 10f);
                float wobble = Mathf.Sin(u * Mathf.PI) * 0.045f;
                if (cameraPivot != null)
                {
                    cameraPivot.localPosition = new Vector3(wobble, Mathf.Lerp(riseFromY, standingEyeHeight, ease), 0f);
                    cameraPivot.localRotation = Quaternion.Slerp(riseFromRot, Quaternion.identity, ease);
                }
                yield return null;
            }

            m_Yaw = transform.eulerAngles.y;
            m_Pitch = 0f;
            m_EyeHeight = standingEyeHeight;
            m_Roll = 0f;
            UpdateCamera();
            InputLocked = false;
            LockCursor(true);
            IsThrownFromWardrobe = false;
        }
    }
}
