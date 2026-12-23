using System;
using System.Collections;
using System.Collections.Generic;
using Ashcombe.AI;
using Ashcombe.Player;
using Ashcombe.Puzzles;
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
    public class CutsceneDirector : MonoBehaviour
    {
        public static CutsceneDirector Instance { get; private set; }
        public static bool IsPlaying { get; private set; }

        [Header("References (wired by HeroPropModels)")]
        [Tooltip("The Liber Vinculorum story object (re-shown on the altar during the Unmake cutscene).")]
        public GameObject liberObject;
        [Tooltip("Material for the Unity URP crimson ember particle system (e.g. Dust.mat).")]
        public Material emberParticleMaterial;

        [Header("Music Box Cutscene")]
        public float musicBoxDuration = 2.6f;

        [Header("Unmake Liber Cutscene")]
        public float unmakeDuration = 4.6f;

        bool m_SkipRequested;
        GUIStyle m_SkipStyle;

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            IsPlaying = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
            IsPlaying = false;
        }

        void Update()
        {
            if (!IsPlaying) return;
            var kb = Keyboard.current;
            if (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame))
                m_SkipRequested = true;
        }

        void OnGUI()
        {
            if (!IsPlaying) return;
            if (m_SkipStyle == null)
            {
                m_SkipStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 15,
                    alignment = TextAnchor.LowerRight,
                    normal = { textColor = new Color(0.88f, 0.84f, 0.78f, 0.75f) }
                };
            }
            GUI.Label(new Rect(Screen.width - 260, Screen.height - 44, 240, 28), "[Space / Esc] Skip", m_SkipStyle);
        }

        // ---------- Public Cutscene Triggers ----------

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

        // ---------- Sequences ----------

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

        // ---------- URP Particle System (Crimson Embers) ----------

        void SpawnCrimsonEmbers(Transform parent)
        {
            var go = new GameObject("CrimsonEmbers_PS");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();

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

        Session BeginCutscene()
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

            // Hide HUD cleanly during cutscene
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

            // Safely hold active enemies so the player cannot be unfairly attacked mid-cutscene
            foreach (var brain in FindObjectsByType<GhostBrain>(FindObjectsSortMode.None))
            {
                s.HeldEnemies.Add((brain, brain.HoldUntil));
                brain.HoldUntil = float.MaxValue;
            }

            return s;
        }

        void EndCutscene(Session s)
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
                    s.HudDoc.rootVisualElement.style.display = s.PrevHudDisplay;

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
            m_SkipRequested = false;
        }

        static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }
    }
}
