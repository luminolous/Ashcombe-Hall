using System;
using System.Collections;
using System.Collections.Generic;
using Ashcombe.AI;
using Ashcombe.Player;
using Ashcombe.Puzzles;
using Ashcombe.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Ashcombe.Core
{
    /// <summary>
    /// Lightweight in-game micro-cutscene controller for Ashcombe Hall (P3D).
    /// Handles safe camera takeover (locks player input, hides HUD, holds AI, supports Space/Esc skip)
    /// and drives the Hero Prop cutscenes: Music Box Activation and Ritual Altar (Unmake Liber).
    /// </summary>
    public partial class CutsceneDirector : MonoBehaviour
    {
        public static CutsceneDirector Instance { get; private set; }
        public static bool IsPlaying { get; private set; }
        public static bool IsOpening { get; private set; }

        /// <summary>Raised right after the Foyer opening cutscene hands control to the player.</summary>
        public static event Action OpeningFinished;

        [Header("References (wired by HeroPropModels)")]
        [Tooltip("The Liber Vinculorum story object (re-shown on the altar during the Unmake cutscene).")]
        public GameObject liberObject;
        [Tooltip("Material for the Unity URP crimson ember particle system (e.g. Dust.mat).")]
        public Material emberParticleMaterial;

        [Header("Opening Foyer Cutscene")]
        public float openingDuration = 5.2f;
        [Tooltip("Starting FOV offset (degrees) for a more cinematic opening framing before easing to player FOV.")]
        public float openingFovDelta = -8f;
        [Tooltip("Screen-height fraction for each cinematic letterbox bar.")]
        [Range(0f, 0.14f)] public float letterboxFraction = 0.075f;

        [Header("Music Box Cutscene")]
        public float musicBoxDuration = 2.6f;

        [Header("Unmake Liber Cutscene")]
        public float unmakeDuration = 4.6f;

        [Header("Ending Cutscenes (First-Person 3D)")]
        public float possessedDuration = 10.2f;
        public float truthExitDuration = 8.8f;
        public float escapeExitDuration = 8.4f;

        bool m_SkipRequested;
        bool m_UseUiOverlay;
        float m_Letterbox;
        GUIStyle m_SkipStyle;
        Texture2D m_BarTex;

        VisualElement m_HudRoot;
        VisualElement m_CutsceneLayer;
        VisualElement m_CutsceneVeil;
        VisualElement m_CutsceneCaption;
        VisualElement m_CutsceneRule;
        Label m_CutsceneSpeaker;
        Label m_CutsceneText;

        void Awake()
        {
            Instance = this;
            if (SceneFlow.PendingOpeningCutscene && !Checkpoint.Has)
                ScreenFader.Set(1f);
        }

        void Start()
        {
            if (SceneFlow.PendingOpeningCutscene && !Checkpoint.Has)
            {
                SceneFlow.PendingOpeningCutscene = false;
                PlayOpeningFoyer();
            }
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            IsPlaying = false;
            IsOpening = false;
            m_UseUiOverlay = false;
            m_Letterbox = 0f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
            IsPlaying = false;
            IsOpening = false;
            OpeningFinished = null;
        }

        /// <summary>Skip whichever cutscene is currently playing (with a smooth handoff).</summary>
        public void SkipCurrent() => m_SkipRequested = true;

        void Update()
        {
            if (!IsPlaying) return;
            var kb = Keyboard.current;
            if (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame))
                m_SkipRequested = true;
        }

        void OnGUI()
        {
            if (m_UseUiOverlay) return;
            if (!IsPlaying && m_Letterbox <= 0.001f) return;

            if (m_Letterbox > 0.001f)
            {
                if (m_BarTex == null) m_BarTex = Texture2D.whiteTexture;
                float h = Mathf.Round(Screen.height * letterboxFraction * m_Letterbox);
                if (h >= 1f)
                {
                    var prev = GUI.color;
                    GUI.depth = -500;
                    GUI.color = new Color(0.015f, 0.012f, 0.012f, 0.98f);
                    GUI.DrawTexture(new Rect(0, 0, Screen.width, h), m_BarTex);
                    GUI.DrawTexture(new Rect(0, Screen.height - h, Screen.width, h), m_BarTex);
                    GUI.color = new Color(0.66f, 0.05f, 0.004f, 0.35f * m_Letterbox);
                    GUI.DrawTexture(new Rect(0, h, Screen.width, 1f), m_BarTex);
                    GUI.DrawTexture(new Rect(0, Screen.height - h - 1f, Screen.width, 1f), m_BarTex);
                    GUI.color = prev;
                }
            }

            if (!IsPlaying) return;
            if (m_SkipStyle == null)
            {
                m_SkipStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 15,
                    alignment = TextAnchor.LowerRight,
                    normal = { textColor = new Color(0.88f, 0.84f, 0.78f, 0.78f) }
                };
            }
            float bottomPad = m_Letterbox > 0.01f ? Mathf.Max(14f, Screen.height * letterboxFraction * m_Letterbox * 0.32f) : 44f;
            GUI.Label(new Rect(Screen.width - 260, Screen.height - bottomPad - 24f, 240, 28), "[Space / Esc] Skip", m_SkipStyle);
        }

        // ---------- Public Cutscene Triggers ----------

        /// <summary>
        /// Smooth 3D opening sequence when entering Ashcombe Hall fresh: front door shuts behind you,
        /// camera glides across the Foyer past the Lectern (Rules) and mantel (Flashlight), then blends seamlessly into FPS.
        /// </summary>
        public void PlayOpeningFoyer(Action onComplete = null)
        {
            if (IsPlaying)
            {
                onComplete?.Invoke();
                return;
            }
            StartCoroutine(OpeningFoyerSequence(onComplete));
        }

        /// <summary>Short close-up when Ada's music box opens, showcasing the lid, ballerina, and crank.</summary>
        public void PlayMusicBox(MusicBox box)
        {
            if (IsPlaying || box == null) return;
            StartCoroutine(MusicBoxSequence(box));
        }

        /// <summary>Dramatic orbit around Liber Vinculorum on the Ritual Altar as its bindings break.</summary>
        public void PlayUnmakeLiber(Action onComplete)
        {
            if (IsPlaying)
            {
                onComplete?.Invoke();
                return;
            }
            StartCoroutine(UnmakeLiberSequence(onComplete));
        }

        /// <summary>
        /// Plays the matching first-person 3D ending cutscene inside existing Ashcombe Hall geometry,
        /// leaving the colored fade veil up for a seamless zero-flash handoff into <see cref="Ashcombe.UI.EndingScreen"/>.
        /// </summary>
        public void PlayEndingCutscene(Ending ending, Action onComplete)
        {
            if (IsPlaying)
            {
                onComplete?.Invoke();
                return;
            }
            switch (ending)
            {
                case Ending.Possessed:
                    StartCoroutine(PossessedEndingSequence(onComplete));
                    break;
                case Ending.Truth:
                    StartCoroutine(TruthExitEndingSequence(onComplete));
                    break;
                default:
                    StartCoroutine(EscapeExitEndingSequence(onComplete));
                    break;
            }
        }

        /// <summary>Hides the UI Toolkit ending cutscene overlay once <see cref="Ashcombe.UI.EndingScreen"/> has faded in over it.</summary>
        public void DismissEndingOverlay()
        {
            m_UseUiOverlay = false;
            if (m_HudRoot != null) m_HudRoot.RemoveFromClassList("in-cutscene");
            if (m_CutsceneLayer != null)
            {
                m_CutsceneLayer.style.display = DisplayStyle.None;
                m_CutsceneLayer.RemoveFromClassList("dawn-caption");
            }
            if (m_CutsceneVeil != null) m_CutsceneVeil.style.opacity = 0f;
            if (m_CutsceneCaption != null) m_CutsceneCaption.style.opacity = 0f;
        }

        // ---------- Sequences ----------

        IEnumerator OpeningFoyerSequence(Action onComplete)
        {
            var session = BeginCutscene();
            if (session == null)
            {
                ScreenFader.Set(0f);
                onComplete?.Invoke();
                yield break;
            }

            IsOpening = true;
            m_Letterbox = 1f;
            ScreenFader.Set(1f);

            var cam = session.Cam;
            Vector3 fpsPos = session.Pivot.TransformPoint(session.LocalPos);
            Quaternion fpsRot = session.Pivot.rotation * session.LocalRot;
            Vector3 fpsFwd = fpsRot * Vector3.forward;
            fpsFwd.y = 0f;
            fpsFwd = fpsFwd.sqrMagnitude > 0.001f ? fpsFwd.normalized : Vector3.right;
            Vector3 fpsRight = Vector3.Cross(Vector3.up, fpsFwd).normalized;

            // Locate real Foyer props dynamically so framing stays accurate even if moved in-scene
            Vector3 rulesPos = fpsPos + fpsFwd * 2.2f + fpsRight * 1.4f + Vector3.down * 1.1f;
            foreach (var jp in FindObjectsByType<JournalPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (jp.noteIndex == -1)
                {
                    rulesPos = jp.transform.position + Vector3.up * 0.08f;
                    break;
                }
            }

            Vector3 flashPos = fpsPos + fpsFwd * 1.8f - fpsRight * 3.8f + Vector3.down * 0.35f;
            var flashPickup = FindFirstObjectByType<FlashlightPickup>(FindObjectsInactive.Include);
            if (flashPickup != null)
                flashPos = flashPickup.transform.position + Vector3.up * 0.05f;

            Vector3 foyerOverview = fpsPos + fpsFwd * 4.5f + Vector3.down * 0.35f;
            Vector3 hallLook = fpsPos + (fpsRot * Vector3.forward) * 6.0f;

            // Smooth Catmull-Rom waypoints staying safely inside the open Foyer floor
            Vector3 p0 = fpsPos - fpsFwd * 1.25f - fpsRight * 0.20f + Vector3.down * 0.16f;
            Vector3 p1 = fpsPos + fpsFwd * 0.22f + fpsRight * 0.42f + Vector3.down * 0.20f;
            Vector3 p2 = fpsPos + fpsFwd * 0.30f - fpsRight * 0.28f + Vector3.down * 0.04f;
            Vector3 p3 = fpsPos;
            Vector3[] path = { p0, p1, p2, p3 };

            float startFov = Mathf.Clamp(session.Fov + openingFovDelta, 38f, session.Fov);
            cam.transform.position = p0;
            Quaternion curRot = Quaternion.LookRotation((foyerOverview - p0).normalized, Vector3.up);
            cam.transform.rotation = curRot;
            cam.fieldOfView = startFov;

            bool doorSoundPlayed = false;
            float elapsed = 0f;
            float total = Mathf.Max(2.5f, openingDuration);

            while (elapsed < total && !m_SkipRequested)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                elapsed += dt;
                float u = Mathf.Clamp01(elapsed / total);

                // Heavy front door shutting behind the player just as the darkness lifts
                if (!doorSoundPlayed && elapsed >= 0.06f)
                {
                    doorSoundPlayed = true;
                    if (GameAudio.Bank != null && GameAudio.Bank.frontDoorClose != null)
                        GameAudio.Play2D(GameAudio.Bank.frontDoorClose, 0.85f);
                }

                // Smooth fade-in from black (0.0 -> 0.95s)
                float fadeAlpha = 1f - Smoother(Mathf.Clamp01(elapsed / 0.95f));
                ScreenFader.Set(fadeAlpha);

                // Letterbox stays framed until the final 20%, then gently retracts
                m_Letterbox = 1f - Smoother(Mathf.Clamp01((u - 0.80f) / 0.18f));

                // Smooth spline position + gentle organic breathing sway that fades out before handoff
                float posU = Smoother(u);
                Vector3 splinePos = SampleSpline(path, posU);
                float swayWeight = 1f - Smoother(Mathf.Clamp01((u - 0.78f) / 0.18f));
                Vector3 sway = new Vector3(
                    (Mathf.PerlinNoise(elapsed * 0.55f, 2.1f) - 0.5f) * 0.036f,
                    (Mathf.PerlinNoise(5.3f, elapsed * 0.75f) - 0.5f) * 0.026f,
                    0f) * swayWeight;
                Vector3 camPos = splinePos + fpsRight * sway.x + Vector3.up * sway.y;

                // Multi-beat look target: Foyer overview -> Lectern (Rules) -> Mantel (Flashlight) -> Hall ahead
                Vector3 lookTarget;
                if (u < 0.24f)
                {
                    lookTarget = Vector3.Lerp(foyerOverview, rulesPos, Smoother(u / 0.24f));
                }
                else if (u < 0.48f)
                {
                    // Gentle linger on the Lectern & Rules book
                    float w = Smoother((u - 0.24f) / 0.24f);
                    lookTarget = Vector3.Lerp(rulesPos, rulesPos + Vector3.up * 0.12f, w);
                }
                else if (u < 0.74f)
                {
                    // Smooth pan across the Foyer toward the Flashlight on the mantel
                    float w = Smoother((u - 0.48f) / 0.26f);
                    lookTarget = Vector3.Lerp(rulesPos + Vector3.up * 0.12f, flashPos, w);
                }
                else
                {
                    // Return gaze smoothly down the dark Foyer ahead
                    float w = Smoother((u - 0.74f) / 0.26f);
                    lookTarget = Vector3.Lerp(flashPos, hallLook, w);
                }

                // Steadicam exponential rotational damping for silky camera turns
                Vector3 lookDir = lookTarget - camPos;
                Quaternion desiredRot = lookDir.sqrMagnitude > 0.0001f
                    ? Quaternion.LookRotation(lookDir.normalized, Vector3.up)
                    : fpsRot;
                float rotRate = Mathf.Lerp(5.5f, 11f, u);
                curRot = Quaternion.Slerp(curRot, desiredRot, 1f - Mathf.Exp(-rotRate * dt));

                // Seamless final handoff directly into exact FPS camera pose & FOV
                float handoff = Smoother(Mathf.Clamp01((u - 0.82f) / 0.18f));
                Vector3 liveFpsPos = session.Pivot.TransformPoint(session.LocalPos);
                Quaternion liveFpsRot = session.Pivot.rotation * session.LocalRot;
                cam.transform.position = Vector3.Lerp(camPos, liveFpsPos, handoff);
                cam.transform.rotation = Quaternion.Slerp(curRot, liveFpsRot, handoff);
                cam.fieldOfView = Mathf.Lerp(startFov, session.Fov, Smoother(u));

                yield return null;
            }

            // Smooth fast-blend if skipped early so the camera never snaps harshly
            if (m_SkipRequested)
            {
                Vector3 fromPos = cam.transform.position;
                Quaternion fromRot = cam.transform.rotation;
                float fromFov = cam.fieldOfView;
                float fromBox = m_Letterbox;
                float fromFade = ScreenFader.Alpha;
                const float skipBlend = 0.25f;
                for (float t = 0f; t < skipBlend; t += Time.deltaTime)
                {
                    float w = Smoother(t / skipBlend);
                    Vector3 liveFpsPos = session.Pivot.TransformPoint(session.LocalPos);
                    Quaternion liveFpsRot = session.Pivot.rotation * session.LocalRot;
                    cam.transform.position = Vector3.Lerp(fromPos, liveFpsPos, w);
                    cam.transform.rotation = Quaternion.Slerp(fromRot, liveFpsRot, w);
                    cam.fieldOfView = Mathf.Lerp(fromFov, session.Fov, w);
                    m_Letterbox = Mathf.Lerp(fromBox, 0f, w);
                    ScreenFader.Set(Mathf.Lerp(fromFade, 0f, w));
                    yield return null;
                }
            }

            ScreenFader.Set(0f);
            m_Letterbox = 0f;
            IsOpening = false;
            EndCutscene(session, fadeHudIn: true);
            onComplete?.Invoke();
            OpeningFinished?.Invoke();
        }

        IEnumerator MusicBoxSequence(MusicBox box)
        {
            var session = BeginCutscene();
            if (session == null) yield break;

            var cam = session.Cam;
            Vector3 startPos = cam.transform.position;
            Quaternion startRot = cam.transform.rotation;

            // Frame the open music box from a dramatic 3/4 front-above angle
            Transform t = box.transform;
            Vector3 lookTarget = t.position + Vector3.up * 0.24f;
            Vector3 closePosA = t.TransformPoint(new Vector3(0.32f, 0.56f, 0.62f));
            Vector3 closePosB = t.TransformPoint(new Vector3(-0.18f, 0.52f, 0.58f));

            float elapsed = 0f;
            float blendIn = 0.45f;
            float blendOut = 0.40f;
            float total = Mathf.Max(1.2f, musicBoxDuration);

            while (elapsed < total && !m_SkipRequested)
            {
                elapsed += Time.deltaTime;
                if (elapsed < blendIn)
                {
                    float u = Smooth(elapsed / blendIn);
                    cam.transform.position = Vector3.Lerp(startPos, closePosA, u);
                    cam.transform.rotation = Quaternion.Slerp(startRot, Quaternion.LookRotation(lookTarget - closePosA), u);
                }
                else if (elapsed < total - blendOut)
                {
                    float u = Smooth((elapsed - blendIn) / Mathf.Max(0.01f, total - blendIn - blendOut));
                    Vector3 p = Vector3.Lerp(closePosA, closePosB, u);
                    cam.transform.position = p;
                    cam.transform.rotation = Quaternion.LookRotation(lookTarget - p);
                }
                else
                {
                    float u = Smooth((elapsed - (total - blendOut)) / blendOut);
                    Vector3 endPos = session.Pivot.TransformPoint(session.LocalPos);
                    Quaternion endRot = session.Pivot.rotation * session.LocalRot;
                    cam.transform.position = Vector3.Lerp(closePosB, endPos, u);
                    cam.transform.rotation = Quaternion.Slerp(Quaternion.LookRotation(lookTarget - closePosB), endRot, u);
                }
                yield return null;
            }

            EndCutscene(session);
        }

        IEnumerator UnmakeLiberSequence(Action onComplete)
        {
            var session = BeginCutscene();
            if (session == null)
            {
                onComplete?.Invoke();
                yield break;
            }

            // Re-activate Liber Vinculorum on the Ritual Altar for the dramatic Unmake ritual
            GameObject liber = liberObject;
            if (liber == null)
            {
                var pickup = FindFirstObjectByType<LiberPickup>(FindObjectsInactive.Include);
                if (pickup != null) liber = pickup.gameObject;
            }

            GameObject sigilHolder = null;
            Transform sigilMesh = null;
            GameObject vfxRoot = null;
            Light ritualLight = null;
            Animator liberAnim = null;

            Vector3 anchor = session.Pivot.position + session.Pivot.forward * 2f;

            if (liber != null)
            {
                liber.SetActive(true);
                anchor = liber.transform.position + Vector3.up * 0.24f;

                // Play the Blender-authored rigged opening animation!
                liberAnim = liber.GetComponentInChildren<Animator>(true);
                if (liberAnim != null && liberAnim.runtimeAnimatorController != null)
                {
                    liberAnim.enabled = true;
                    liberAnim.speed = 1.0f;
                    liberAnim.Play(0, 0, 0f);
                }

                // Activate the deep-crimson BackSigil halo behind the book
                foreach (var tr in liber.GetComponentsInChildren<Transform>(true))
                {
                    if (tr.name == "VFX_BackSigil_Holder") sigilHolder = tr.gameObject;
                    if (tr.name == "VFX_BackSigil") sigilMesh = tr;
                }
                if (sigilHolder != null) sigilHolder.SetActive(true);

                // Spawn Unity URP Crimson Embers Particle System + Pulsing Crimson Ritual Light
                vfxRoot = new GameObject("Unmake_Ritual_VFX");
                vfxRoot.transform.position = anchor;
                SpawnCrimsonEmbers(vfxRoot.transform);
                ritualLight = vfxRoot.AddComponent<Light>();
                ritualLight.type = LightType.Point;
                ritualLight.color = new Color(0.95f, 0.02f, 0.02f);
                ritualLight.range = 6.5f;
                ritualLight.intensity = 0f;
                ritualLight.shadows = LightShadows.None;
            }

            var cam = session.Cam;
            float elapsed = 0f;
            float total = Mathf.Max(2.0f, unmakeDuration);
            float baseRadius = 1.35f;

            while (elapsed < total && !m_SkipRequested)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / total);

                // Slow cinematic orbit around the levitating Liber & Gothic Altar + rising tremble
                float angle = Mathf.Lerp(-38f, 38f, Smooth(u)) * Mathf.Deg2Rad;
                float dist = Mathf.Lerp(baseRadius + 0.35f, baseRadius - 0.15f, Smooth(u));
                float height = Mathf.Lerp(0.45f, 0.65f, Smooth(u));

                Vector3 forward = liber != null ? -liber.transform.forward : Vector3.forward;
                Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
                Vector3 offset = (forward * Mathf.Cos(angle) + right * Mathf.Sin(angle)) * dist + Vector3.up * height;

                // Subtle camera tremor building as the bindings shatter
                float shake = Mathf.Lerp(0.002f, 0.028f, u * u);
                Vector3 jitter = new Vector3(
                    (Mathf.PerlinNoise(elapsed * 22f, 1.3f) - 0.5f) * shake,
                    (Mathf.PerlinNoise(4.7f, elapsed * 22f) - 0.5f) * shake,
                    0f);

                cam.transform.position = anchor + offset + jitter;
                cam.transform.rotation = Quaternion.LookRotation((anchor + Vector3.up * 0.08f) - cam.transform.position);

                // Animate BackSigil bloom & spin smoothly even if Animator doesn't drive it
                if (sigilMesh != null)
                {
                    float bloom = Smooth(Mathf.Clamp01((u - 0.12f) / 0.28f));
                    sigilMesh.localScale = Vector3.one * Mathf.Max(0.001f, bloom);
                    sigilMesh.Rotate(0f, 0f, 32f * Time.deltaTime, Space.Self);
                }
                if (ritualLight != null)
                {
                    float pulse = 1f + 0.25f * Mathf.Sin(elapsed * 7.5f);
                    ritualLight.intensity = Mathf.Lerp(0.5f, 5.5f, Smooth(u)) * pulse;
                }

                yield return null;
            }

            // Clean up ritual showcase objects before handing off to the Truth card & Collapse Phase
            if (vfxRoot != null) Destroy(vfxRoot);
            if (sigilHolder != null) sigilHolder.SetActive(false);
            if (liber != null) liber.SetActive(false);

            EndCutscene(session);
            onComplete?.Invoke();
        }

        // ---------- First-Person 3D Ending Cutscenes ----------

        /// <summary>
        /// Possessed Ending (~5.6s, Ritual Circle): Liber opens on the altar glowing crimson,
        /// then Yelena slowly pans 360° in first person as 4 motionless Volac eyes ring the circle staring at her.
        /// </summary>
        IEnumerator PossessedEndingSequence(Action onComplete)
        {
            var session = BeginCutscene(useUiOverlay: true);
            if (session == null)
            {
                onComplete?.Invoke();
                yield break;
            }

            ShowCutsceneOverlay(new Color(0.11f, 0.01f, 0.01f, 1f), dawnStyle: false);

            var tempObjects = new List<GameObject>();
            var circle = FindFirstObjectByType<SigilCircle>();
            GameObject liber = liberObject;
            if (liber == null)
            {
                var pickup = FindFirstObjectByType<LiberPickup>(FindObjectsInactive.Include);
                if (pickup != null) liber = pickup.gameObject;
            }

            Vector3 circlePos = circle != null ? circle.transform.position : session.Pivot.position;
            Vector3 camBase = new Vector3(circlePos.x, circlePos.y + 1.62f, circlePos.z);
            Vector3 altarTarget = liber != null
                ? liber.transform.position + Vector3.up * 0.24f
                : camBase + Vector3.forward * 3.0f;

            // Reactivate Liber Vinculorum on the Ritual Altar with BackSigil + Crimson Embers
            bool liberWasActive = liber != null && liber.activeSelf;
            GameObject sigilHolder = null;
            Transform sigilMesh = null;
            Light altarLight = null;
            if (liber != null)
            {
                liber.SetActive(true);
                var anim = liber.GetComponentInChildren<Animator>(true);
                if (anim != null && anim.runtimeAnimatorController != null)
                {
                    anim.enabled = true;
                    anim.speed = 0.85f;
                    anim.Play(0, 0, 0f);
                }
                foreach (var tr in liber.GetComponentsInChildren<Transform>(true))
                {
                    if (tr.name == "VFX_BackSigil_Holder") sigilHolder = tr.gameObject;
                    if (tr.name == "VFX_BackSigil") sigilMesh = tr;
                }
                if (sigilHolder != null) sigilHolder.SetActive(true);

                var vfxRoot = new GameObject("Possessed_Altar_VFX");
                vfxRoot.transform.position = altarTarget;
                tempObjects.Add(vfxRoot);
                SpawnCrimsonEmbers(vfxRoot.transform);
                altarLight = vfxRoot.AddComponent<Light>();
                altarLight.type = LightType.Point;
                altarLight.color = new Color(0.95f, 0.06f, 0.04f);
                altarLight.range = 8.5f;
                altarLight.intensity = 1.8f;
                altarLight.shadows = LightShadows.None;
            }

            // Soft deep-crimson ambient bounce above the circle so the surrounding architecture reads clearly
            var circleGlow = new GameObject("Possessed_Circle_Glow");
            circleGlow.transform.position = camBase + Vector3.up * 1.1f;
            tempObjects.Add(circleGlow);
            var glowLight = circleGlow.AddComponent<Light>();
            glowLight.type = LightType.Point;
            glowLight.color = new Color(0.68f, 0.08f, 0.08f);
            glowLight.range = 10f;
            glowLight.intensity = 1.4f;
            glowLight.shadows = LightShadows.None;

            Vector3 toAltarFlat = Vector3.ProjectOnPlane(altarTarget - camBase, Vector3.up);
            if (toAltarFlat.sqrMagnitude < 0.001f) toAltarFlat = Vector3.forward;
            toAltarFlat.Normalize();

            // Spawn 4 visual-only Volac eyes hovering motionless at eye level in a ring around Yelena
            var volacEyes = new List<(Transform tr, Vector3 basePos, float phase)>();
            float[] ringAngles = { 58f, 138f, -138f, -58f };
            for (int i = 0; i < ringAngles.Length; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, ringAngles[i], 0f) * toAltarFlat;
                float dist = 3.55f;
                if (Physics.Raycast(camBase, dir, out RaycastHit hit, dist + 0.6f, GameLayers.SightBlockerMask & ~GameLayers.EnemyMask & ~GameLayers.PlayerMask, QueryTriggerInteraction.Ignore))
                    dist = Mathf.Clamp(hit.distance - 0.65f, 2.0f, dist);

                Vector3 eyePos = camBase + dir * dist + Vector3.up * 0.08f;
                var clone = SpawnVisualVolac(eyePos, camBase, new Color(0.88f, 0.34f, 0.28f), 1.15f);
                if (clone != null)
                {
                    tempObjects.Add(clone);
                    volacEyes.Add((clone.transform, eyePos, i * 1.4f));
                }
            }

            var cam = session.Cam;
            float baseYaw = Quaternion.LookRotation(toAltarFlat, Vector3.up).eulerAngles.y;
            float basePitch = Mathf.Asin(Mathf.Clamp((altarTarget.y - camBase.y) / Mathf.Max(0.5f, Vector3.Distance(camBase, altarTarget)), -0.5f, 0.5f)) * -Mathf.Rad2Deg;
            float startFov = session.Fov;

            cam.transform.position = camBase;
            cam.transform.rotation = Quaternion.Euler(basePitch, baseYaw, 0f);
            cam.fieldOfView = startFov;

            bool gongPlayed = false;
            var caption1 = new CaptionState(StoryText.ProtagonistLabel, StoryText.EndingCutscenePossessed1, isEleanor: false, charsPerSec: 21f);
            var caption2 = new CaptionState(StoryText.ProtagonistLabel, StoryText.EndingCutscenePossessed2, isEleanor: false, charsPerSec: 20f);
            float total = Mathf.Max(8.0f, possessedDuration);
            float elapsed = 0f;

            while (elapsed < total && !m_SkipRequested)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                elapsed += dt;

                if (!gongPlayed && elapsed >= 0.08f)
                {
                    gongPlayed = true;
                    if (GameAudio.Bank != null && GameAudio.Bank.gong != null)
                        GameAudio.Play2D(GameAudio.Bank.gong, 0.85f);
                }

                // 0 -> 1.80s: hold in sudden silence on the glowing Liber; 1.80 -> 7.40s: slow, eerie 360° first-person turn
                float turnU = Smoother(Mathf.Clamp01((elapsed - 1.80f) / 5.60f));
                float yaw = baseYaw + 360f * turnU;
                float pitchOffset = Mathf.Sin(turnU * Mathf.PI) * -2.2f; // subtle level gaze across the hovering eyes
                float freezeWeight = 1f - Smoother(Mathf.Clamp01((elapsed - 7.0f) / 1.2f)); // breathing stills as Yelena freezes
                float swayX = (Mathf.PerlinNoise(elapsed * 0.7f, 1.1f) - 0.5f) * 0.022f * freezeWeight;
                float swayY = (Mathf.PerlinNoise(3.7f, elapsed * 0.8f) - 0.5f) * 0.020f * freezeWeight;
                Vector3 camPos = camBase + new Vector3(swayX, swayY, 0f);

                cam.transform.position = camPos;
                cam.transform.rotation = Quaternion.Euler(basePitch + pitchOffset, yaw, 0f);
                cam.fieldOfView = Mathf.Lerp(startFov, startFov - 6f, Smoother(Mathf.Clamp01(elapsed / 8.5f)));

                // Keep all 4 Volac eyes gently bobbing and staring straight into Yelena's camera
                for (int i = 0; i < volacEyes.Count; i++)
                {
                    var (tr, bPos, phase) = volacEyes[i];
                    if (tr == null) continue;
                    Vector3 p = bPos + Vector3.up * (Mathf.Sin(elapsed * 1.7f + phase) * 0.075f);
                    tr.position = p;
                    Vector3 look = camPos - p;
                    if (look.sqrMagnitude > 0.001f) tr.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
                }

                if (sigilMesh != null)
                {
                    float bloom = Smooth(Mathf.Clamp01(elapsed / 1.15f));
                    sigilMesh.localScale = Vector3.one * Mathf.Max(0.001f, bloom);
                    sigilMesh.Rotate(0f, 0f, 22f * dt, Space.Self);
                }
                if (altarLight != null)
                    altarLight.intensity = Mathf.Lerp(1.6f, 5.4f, Smooth(Mathf.Clamp01(elapsed / 1.9f))) * (1f + 0.16f * Mathf.Sin(elapsed * 4.5f));

                // 2-beat natural dialogue synced with the 360° pan and final freeze on the Altar
                if (elapsed < 6.40f)
                    UpdateCutsceneCaption(ref caption1, elapsed, 2.80f, 6.25f, dt);
                else
                    UpdateCutsceneCaption(ref caption2, elapsed, 6.55f, 9.40f, dt);

                // Blood-crimson veil closes in slowly (8.30s -> 10.10s)
                float veilU = Smoother(Mathf.Clamp01((elapsed - 8.30f) / 1.80f));
                if (m_CutsceneVeil != null) m_CutsceneVeil.style.opacity = veilU;

                yield return null;
            }

            if (m_CutsceneVeil != null) m_CutsceneVeil.style.opacity = 1f;
            if (m_CutsceneCaption != null) m_CutsceneCaption.style.opacity = 0f;

            foreach (var go in tempObjects)
                if (go != null) Destroy(go);
            if (sigilHolder != null) sigilHolder.SetActive(false);
            if (liber != null && !liberWasActive) liber.SetActive(false);

            EndEndingCutscene(session);
            onComplete?.Invoke();
        }

        /// <summary>
        /// Truth Ending (~5.5s, inside Foyer at Front Door): door opens as warm golden-white morning light floods
        /// the Foyer; Yelena steps forward into the bloom (staying safely inside Foyer geometry) while Eleanor says goodbye.
        /// </summary>
        IEnumerator TruthExitEndingSequence(Action onComplete)
        {
            var session = BeginCutscene(useUiOverlay: true);
            if (session == null)
            {
                onComplete?.Invoke();
                yield break;
            }

            ShowCutsceneOverlay(new Color(0.99f, 0.94f, 0.83f, 1f), dawnStyle: true);

            var tempObjects = new List<GameObject>();
            Vector3 exitPos = FindFrontDoorPosition(session.Pivot.position);
            Vector3 intoFoyer = ComputeIntoFoyerDirection(exitPos);

            // Keep camera 100% inside the Foyer: start 2.75m inside, step to 1.55m inside (never touches outside void)
            Vector3 camStart = exitPos + intoFoyer * 2.75f + Vector3.up * 1.58f;
            Vector3 camEnd = exitPos + intoFoyer * 1.55f + Vector3.up * 1.60f;
            Vector3 doorAim = exitPos + Vector3.up * 1.50f;

            // Golden dawn lights pouring inward from the front doorway
            var dawnRoot = new GameObject("Truth_Dawn_VFX");
            dawnRoot.transform.position = exitPos + intoFoyer * 0.42f + Vector3.up * 1.55f;
            tempObjects.Add(dawnRoot);

            var dawnKey = dawnRoot.AddComponent<Light>();
            dawnKey.type = LightType.Point;
            dawnKey.color = new Color(1.0f, 0.91f, 0.72f);
            dawnKey.range = 18f;
            dawnKey.intensity = 1.2f;
            dawnKey.shadows = LightShadows.None;

            var bounceGo = new GameObject("Truth_Dawn_Bounce");
            bounceGo.transform.position = exitPos + intoFoyer * 1.85f + Vector3.up * 1.4f;
            tempObjects.Add(bounceGo);
            var dawnBounce = bounceGo.AddComponent<Light>();
            dawnBounce.type = LightType.Point;
            dawnBounce.color = new Color(1.0f, 0.86f, 0.64f);
            dawnBounce.range = 12f;
            dawnBounce.intensity = 0.4f;
            dawnBounce.shadows = LightShadows.None;

            SpawnDawnDust(dawnRoot.transform);

            var cam = session.Cam;
            float startFov = session.Fov;
            cam.transform.position = camStart;
            cam.transform.rotation = Quaternion.LookRotation((doorAim - camStart).normalized, Vector3.up);
            cam.fieldOfView = startFov;

            bool doorAudioPlayed = false;
            var caption = new CaptionState(StoryText.EleanorLabel, StoryText.EndingCutsceneTruth, isEleanor: true, charsPerSec: 19f);
            float total = Mathf.Max(6.5f, truthExitDuration);
            float elapsed = 0f;

            while (elapsed < total && !m_SkipRequested)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                elapsed += dt;

                if (!doorAudioPlayed && elapsed >= 0.08f)
                {
                    doorAudioPlayed = true;
                    if (GameAudio.Bank != null && GameAudio.Bank.doorOpen != null)
                        GameAudio.Play2D(GameAudio.Bank.doorOpen, 0.85f);
                }

                // Step slowly forward toward the warm dawn doorway with fading collapse tremor
                float moveU = Smoother(Mathf.Clamp01(elapsed / 3.60f));
                Vector3 pos = Vector3.Lerp(camStart, camEnd, moveU);
                float bob = Mathf.Sin(elapsed * 4.2f) * 0.020f * (1f - moveU * 0.65f);
                float tremorAmt = Mathf.Lerp(0.018f, 0f, Smooth(Mathf.Clamp01(elapsed / 2.40f)));
                Vector3 tremor = new Vector3(
                    (Mathf.PerlinNoise(elapsed * 22f, 1.9f) - 0.5f) * tremorAmt,
                    (Mathf.PerlinNoise(6.1f, elapsed * 22f) - 0.5f) * tremorAmt,
                    0f);

                cam.transform.position = pos + Vector3.up * bob + tremor;
                Vector3 lookDir = (doorAim + Vector3.up * (0.14f * moveU)) - cam.transform.position;
                if (lookDir.sqrMagnitude > 0.001f)
                    cam.transform.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                cam.fieldOfView = Mathf.Lerp(startFov, startFov + 4.5f, moveU);

                // Warm dawn glow swells gradually across the Foyer before the golden-white veil blooms
                float lightU = Smooth(Mathf.Clamp01(elapsed / 3.40f));
                dawnKey.intensity = Mathf.Lerp(1.2f, 52f, lightU * lightU);
                dawnBounce.intensity = Mathf.Lerp(0.4f, 9.5f, lightU);

                float veilU = Smoother(Mathf.Clamp01((elapsed - 2.45f) / 1.70f));
                if (m_CutsceneVeil != null) m_CutsceneVeil.style.opacity = veilU;

                // Eleanor's farewell over the warm golden-white morning light (4.45s -> 8.25s)
                UpdateCutsceneCaption(ref caption, elapsed, 4.45f, 8.25f, dt);

                yield return null;
            }

            if (m_CutsceneVeil != null) m_CutsceneVeil.style.opacity = 1f;
            if (m_CutsceneCaption != null) m_CutsceneCaption.style.opacity = 0f;

            foreach (var go in tempObjects)
                if (go != null) Destroy(go);

            EndEndingCutscene(session);
            onComplete?.Invoke();
        }

        /// <summary>
        /// Escape Ending (~5.2s, inside Foyer looking back down the corridor): Yelena backs slowly toward the Front Door
        /// while 1 silent Volac watches from the dark Foyer hallway; the heavy door slams shut to midnight black.
        /// </summary>
        IEnumerator EscapeExitEndingSequence(Action onComplete)
        {
            var session = BeginCutscene(useUiOverlay: true);
            if (session == null)
            {
                onComplete?.Invoke();
                yield break;
            }

            ShowCutsceneOverlay(new Color(0.016f, 0.024f, 0.047f, 1f), dawnStyle: false);

            var tempObjects = new List<GameObject>();
            Vector3 exitPos = FindFrontDoorPosition(session.Pivot.position);
            Vector3 intoFoyer = ComputeIntoFoyerDirection(exitPos);

            // Stand inside Foyer looking AWAY from Front Door, backing slowly from 2.65m -> 1.45m (zero void!)
            Vector3 camStart = exitPos + intoFoyer * 2.65f + Vector3.up * 1.58f;
            Vector3 camEnd = exitPos + intoFoyer * 1.45f + Vector3.up * 1.56f;

            // Place 1 silent visual-only Volac eye down the dark Foyer hallway with guaranteed clear sightline
            float hallwayDist = 5.6f;
            if (Physics.Raycast(camStart, intoFoyer, out RaycastHit hit, hallwayDist + 1.0f, GameLayers.SightBlockerMask & ~GameLayers.EnemyMask & ~GameLayers.PlayerMask, QueryTriggerInteraction.Ignore))
                hallwayDist = Mathf.Clamp(hit.distance - 1.1f, 3.0f, hallwayDist);
            Vector3 volacBase = camStart + intoFoyer * hallwayDist + Vector3.up * 0.14f;
            var volacGo = SpawnVisualVolac(volacBase, camStart, new Color(0.72f, 0.42f, 0.96f), 1.45f);
            if (volacGo != null) tempObjects.Add(volacGo);

            // Cold moonlight rim from the cracked doorway behind Yelena to separate foreground Foyer architecture
            var moonGo = new GameObject("Escape_Door_Moonlight");
            moonGo.transform.position = exitPos + intoFoyer * 0.75f + Vector3.up * 2.0f;
            tempObjects.Add(moonGo);
            var moonLight = moonGo.AddComponent<Light>();
            moonLight.type = LightType.Point;
            moonLight.color = new Color(0.45f, 0.56f, 0.82f);
            moonLight.range = 10f;
            moonLight.intensity = 2.0f;
            moonLight.shadows = LightShadows.None;

            var cam = session.Cam;
            float startFov = session.Fov;
            cam.transform.position = camStart;
            cam.transform.rotation = Quaternion.LookRotation((volacBase - camStart).normalized, Vector3.up);
            cam.fieldOfView = startFov;

            bool openPlayed = false;
            bool slamPlayed = false;
            var caption = new CaptionState(StoryText.ProtagonistLabel, StoryText.EndingCutsceneEscape, isEleanor: false, charsPerSec: 21f);
            float total = Mathf.Max(6.5f, escapeExitDuration);
            float elapsed = 0f;

            while (elapsed < total && !m_SkipRequested)
            {
                float dt = Mathf.Min(Time.deltaTime, 0.05f);
                elapsed += dt;

                if (!openPlayed && elapsed >= 0.08f)
                {
                    openPlayed = true;
                    if (GameAudio.Bank != null && GameAudio.Bank.doorOpen != null)
                        GameAudio.Play2D(GameAudio.Bank.doorOpen, 0.75f);
                }

                // 0 -> 3.90s: slow dread step backward toward Front Door while zooming subtly on the watching Volac
                float backU = Smoother(Mathf.Clamp01(elapsed / 3.90f));
                Vector3 pos = Vector3.Lerp(camStart, camEnd, backU);
                float swayX = (Mathf.PerlinNoise(elapsed * 0.75f, 2.3f) - 0.5f) * 0.022f;
                float swayY = Mathf.Sin(elapsed * 3.8f) * 0.017f * (1f - backU * 0.5f);

                // Heavy door slam at 3.90s with a sharp micro-jolt + rapid cut to midnight veil
                Vector3 slamJolt = Vector3.zero;
                if (elapsed >= 3.90f)
                {
                    if (!slamPlayed)
                    {
                        slamPlayed = true;
                        if (GameAudio.Bank != null && GameAudio.Bank.frontDoorClose != null)
                            GameAudio.Play2D(GameAudio.Bank.frontDoorClose, 0.95f);
                    }
                    float j = Mathf.Exp(-(elapsed - 3.90f) * 14f) * 0.065f;
                    slamJolt = new Vector3(0f, -j, 0f);
                }

                Vector3 camPos = pos + new Vector3(swayX, swayY, 0f) + slamJolt;
                cam.transform.position = camPos;

                if (volacGo != null)
                {
                    Vector3 vp = volacBase + Vector3.up * (Mathf.Sin(elapsed * 1.6f) * 0.08f);
                    volacGo.transform.position = vp;
                    Vector3 vLook = camPos - vp;
                    if (vLook.sqrMagnitude > 0.001f) volacGo.transform.rotation = Quaternion.LookRotation(vLook.normalized, Vector3.up);

                    Vector3 cLook = vp - camPos;
                    if (cLook.sqrMagnitude > 0.001f) cam.transform.rotation = Quaternion.LookRotation(cLook.normalized, Vector3.up);
                }
                else
                {
                    cam.transform.rotation = Quaternion.LookRotation(intoFoyer, Vector3.up);
                }

                cam.fieldOfView = Mathf.Lerp(startFov, startFov - 10f, backU);

                // Midnight veil slams shut over 0.34s right as the front door latches
                float veilU = Smooth(Mathf.Clamp01((elapsed - 3.90f) / 0.34f));
                if (m_CutsceneVeil != null) m_CutsceneVeil.style.opacity = veilU;

                // Brief breathless silence after the slam, then caption over the midnight dark (4.75s -> 8.05s)
                UpdateCutsceneCaption(ref caption, elapsed, 4.75f, 8.05f, dt);

                yield return null;
            }

            if (m_CutsceneVeil != null) m_CutsceneVeil.style.opacity = 1f;
            if (m_CutsceneCaption != null) m_CutsceneCaption.style.opacity = 0f;

            foreach (var go in tempObjects)
                if (go != null) Destroy(go);

            EndEndingCutscene(session);
            onComplete?.Invoke();
        }

        // ---------- Ending Cutscene Helpers ----------

        struct CaptionState
        {
            public string Speaker;
            public string Text;
            public bool IsEleanor;
            public float CharsPerSec;
            public bool Started;
            public int Shown;
            public int TickCounter;

            public CaptionState(string speaker, string text, bool isEleanor, float charsPerSec)
            {
                Speaker = speaker;
                Text = text;
                IsEleanor = isEleanor;
                CharsPerSec = charsPerSec;
                Started = false;
                Shown = 0;
                TickCounter = 0;
            }
        }

        void BindCutsceneUi()
        {
            var hud = FindFirstObjectByType<Ashcombe.UI.GameHUD>();
            if (hud == null) return;
            var doc = hud.GetComponent<UIDocument>();
            if (doc == null || doc.rootVisualElement == null) return;
            var root = doc.rootVisualElement;
            m_HudRoot = root.Q("hud-root") ?? root;
            m_CutsceneLayer = root.Q("cutscene-layer");
            m_CutsceneVeil = root.Q("cutscene-veil");
            m_CutsceneCaption = root.Q("cutscene-caption");
            m_CutsceneSpeaker = root.Q<Label>("cutscene-speaker");
            m_CutsceneRule = root.Q("cutscene-rule");
            m_CutsceneText = root.Q<Label>("cutscene-text");
        }

        void ShowCutsceneOverlay(Color veilColor, bool dawnStyle)
        {
            BindCutsceneUi();
            m_UseUiOverlay = true;
            if (m_HudRoot != null) m_HudRoot.AddToClassList("in-cutscene");
            if (m_CutsceneLayer != null)
            {
                m_CutsceneLayer.style.display = DisplayStyle.Flex;
                m_CutsceneLayer.EnableInClassList("dawn-caption", dawnStyle);
            }
            if (m_CutsceneVeil != null)
            {
                m_CutsceneVeil.style.backgroundColor = veilColor;
                m_CutsceneVeil.style.opacity = 0f;
            }
            if (m_CutsceneCaption != null) m_CutsceneCaption.style.opacity = 0f;
            if (m_CutsceneSpeaker != null) m_CutsceneSpeaker.text = "";
            if (m_CutsceneText != null) m_CutsceneText.text = "";
            if (m_CutsceneRule != null) m_CutsceneRule.style.scale = new Scale(new Vector3(0f, 1f, 1f));
        }

        void UpdateCutsceneCaption(ref CaptionState cap, float elapsed, float startTime, float endTime, float dt)
        {
            if (m_CutsceneCaption == null || m_CutsceneText == null) return;
            if (elapsed < startTime)
            {
                m_CutsceneCaption.style.opacity = 0f;
                return;
            }

            if (!cap.Started)
            {
                cap.Started = true;
                if (m_CutsceneSpeaker != null) m_CutsceneSpeaker.text = cap.Speaker;
                if (GameAudio.Bank != null)
                {
                    if (!cap.IsEleanor && GameAudio.Bank.dialogueCue != null)
                        GameAudio.Play2D(GameAudio.Bank.dialogueCue, 0.55f);
                    else if (cap.IsEleanor && GameAudio.Bank.dialogueEleanorTick != null)
                        GameAudio.Play2D(GameAudio.Bank.dialogueEleanorTick, 0.52f);
                }
            }

            float local = elapsed - startTime;
            float fadeIn = Smooth(Mathf.Clamp01(local / 0.28f));
            float fadeOut = 1f - Smooth(Mathf.Clamp01((elapsed - (endTime - 0.38f)) / 0.38f));
            m_CutsceneCaption.style.opacity = fadeIn * fadeOut;

            if (m_CutsceneRule != null)
                m_CutsceneRule.style.scale = new Scale(new Vector3(Smooth(Mathf.Clamp01(local / 0.35f)), 1f, 1f));

            int target = Mathf.Clamp(Mathf.FloorToInt(local * cap.CharsPerSec), 0, cap.Text.Length);
            if (target > cap.Shown)
            {
                int prev = cap.Shown;
                cap.Shown = target;
                for (int i = prev; i < target; i++)
                {
                    char c = cap.Text[i];
                    if (char.IsLetterOrDigit(c))
                    {
                        cap.TickCounter++;
                        int stride = cap.IsEleanor ? 3 : 2;
                        if (cap.TickCounter % stride == 1 && GameAudio.Bank != null)
                        {
                            var clip = cap.IsEleanor ? GameAudio.Bank.dialogueEleanorTick : GameAudio.Bank.dialogueTick;
                            if (clip != null) GameAudio.Play2D(clip, cap.IsEleanor ? 0.34f : 0.28f);
                        }
                    }
                }
            }

            m_CutsceneText.text = cap.Shown >= cap.Text.Length
                ? cap.Text
                : cap.Text.Substring(0, cap.Shown) + "<alpha=#00>" + cap.Text.Substring(cap.Shown);
        }

        static Vector3 FindFrontDoorPosition(Vector3 fallback)
        {
            var exit = FindFirstObjectByType<ExitDoor>();
            if (exit != null) return exit.transform.position;
            var go = GameObject.Find("_Ashcombe Story/Front Door");
            return go != null ? go.transform.position : fallback;
        }

        static Vector3 ComputeIntoFoyerDirection(Vector3 exitPos)
        {
            // Foyer spawn interior reference (-34.2, y, -30.8) guarantees direction points strictly inside Ashcombe Hall
            Vector3 foyerInterior = new Vector3(-34.2f, exitPos.y, -30.8f);
            Vector3 dir = Vector3.ProjectOnPlane(foyerInterior - exitPos, Vector3.up);
            return dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.right;
        }

        /// <summary>
        /// Spawns a 100% visual-only Volac eye clone (no AI, colliders, or audio) facing <paramref name="lookAt"/>
        /// with a subtle rim point light so its silhouette and iris read dramatically in dark rooms.
        /// </summary>
        static GameObject SpawnVisualVolac(Vector3 pos, Vector3 lookAt, Color rimColor, float rimIntensity)
        {
            Transform srcModel = null;
            foreach (var eye in FindObjectsByType<KamikazeEye>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (eye.model != null) { srcModel = eye.model; break; }
                if (eye.transform.childCount > 0) { srcModel = eye.transform.GetChild(0); break; }
            }
            if (srcModel == null) return null;

            var root = new GameObject("Cutscene_Volac_Visual");
            root.transform.position = pos;
            Vector3 toTarget = lookAt - pos;
            if (toTarget.sqrMagnitude > 0.001f)
                root.transform.rotation = Quaternion.LookRotation(toTarget.normalized, Vector3.up);

            var visual = Instantiate(srcModel.gameObject, root.transform, false);
            visual.SetActive(true);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = srcModel.localRotation;
            visual.transform.localScale = srcModel.localScale;

            // Strip any scripts, colliders, navmesh agents, rigidbodies, or audio sources so it is pure visual geometry
            foreach (var mb in visual.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb);
            foreach (var col in visual.GetComponentsInChildren<Collider>(true)) Destroy(col);
            foreach (var aud in visual.GetComponentsInChildren<AudioSource>(true)) Destroy(aud);
            foreach (var rb in visual.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);
            foreach (var ag in visual.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true)) Destroy(ag);

            // Center the actual rendered eyeball mesh on root.transform.position (its prefab pivot sits at floor y=0!)
            var renderers = visual.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length > 0)
            {
                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                Vector3 centerOffset = b.center - root.transform.position;
                visual.transform.position -= centerOffset;
            }

            // Subtle rim light slightly in front of the Volac toward the viewer so the eye is clearly legible
            var rimGo = new GameObject("Volac_Rim");
            rimGo.transform.SetParent(root.transform, false);
            rimGo.transform.localPosition = new Vector3(0f, 0.12f, 1.05f);
            var rim = rimGo.AddComponent<Light>();
            rim.type = LightType.Point;
            rim.color = rimColor;
            rim.range = 4.6f;
            rim.intensity = rimIntensity;
            rim.shadows = LightShadows.None;

            return root;
        }

        void SpawnDawnDust(Transform parent)
        {
            var go = new GameObject("DawnDust_PS");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 5f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 3.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.12f, 0.35f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.022f, 0.055f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.0f, 0.94f, 0.78f, 0.85f),
                new Color(1.0f, 0.86f, 0.56f, 0.85f));
            main.gravityModifier = -0.05f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 140;

            var emission = ps.emission;
            emission.rateOverTime = 38f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.8f, 2.2f, 1.4f);

            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (emberParticleMaterial != null)
            {
                psr.sharedMaterial = emberParticleMaterial;
            }
            else
            {
                var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    var mat = new Material(shader);
                    mat.SetColor("_BaseColor", new Color(1.0f, 0.92f, 0.72f, 0.9f));
                    psr.sharedMaterial = mat;
                }
            }
            ps.Play();
        }

        // ---------- URP Particle System (Crimson Embers) ----------

        void SpawnCrimsonEmbers(Transform parent)
        {
            var go = new GameObject("CrimsonEmbers_PS");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 5f;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.18f, 0.48f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.042f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.85f, 0.02f, 0.02f, 0.95f),
                new Color(1.0f, 0.14f, 0.03f, 0.95f));
            main.gravityModifier = -0.14f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 220;

            var emission = ps.emission;
            emission.rateOverTime = 55f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.28f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.28f;
            noise.frequency = 0.9f;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (emberParticleMaterial != null)
            {
                psr.sharedMaterial = emberParticleMaterial;
            }
            else
            {
                var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    var mat = new Material(shader);
                    mat.SetColor("_BaseColor", new Color(0.95f, 0.04f, 0.03f, 1f));
                    psr.sharedMaterial = mat;
                }
            }
            ps.Play();
        }

        // ---------- Safe Cutscene Session Management ----------

        class Session
        {
            public PlayerController Player;
            public Camera Cam;
            public Transform Pivot;
            public Vector3 LocalPos;
            public Quaternion LocalRot;
            public float Fov;
            public UIDocument HudDoc;
            public DisplayStyle PrevHudDisplay;
            public readonly List<(GhostBrain brain, float prevHold)> HeldEnemies = new List<(GhostBrain, float)>();
        }

        Session BeginCutscene(bool useUiOverlay = false)
        {
            var player = PlayerController.Instance;
            if (player == null || player.cameraPivot == null) return null;
            var cam = player.cameraPivot.GetComponentInChildren<Camera>();
            if (cam == null) return null;

            IsPlaying = true;
            m_SkipRequested = false;
            player.InputLocked = true;

            var s = new Session
            {
                Player = player,
                Cam = cam,
                Pivot = player.cameraPivot,
                LocalPos = cam.transform.localPosition,
                LocalRot = cam.transform.localRotation,
                Fov = cam.fieldOfView
            };

            // Hide HUD cleanly during legacy cutscenes; ending cutscenes keep the UIDocument visible and use .in-cutscene + cutscene-layer.
            if (!useUiOverlay)
            {
                var hud = FindFirstObjectByType<Ashcombe.UI.GameHUD>();
                if (hud != null)
                {
                    s.HudDoc = hud.GetComponent<UIDocument>();
                    if (s.HudDoc != null && s.HudDoc.rootVisualElement != null)
                    {
                        s.PrevHudDisplay = s.HudDoc.rootVisualElement.style.display.value;
                        s.HudDoc.rootVisualElement.style.display = DisplayStyle.None;
                    }
                }
            }

            // Safely hold active enemies so the player cannot be unfairly attacked mid-cutscene
            foreach (var brain in FindObjectsByType<GhostBrain>(FindObjectsSortMode.None))
            {
                s.HeldEnemies.Add((brain, brain.HoldUntil));
                brain.HoldUntil = float.MaxValue;
            }

            return s;
        }

        void EndEndingCutscene(Session s)
        {
            // Keep cutscene-layer veil + InputLocked active until EndingScreen finishes fading over the veil and calls DismissEndingOverlay().
            if (s != null)
            {
                if (s.Cam != null)
                {
                    s.Cam.transform.localPosition = s.LocalPos;
                    s.Cam.transform.localRotation = s.LocalRot;
                    s.Cam.fieldOfView = s.Fov;
                }
                foreach (var (brain, prevHold) in s.HeldEnemies)
                    if (brain != null) brain.HoldUntil = prevHold;
            }
            IsPlaying = false;
            IsOpening = false;
            m_SkipRequested = false;
        }

        void EndCutscene(Session s, bool fadeHudIn = false)
        {
            if (s != null)
            {
                if (s.Cam != null)
                {
                    s.Cam.transform.localPosition = s.LocalPos;
                    s.Cam.transform.localRotation = s.LocalRot;
                    s.Cam.fieldOfView = s.Fov;
                }
                if (s.HudDoc != null && s.HudDoc.rootVisualElement != null)
                {
                    s.HudDoc.rootVisualElement.style.display = s.PrevHudDisplay;
                    if (fadeHudIn) StartCoroutine(FadeHudOpacity(s.HudDoc.rootVisualElement, 0.35f));
                }

                foreach (var (brain, prevHold) in s.HeldEnemies)
                    if (brain != null) brain.HoldUntil = prevHold;

                if (s.Player != null)
                {
                    var health = s.Player.GetComponent<PlayerHealth>();
                    if (health == null || !health.IsDead)
                    {
                        s.Player.InputLocked = false;
                        PlayerController.LockCursor(true);
                    }
                }
            }
            IsPlaying = false;
            IsOpening = false;
            m_SkipRequested = false;
        }

        static IEnumerator FadeHudOpacity(VisualElement root, float duration)
        {
            if (root == null) yield break;
            root.style.opacity = 0f;
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                root.style.opacity = Smoother(t / duration);
                yield return null;
            }
            root.style.opacity = 1f;
        }

        static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        static float Smoother(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * t * (t * (t * 6f - 15f) + 10f);
        }

        /// <summary>Piecewise uniform Catmull-Rom spline through 2+ control points for silky C1 camera motion.</summary>
        static Vector3 SampleSpline(Vector3[] pts, float t)
        {
            int count = pts.Length;
            if (count == 0) return Vector3.zero;
            if (count == 1) return pts[0];
            float scaled = Mathf.Clamp01(t) * (count - 1);
            int i = Mathf.Min(Mathf.FloorToInt(scaled), count - 2);
            float u = scaled - i;

            Vector3 p0 = i > 0 ? pts[i - 1] : pts[0] + (pts[0] - pts[1]);
            Vector3 p1 = pts[i];
            Vector3 p2 = pts[i + 1];
            Vector3 p3 = i + 2 < count ? pts[i + 2] : pts[count - 1] + (pts[count - 1] - pts[count - 2]);

            float u2 = u * u;
            float u3 = u2 * u;
            return 0.5f * (
                (2f * p1) +
                (-p0 + p2) * u +
                (2f * p0 - 5f * p1 + 4f * p2 - p3) * u2 +
                (-p0 + 3f * p1 - 3f * p2 + p3) * u3);
        }
    }
}
