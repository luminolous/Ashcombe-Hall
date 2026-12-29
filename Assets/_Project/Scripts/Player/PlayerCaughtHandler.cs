using System;
using System.Collections;
using Ashcombe.Core;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace Ashcombe.Player
{
    /// <summary>
    /// Death flow. A ghost's catch or the Effigy kills outright (<see cref="GameEvents.PlayerCaught"/>); damage can
    /// also empty <see cref="PlayerHealth"/>. Either way: freeze the player, turn the view to the killer, then hand
    /// over to the game over screen (<see cref="ShowGameOver"/>), or reload when no screen is listening (test scenes).
    /// Caught by the Effigy (owner, 2026-10-25): a jumpscare instead of the turn — it lunges into the view screaming,
    /// the view snaps to its face and shakes, then a hard cut to black and silence before the game over screen.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public class PlayerCaughtHandler : MonoBehaviour
    {
        public string caughtMessage = "You were caught.";
        [Tooltip("Pause between the turn to the killer and the game over screen.")]
        public float gameOverDelay = 1.2f;
        public float turnTime = 0.35f;
        [Tooltip("Without a game over screen (test scenes): reload after this long.")]
        public float reloadDelay = 3f;

        [Header("Death fall")]
        [Tooltip("Duration of the body collapsing onto the floor.")]
        public float fallSeconds = 0.72f;
        [Tooltip("Eye height above the floor once collapsed.")]
        public float floorEyeHeight = 0.24f;
        [Tooltip("Roll angle (deg) when lying on the floor.")]
        public float fallRollDegrees = 74f;
        [Tooltip("How long to linger on the floor before showing the death screen.")]
        public float floorLingerSeconds = 0.65f;

        [Header("Effigy jumpscare (FNAF-style)")]
        [Tooltip("Duration of the frontal close-up lunge & roar before the freeze-frame.")]
        public float scareSeconds = 0.90f;
        [Tooltip("Brief FNAF-style peak freeze-frame right in the player's face before hard cut to black.")]
        public float freezeSeconds = 0.26f;
        [Tooltip("How high the Effigy lifts the player during the scare (metres).")]
        public float liftHeight = 0.14f;
        [Tooltip("Starting close-up distance of the Effigy's face in front of the eyes, metres.")]
        public float scareDistance = 0.74f;
        [Tooltip("Closest peak distance right before the freeze-frame (moves closer, never pulls back).")]
        public float peakDistance = 0.66f;
        [Tooltip("Field of view squeezed to this fraction during the scare.")]
        public float scareFov = 0.64f;
        public float scareShake = 0.058f;
        [Tooltip("Brief pure-black hard-cut beat after the freeze-frame before Game Over appears.")]
        public float blackoutSeconds = 0.35f;

        /// <summary>True from the Effigy's catch until the cut to black (tests).</summary>
        public bool Scaring { get; private set; }
        /// <summary>True during the FNAF peak freeze-frame right before hard cut to black.</summary>
        public bool Freezing { get; private set; }

        /// <summary>Raised when the game over screen should appear. Argument: the line to show.</summary>
        public static event Action<string> ShowGameOver;
        /// <summary>After the game over screen opened (sound). Listening here does not count as a screen.</summary>
        public static event Action<string> GameOverShown;

        PlayerHealth m_Health;
        bool m_Dead;
        float m_DeadTime;
        string m_Message;
        GUIStyle m_Style;

        void Awake() => m_Health = PlayerHealth.Of(gameObject);

        bool m_Ended;

        void OnEnable()
        {
            GameEvents.PlayerCaught += OnCaught;
            GameEvents.EndingRequested += OnEnding;
            m_Health.Died += OnDied;
        }

        void OnDisable()
        {
            GameEvents.PlayerCaught -= OnCaught;
            GameEvents.EndingRequested -= OnEnding;
            m_Health.Died -= OnDied;
        }

        // The story is over: nothing can kill the player any more.
        void OnEnding(Ending ending) => m_Ended = true;

        void OnCaught(Component killer)
        {
            if (!m_Ended && !CutsceneDirector.IsPlaying) m_Health.Kill(killer, caughtMessage);
        }

        void OnDied(Component killer, string message)
        {
            if (m_Dead || m_Ended) return;
            m_Dead = true;
            m_DeadTime = Time.time;
            m_Message = message;

            var controller = GetComponent<PlayerController>();
            var effigy = killer != null ? killer.GetComponent<Ashcombe.AI.MobAnimator>() : null;

            // If caught inside a wardrobe (e.g. Effigy opening the doors), eject the player cleanly
            // onto the floor outside before the jumpscare lift & fall so the camera never clips into the wardrobe box.
            if (controller != null && controller.IsHidden && controller.CurrentHideSpot is Ashcombe.World.HidingSpot spot)
                spot.ForceEject(controller);

            // Lock player input & disable movement/interaction immediately.
            if (controller != null) controller.InputLocked = true;
            foreach (var mb in GetComponents<MonoBehaviour>())
                if (mb is PlayerController || mb is PlayerInteractor || mb is PlayerThrower)
                    mb.enabled = false;

            if (effigy != null && controller.cameraPivot != null) StartCoroutine(Jumpscare(controller.cameraPivot, effigy.GetComponent<Ashcombe.AI.GhostBrain>()));
            else StartCoroutine(Sequence(controller.cameraPivot, killer != null ? killer.transform : null));
        }

        IEnumerator Jumpscare(Transform pivot, Ashcombe.AI.GhostBrain effigy)
        {
            Scaring = true;
            var cam = pivot.GetComponentInChildren<Camera>();
            var animator = effigy.GetComponentInChildren<Animator>();

            // Freeze all AI (Effigy & any other nearby ghosts) so nothing interferes with the jumpscare frame.
            effigy.HoldUntil = float.MaxValue;
            if (effigy.Agent != null) effigy.Agent.enabled = false; // moved by hand from here on
            for (int i = 0; i < Ashcombe.AI.GhostBrain.All.Count; i++)
            {
                var other = Ashcombe.AI.GhostBrain.All[i];
                if (other != null && other != effigy)
                {
                    other.HoldUntil = float.MaxValue;
                    other.Stop();
                }
            }

            // Prefer the actual skeleton head bone (Character1_Head) before any HIK control node.
            Transform head = null;
            foreach (var t in effigy.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Character1_Head") { head = t; break; }
                if (head == null && t.name.EndsWith("_Head")) head = t;
            }
            if (head == null) head = effigy.transform;

            // Choose an unobstructed horizontal direction directly in front of the player's eyes so the Effigy
            // snaps straight into view and NEVER clips into or hides behind nearby walls/pillars.
            Vector3 pivotStart = pivot.position;
            Vector3 lookFlat = Vector3.ProjectOnPlane(pivot.forward, Vector3.up);
            if (lookFlat.sqrMagnitude < 0.001f) lookFlat = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            lookFlat = lookFlat.sqrMagnitude > 0.001f ? lookFlat.normalized : Vector3.forward;

            Vector3 toEffigyFlat = Vector3.ProjectOnPlane(effigy.transform.position - pivotStart, Vector3.up);
            toEffigyFlat = toEffigyFlat.sqrMagnitude > 0.001f ? toEffigyFlat.normalized : lookFlat;

            Vector3 dir = ChooseClearScareDirection(pivotStart, lookFlat, toEffigyFlat, scareDistance + 0.50f, effigy.transform);

            // Reset any residual head-bob / strafe-roll on the camera so framing starts level and frontal.
            float fov0 = cam != null ? cam.fieldOfView : 60f;
            Vector3 camLocal = cam != null ? cam.transform.localPosition : Vector3.zero;
            Quaternion camLocalRot = cam != null ? cam.transform.localRotation : Quaternion.identity;
            if (cam != null)
            {
                cam.transform.localPosition = camLocal;
                cam.transform.localRotation = Quaternion.identity;
            }

            // Lock onto the Rage clip's peak wide-open screaming window (normalized 0.34 -> ~0.59 at freeze),
            // resetting Attack/Rage triggers so MobAnimator never hijacks the jumpscare mid-roar.
            float savedAnimSpeed = animator != null ? animator.speed : 1f;
            if (animator != null)
            {
                animator.ResetTrigger("Attack");
                animator.ResetTrigger("Rage");
                animator.speed = 0.65f;
                if (animator.HasState(0, Animator.StringToHash("Rage"))) animator.Play("Rage", 0, 0.34f);
                else animator.SetTrigger("Attack");
                animator.Update(0f);
            }

            var bank = GameAudio.Bank;
            var scream = gameObject.AddComponent<AudioSource>();
            scream.clip = bank != null ? (bank.jumpscare != null ? bank.jumpscare : bank.gargoyleScream) : null;
            scream.spatialBlend = 0f;
            scream.volume = GameSettings.SfxVolume;
            scream.ignoreListenerPause = true;
            if (scream.clip != null) scream.Play();
            if (bank != null && bank.effigyChase != null) GameAudio.Play2D(bank.effigyChase, 0.85f);

            // A lit flashlight stays on and shows its face; when off, add a dim eerie horror face light
            // so the screaming face still reads ominously in pitch dark without turning the flashlight on.
            var flashlight = GetComponent<PlayerFlashlight>();
            bool litByFlashlight = flashlight != null && flashlight.BeginScare(head);
            Light horrorLight = null;
            if (!litByFlashlight)
            {
                var lightGo = new GameObject("Jumpscare Horror Light");
                horrorLight = lightGo.AddComponent<Light>();
                horrorLight.type = LightType.Point;
                horrorLight.color = new Color(0.52f, 0.60f, 0.72f);
                horrorLight.range = 2.2f;
                horrorLight.intensity = 0.55f;
                horrorLight.shadows = LightShadows.None;
            }

            float lungeStartDist = Mathf.Min(scareDistance + 0.50f, MeasureClearDistance(pivotStart, dir, scareDistance + 0.50f, effigy.transform) - 0.12f);
            lungeStartDist = Mathf.Max(scareDistance, lungeStartDist);
            float closePeak = Mathf.Clamp(peakDistance, 0.48f, scareDistance);

            // Local helper: align the Effigy so its ACTUAL head/face (compensating for Rage's ~60 deg torso twist
            // and upward chin tilt) points straight into the camera at eye level!
            void AlignEffigyToCamera(Vector3 eyePos, float dist)
            {
                Vector3 headFwdLocal = effigy.transform.InverseTransformDirection(head.forward);
                Vector3 headFwdFlat = new Vector3(headFwdLocal.x, 0f, headFwdLocal.z);
                float faceYawLocal = headFwdFlat.sqrMagnitude > 0.0001f
                    ? Mathf.Atan2(headFwdFlat.x, headFwdFlat.z) * Mathf.Rad2Deg
                    : 0f;

                Quaternion faceAtPlayer = Quaternion.LookRotation(-dir, Vector3.up);
                Quaternion yawCompensated = faceAtPlayer * Quaternion.Euler(0f, -faceYawLocal, 0f);
                Quaternion forwardLean = Quaternion.AngleAxis(14f, Vector3.Cross(Vector3.up, -dir));
                effigy.transform.rotation = forwardLean * yawCompensated;

                Vector3 headOffsetWorld = head.position - effigy.transform.position;
                Vector3 desiredHeadPos = eyePos + dir * dist - Vector3.up * 0.06f;
                effigy.transform.position = desiredHeadPos - headOffsetWorld;
            }

            // Snap cleanly on frame 0 so there is zero sluggish turn or sideways glitch.
            AlignEffigyToCamera(pivotStart, lungeStartDist);
            pivot.rotation = Quaternion.LookRotation((head.position - pivot.position).normalized, Vector3.up);
            if (litByFlashlight && flashlight != null) flashlight.SyncScareAim();
            if (horrorLight != null) horrorLight.transform.position = pivot.position + dir * (scareDistance * 0.42f) + Vector3.down * 0.06f;

            // Beat 1: Instant snap & aggressive close-up lunge straight into the player's face (never pulls back).
            for (float t = 0f; t < scareSeconds; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / Mathf.Max(0.01f, scareSeconds));
                // Fast initial lunge (0.09s) into scareDistance, then creeps relentlessly closer to peakDistance.
                float snapLunge = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / 0.09f), 3f);
                float baseDist = Mathf.Lerp(lungeStartDist, scareDistance, snapLunge);
                float currentDist = Mathf.Lerp(baseDist, closePeak, u * u);
                float lift = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.22f));

                pivot.position = pivotStart + Vector3.up * (liftHeight * lift);
                AlignEffigyToCamera(pivot.position, currentDist);

                // Keep camera locked dead-center on the Effigy's face with 0-degree roll (upright, never sideways).
                Vector3 toHead = head.position - pivot.position;
                if (toHead.sqrMagnitude > 0.0001f)
                    pivot.rotation = Quaternion.LookRotation(toHead.normalized, Vector3.up);
                if (litByFlashlight && flashlight != null)
                    flashlight.SyncScareAim();

                if (horrorLight != null)
                {
                    horrorLight.transform.position = pivot.position + dir * (currentDist * 0.42f) + Vector3.down * 0.06f;
                    horrorLight.intensity = 0.52f + Mathf.Sin(t * 48f) * 0.12f;
                }

                if (cam != null)
                {
                    float fovU = Mathf.Clamp01(t / 0.09f);
                    float punch = Mathf.SmoothStep(0f, 1f, fovU) + Mathf.Sin(fovU * Mathf.PI) * 0.08f;
                    cam.fieldOfView = Mathf.LerpUnclamped(fov0, fov0 * scareFov, punch);

                    float shakeMag = scareShake * (1.25f - 0.35f * u);
                    cam.transform.localPosition = camLocal + UnityEngine.Random.insideUnitSphere * shakeMag;
                    cam.transform.localRotation = Quaternion.identity;
                }
                yield return null;
            }

            // Beat 2: FNAF peak freeze-frame right in the player's face (animator paused, Time.timeScale untouched).
            AlignEffigyToCamera(pivot.position, closePeak);
            Vector3 finalToHead = head.position - pivot.position;
            if (finalToHead.sqrMagnitude > 0.0001f)
                pivot.rotation = Quaternion.LookRotation(finalToHead.normalized, Vector3.up);
            if (cam != null)
            {
                cam.fieldOfView = fov0 * scareFov;
                cam.transform.localPosition = camLocal;
                cam.transform.localRotation = Quaternion.identity;
            }
            if (litByFlashlight && flashlight != null) flashlight.SyncScareAim();
            if (animator != null) animator.speed = 0f;
            Freezing = true;

            yield return new WaitForSecondsRealtime(Mathf.Max(0.05f, freezeSeconds));
            Freezing = false;

            // Beat 3: Hard cut directly to black & silence, then immediately present Game Over.
            if (horrorLight != null) Destroy(horrorLight.gameObject);
            if (flashlight != null) flashlight.EndScare();
            if (scream != null)
            {
                scream.Stop();
                Destroy(scream);
            }
            if (animator != null) animator.speed = savedAnimSpeed > 0.01f ? savedAnimSpeed : 1f;
            if (cam != null)
            {
                cam.fieldOfView = fov0;
                cam.transform.localPosition = camLocal;
                cam.transform.localRotation = camLocalRot;
            }
            Scaring = false;
            ScreenFader.Set(1f);

            yield return new WaitForSecondsRealtime(Mathf.Max(0.05f, blackoutSeconds));
            ScreenFader.Set(0f);

            if (ShowGameOver != null)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                ShowGameOver.Invoke(m_Message);
                GameOverShown?.Invoke(m_Message);
                yield break;
            }
            yield return new WaitForSeconds(reloadDelay);
            ReloadActiveScene();
        }

        IEnumerator Sequence(Transform pivot, Transform killer)
        {
            var cam = pivot != null ? pivot.GetComponentInChildren<Camera>() : null;
            float fov0 = cam != null ? cam.fieldOfView : 60f;
            Vector3 camLocal = cam != null ? cam.transform.localPosition : Vector3.zero;

            if (pivot != null && killer != null)
            {
                Quaternion from = pivot.rotation;
                Vector3 face = killer.position + Vector3.up * 1.3f - pivot.position;
                if (face.sqrMagnitude > 0.01f)
                {
                    Quaternion to = Quaternion.LookRotation(face);
                    float turn = Mathf.Min(turnTime, 0.25f);
                    for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.05f, turn))
                    {
                        pivot.rotation = Quaternion.Slerp(from, to, Mathf.SmoothStep(0f, 1f, t));
                        yield return null;
                    }
                    pivot.rotation = to;
                }
            }

            // Collapse onto the floor before showing the death screen.
            if (pivot != null)
                yield return StartCoroutine(FallToFloor(pivot, cam, fov0, camLocal, rollSign: -1f));

            if (ShowGameOver != null)
            {
                yield return new WaitForSeconds(floorLingerSeconds);
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                ShowGameOver.Invoke(m_Message);
                GameOverShown?.Invoke(m_Message);
                yield break;
            }

            yield return new WaitForSeconds(reloadDelay);
            ReloadActiveScene();
        }

        /// <summary>Gravity-accelerated camera collapse to the floor with side roll, micro-bounce, and body thud SFX.</summary>
        IEnumerator FallToFloor(Transform pivot, Camera cam, float targetFov, Vector3 camLocal, float rollSign)
        {
            Vector3 startPos = pivot.position;
            Quaternion startRot = pivot.rotation;
            float startFov = cam != null ? cam.fieldOfView : targetFov;

            // Measure exact floor Y under the player so the camera rests right above it without clipping.
            float floorY = transform.position.y;
            if (Physics.Raycast(startPos, Vector3.down, out RaycastHit hit, 5f, ~0, QueryTriggerInteraction.Ignore))
                floorY = hit.point.y;
            Vector3 endPos = new Vector3(startPos.x, floorY + floorEyeHeight, startPos.z);

            Vector3 fwd = pivot.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = transform.forward;
            // Roll onto the player's side, tilting slightly upward to see the room/enemy from the floor.
            Quaternion endRot = Quaternion.LookRotation(fwd.normalized) * Quaternion.Euler(-12f, 0f, fallRollDegrees * rollSign);

            float dur = Mathf.Max(0.25f, fallSeconds);
            bool thudPlayed = false;

            for (float t = 0f; t < dur; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / dur);
                // Gravity drop (0..0.78) followed by a subtle floor impact bounce (0.78..1.0).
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
                    drop = 1f - Mathf.Sin(b * Mathf.PI) * 0.055f;
                }

                pivot.position = Vector3.LerpUnclamped(startPos, endPos, drop);
                pivot.rotation = Quaternion.Slerp(startRot, endRot, Mathf.SmoothStep(0f, 1f, u));

                if (cam != null)
                {
                    cam.fieldOfView = Mathf.Lerp(startFov, targetFov, Mathf.SmoothStep(0f, 1f, u));
                    float impactShake = (u >= 0.78f) ? (1f - (u - 0.78f) / 0.22f) * 0.035f : 0f;
                    cam.transform.localPosition = camLocal + UnityEngine.Random.insideUnitSphere * impactShake;
                }
                yield return null;
            }

            pivot.position = endPos;
            pivot.rotation = endRot;
            if (cam != null)
            {
                cam.fieldOfView = targetFov;
                cam.transform.localPosition = camLocal;
            }
        }

        static readonly float[] k_ScareAngles = { 0f, 30f, -30f, 60f, -60f, 95f, -95f, 135f, -135f, 180f };

        /// <summary>
        /// Picks a horizontal direction from the player's eyes with enough clearance so the Effigy
        /// stands cleanly in front of the player without clipping into or hiding behind a wall.
        /// Prefers the player's current forward gaze for immediate surprise, then falls back to the clearest angle.
        /// </summary>
        Vector3 ChooseClearScareDirection(Vector3 origin, Vector3 preferredDir, Vector3 fallbackDir, float requiredClearance, Transform ignoreRoot)
        {
            if (MeasureClearDistance(origin, preferredDir, requiredClearance, ignoreRoot) >= requiredClearance)
                return preferredDir;
            if (MeasureClearDistance(origin, fallbackDir, requiredClearance, ignoreRoot) >= requiredClearance)
                return fallbackDir;

            Vector3 bestDir = preferredDir;
            float bestDist = -1f;
            for (int i = 0; i < k_ScareAngles.Length; i++)
            {
                Vector3 cand = Quaternion.Euler(0f, k_ScareAngles[i], 0f) * preferredDir;
                float d = MeasureClearDistance(origin, cand, requiredClearance, ignoreRoot);
                if (d >= requiredClearance) return cand;
                if (d > bestDist) { bestDist = d; bestDir = cand; }
            }
            return bestDir;
        }

        float MeasureClearDistance(Vector3 origin, Vector3 dir, float maxDist, Transform ignoreRoot)
        {
            var hits = Physics.SphereCastAll(origin, 0.28f, dir, maxDist, GameLayers.SightBlockerMask, QueryTriggerInteraction.Ignore);
            float nearest = maxDist;
            for (int i = 0; i < hits.Length; i++)
            {
                var tr = hits[i].transform;
                if (tr == null) continue;
                if (tr == transform || tr.IsChildOf(transform)) continue;
                if (ignoreRoot != null && (tr == ignoreRoot || tr.IsChildOf(ignoreRoot))) continue;
                if (hits[i].distance < nearest) nearest = hits[i].distance;
            }
            return nearest;
        }

        public static void ReloadActiveScene()
        {
            Scene scene = SceneManager.GetActiveScene();
#if UNITY_EDITOR
            // Test scenes aren't in Build Settings, so load by path in the editor.
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(scene.path,
                new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene(scene.buildIndex);
#endif
        }

        void OnGUI()
        {
            // Fallback overlay for scenes without the game over screen.
            if (!m_Dead || ShowGameOver != null) return;

            float a = Mathf.Clamp01((Time.time - m_DeadTime - turnTime) / 1f);
            var prev = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, a * 0.85f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);

            m_Style ??= new GUIStyle(GUI.skin.label) { fontSize = 36, alignment = TextAnchor.MiddleCenter };
            GUI.color = new Color(0.8f, 0.1f, 0.1f, a);
            GUI.Label(new Rect(0, 0, Screen.width, Screen.height), m_Message, m_Style);
            GUI.color = prev;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            ShowGameOver = null;
            GameOverShown = null;
        }
    }
}
