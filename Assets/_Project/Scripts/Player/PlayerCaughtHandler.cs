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

        [Header("Effigy jumpscare")]
        public float scareSeconds = 1.15f;
        [Tooltip("How high the Effigy lifts the player during the scare (metres).")]
        public float liftHeight = 0.35f;
        [Tooltip("How far in front of the eyes its face ends up, metres.")]
        public float scareDistance = 0.95f;
        [Tooltip("Field of view squeezed to this fraction during the scare.")]
        public float scareFov = 0.72f;
        public float scareShake = 0.05f;
        [Tooltip("Seconds spent watching the Effigy stalk away from the floor before Game Over.")]
        public float walkAwaySeconds = 1.35f;
        [HideInInspector]
        public float blackoutSeconds = 0.6f; // kept for existing PlayMode tests compatibility

        /// <summary>True from the Effigy's catch until the cut to black (tests).</summary>
        public bool Scaring { get; private set; }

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
            effigy.HoldUntil = float.MaxValue;
            if (effigy.Agent != null) effigy.Agent.enabled = false; // moved by hand from here on
            Transform head = null;
            foreach (var t in effigy.GetComponentsInChildren<Transform>())
                if (t.name.EndsWith("_Head")) { head = t; break; }
            if (head == null) head = effigy.transform;
            // A lit flashlight stays on and shows its face; off, the scare stays dark (owner, 2026-10-26).
            var flashlight = GetComponent<PlayerFlashlight>();
            if (flashlight != null) flashlight.BeginScare(head);

            // Face the player and scream (the waking roar has the open jaws).
            Vector3 toPlayer = pivot.position - effigy.transform.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude < 0.01f) toPlayer = -pivot.forward;
            Vector3 dir = -toPlayer.normalized; // from the player to the Effigy
            effigy.transform.rotation = Quaternion.LookRotation(-dir);
            if (animator != null)
            {
                animator.speed = 1.25f;
                if (animator.HasState(0, Animator.StringToHash("Rage"))) animator.CrossFadeInFixedTime("Rage", 0.04f, 0, 0.35f);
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
            if (bank != null && bank.effigyChase != null) GameAudio.Play2D(bank.effigyChase, 0.8f);

            Vector3 start = effigy.transform.position;
            Vector3 pivotStart = pivot.position;
            float fov0 = cam != null ? cam.fieldOfView : 60f;
            Vector3 camLocal = cam != null ? cam.transform.localPosition : Vector3.zero;

            // Phase 1: Grab & lift upward while the Effigy screams in the player's face.
            for (float t = 0f; t < scareSeconds; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / Mathf.Max(0.01f, scareSeconds));
                float lunge = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / 0.14f), 3f);
                float lift = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.28f));

                pivot.position = pivotStart + Vector3.up * (liftHeight * lift);
                Vector3 eye = cam != null ? cam.transform.position : pivot.position;

                // Keep head at scareDistance: cancel the Rage clip's forward head thrust each frame.
                Vector3 headOffset = head.position - effigy.transform.position;
                Vector3 target = eye + dir * scareDistance - new Vector3(headOffset.x, 0f, headOffset.z);
                target.y = start.y;
                effigy.transform.position = Vector3.Lerp(start, target, lunge);

                Quaternion look = Quaternion.LookRotation(head.position - pivot.position);
                pivot.rotation = Quaternion.Slerp(pivot.rotation, look, 1f - Mathf.Exp(-60f * Time.deltaTime));
                if (cam != null)
                {
                    cam.fieldOfView = Mathf.Lerp(fov0, fov0 * scareFov, Mathf.SmoothStep(0f, 1f, t / 0.16f));
                    cam.transform.localPosition = camLocal + UnityEngine.Random.insideUnitSphere * scareShake * (1f - 0.45f * u);
                }
                yield return null;
            }

            // Phase 2: Release & drop the player to the floor.
            if (flashlight != null) flashlight.EndScare();
            if (scream != null) scream.Stop();
            Scaring = false;

            yield return StartCoroutine(FallToFloor(pivot, cam, fov0, camLocal, rollSign: 1f));

            // Phase 3: Effigy turns and continues walking away while the player lies on the floor.
            if (effigy != null)
            {
                if (animator != null)
                {
                    animator.speed = 1f;
                    animator.CrossFadeInFixedTime("Locomotion", 0.25f, 0);
                }
                if (effigy.Agent != null)
                {
                    effigy.Agent.enabled = true;
                    effigy.Agent.isStopped = false;
                    effigy.Agent.speed = 2.6f;
                    Vector3 away = (effigy.transform.position - transform.position);
                    away.y = 0f;
                    away = away.sqrMagnitude > 0.01f ? away.normalized : dir;
                    // Pick a valid NavMesh point away from the fallen player so it visibly stalks off.
                    Vector3 dest = effigy.transform.position + away * 9f;
                    if (!NavMesh.SamplePosition(dest, out NavMeshHit hit, 5f, NavMesh.AllAreas))
                        NavMesh.SamplePosition(effigy.transform.position + Vector3.Cross(Vector3.up, away) * 7f, out hit, 5f, NavMesh.AllAreas);
                    if (hit.hit) effigy.Agent.SetDestination(hit.position);
                }
                effigy.HoldUntil = 0f;
            }

            yield return new WaitForSeconds(walkAwaySeconds);
            if (scream != null) Destroy(scream);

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
