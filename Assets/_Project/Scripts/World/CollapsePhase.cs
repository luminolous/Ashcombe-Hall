using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Ashcombe.AI;
using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;
using UnityEngine.AI;

namespace Ashcombe.World
{
    /// <summary>
    /// Truth ending, last act (Story Bible "bookUnmade = true"): every servant stops and fades, and the house itself
    /// becomes the threat. The lights go out one by one from the far end of the house toward the Foyer, debris
    /// falls around the player, the ground shakes, and there is a time limit to reach the front door
    /// (<see cref="ExitDoor"/>). Running out of time is death.
    /// </summary>
    public class CollapsePhase : MonoBehaviour
    {
        public float timeLimit = 90f;
        [Tooltip("The front door (lights die from the farthest toward it).")]
        public Transform exit;
        [Tooltip("Seconds between falling debris near the player.")]
        public float debrisInterval = 2.2f;
        [Tooltip("Camera shake, metres (grows to 2.5x by the end, plus a kick when debris lands).")]
        public float shakeAmplitude = 0.12f;
        [Tooltip("Camera roll / pitch shake, degrees.")]
        public float shakeTilt = 1.6f;
        [Tooltip("Dust falling from the ceiling and puffing up where debris lands (empty = no dust).")]
        public Material dustMaterial;
        public Material debrisMaterial;
        [Tooltip("Ceiling beam that comes down with the plaster.")]
        public Material beamMaterial;
        [Tooltip("Height the debris falls from (the ceiling is ~4.4 m).")]
        public float dropHeight = 4f;
        [Tooltip("Rumble loop while the house falls (wired by GameAudio; empty = silent).")]
        public AudioSource rumble;

        public bool Active { get; private set; }
        public float SecondsLeft => Active ? Mathf.Max(0f, m_EndTime - Time.time) : timeLimit;

        float m_StartTime, m_EndTime, m_NextDebris;
        readonly List<Light> m_Lights = new List<Light>();
        int m_LightsOut;
        bool m_Dead;
        Transform m_Shaken;
        float m_Kick; // extra shake when debris lands
        Vector3 m_ShakeRest;
        Quaternion m_ShakeRestRot = Quaternion.identity;
        ParticleSystem m_CeilingDust;

        void Start()
        {
            GameState.Instance.Changed += OnStateChanged;
            GameEvents.EndingRequested += OnEnding;
            OnStateChanged();
        }

        void OnDestroy()
        {
            if (GameState.Exists) GameState.Instance.Changed -= OnStateChanged;
            GameEvents.EndingRequested -= OnEnding;
        }

        // Out of the door: the house can fall without us.
        void OnEnding(Ending ending)
        {
            m_Dead = true;
            if (rumble != null) rumble.Stop();
            RestCamera();
            if (m_CeilingDust != null) m_CeilingDust.Stop();
        }

        void OnStateChanged()
        {
            if (!Active && GameState.Instance.BookUnmade) Begin();
        }

        public void Begin()
        {
            if (Active) return;
            Active = true;
            m_StartTime = Time.time;
            m_EndTime = Time.time + timeLimit;
            m_NextDebris = Time.time + 2f;
            if (rumble != null) rumble.Play();

            // The servants are free: they stop and fade.
            foreach (var brain in FindObjectsByType<GhostBrain>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Fade(brain.gameObject);
            foreach (var g in FindObjectsByType<Gargoyle>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                g.enabled = false;
            var awakener = FindAnyObjectByType<EffigyAwakener>();
            if (awakener != null) awakener.enabled = false;

            // Lights of the house, farthest from the front door first.
            Vector3 door = exit != null ? exit.position : transform.position;
            m_Lights.AddRange(FindObjectsByType<Light>(FindObjectsSortMode.None)
                .Where(l => l.type != LightType.Directional && l.enabled && !l.transform.root.name.StartsWith("Ritual Wing")
                            && (exit == null || !l.transform.IsChildOf(exit))) // the lamp over the way out stays on
                .OrderByDescending(l => (l.transform.position - door).sqrMagnitude));

            var player = PlayerController.Instance;
            if (player != null)
            {
                var cam = player.GetComponentInChildren<Camera>();
                if (cam != null) { m_Shaken = cam.transform; m_ShakeRest = m_Shaken.localPosition; m_ShakeRestRot = m_Shaken.localRotation; }
            }
            m_CeilingDust = CeilingDust();
        }

        static void Fade(GameObject enemy)
        {
            if (!enemy.activeInHierarchy) { enemy.SetActive(false); return; }
            var fx = new GameObject("Released");
            fx.transform.position = enemy.transform.position + Vector3.up * 1.6f;
            var light = fx.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.8f, 0.9f, 1f);
            light.range = 5f;
            light.intensity = 3f;
            light.shadows = LightShadows.None;
            fx.AddComponent<FadeAndDestroy>().duration = 2.5f;
            enemy.SetActive(false);
        }

        void Update()
        {
            if (!Active || m_Dead) return;
            float t = Mathf.Clamp01((Time.time - m_StartTime) / timeLimit);

            // Darkness closes in on the Foyer: by the end only the last few lights burn.
            int target = Mathf.FloorToInt(t * m_Lights.Count * 0.9f);
            while (m_LightsOut < target && m_LightsOut < m_Lights.Count)
            {
                var l = m_Lights[m_LightsOut++];
                if (l != null) l.enabled = false;
            }

            Shake(t);
            UpdateCeilingDust(t);
            if (Time.time >= m_NextDebris)
            {
                m_NextDebris = Time.time + Mathf.Lerp(debrisInterval, debrisInterval * 0.4f, t) * Random.Range(0.75f, 1.25f);
                DropDebris();
                if (t > 0.4f && Random.value < 0.5f) DropDebris(); // later on, two at once
            }

            if (Time.time >= m_EndTime) Die();
        }

        void Shake(float t)
        {
            if (m_Shaken == null) return;
            m_Kick = Mathf.MoveTowards(m_Kick, 0f, Time.deltaTime * 3f);
            float k = Mathf.Lerp(0.6f, 2.5f, t) + m_Kick * 3f;
            float a = shakeAmplitude * k;
            float n1 = Mathf.PerlinNoise(Time.time * 22f, 0f) - 0.5f, n2 = Mathf.PerlinNoise(0f, Time.time * 22f) - 0.5f;
            float n3 = Mathf.PerlinNoise(Time.time * 9f, 7.3f) - 0.5f;
            m_Shaken.localPosition = m_ShakeRest + new Vector3(n1 * a, n2 * a, 0f);
            m_Shaken.localRotation = m_ShakeRestRot * Quaternion.Euler(n2 * shakeTilt * k, 0f, n3 * shakeTilt * 2f * k);
        }

        void RestCamera()
        {
            if (m_Shaken == null) return;
            m_Shaken.localPosition = m_ShakeRest;
            m_Shaken.localRotation = m_ShakeRestRot;
        }

        // ---------- Dust ----------

        ParticleSystem NewDust(string name)
        {
            if (dustMaterial == null) return null;
            var go = new GameObject(name);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 800;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = dustMaterial;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return ps;
        }

        /// <summary>Fine dust sifting down from the ceiling around the player, thicker as the house goes.</summary>
        ParticleSystem CeilingDust()
        {
            var ps = NewDust("Ceiling Dust");
            if (ps == null) return null;
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 5.5f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.1f);
            main.startColor = new Color(0.78f, 0.72f, 0.62f, 0.75f);
            main.gravityModifier = 0.09f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(16f, 0.1f, 16f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.25f;
            noise.frequency = 0.4f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(FadeCurve(0.1f, 0.85f));
            ps.Play();
            return ps;
        }

        void UpdateCeilingDust(float t)
        {
            if (m_CeilingDust == null) return;
            var player = PlayerController.Instance;
            if (player != null) m_CeilingDust.transform.position = player.transform.position + Vector3.up * dropHeight;
            var em = m_CeilingDust.emission;
            em.rateOverTime = Mathf.Lerp(25f, 140f, t) + m_Kick * 200f;
        }

        /// <summary>A cloud where a chunk of ceiling hits the floor, or a trickle where it tears loose above.</summary>
        void Puff(Vector3 at, bool falling)
        {
            var ps = NewDust("Dust Puff");
            if (ps == null) return;
            ps.transform.position = at;
            var main = ps.main;
            main.duration = 0.2f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
            main.startSpeed = falling ? new ParticleSystem.MinMaxCurve(0.2f, 0.8f) : new ParticleSystem.MinMaxCurve(0.6f, 2.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.2f);
            main.startColor = new Color(0.6f, 0.55f, 0.48f, 0.5f);
            main.gravityModifier = falling ? 0.25f : -0.04f;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(falling ? 14 : 36)) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.6f;
            shape.rotation = falling ? new Vector3(90f, 0f, 0f) : new Vector3(-90f, 0f, 0f);
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.8f));
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(FadeCurve(0.05f, 0.4f));
            ps.Play();
            Destroy(ps.gameObject, 3f);
        }

        static Gradient FadeCurve(float fadeIn, float fadeOutFrom)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, fadeIn), new GradientAlphaKey(1f, fadeOutFrom), new GradientAlphaKey(0f, 1f) });
            return g;
        }

        /// <summary>A chunk of ceiling lands a few metres from the player, never in a narrow passage.</summary>
        void DropDebris()
        {
            var player = PlayerController.Instance;
            if (player == null || player.transform.position.x > 120f) return; // not in the Ritual Wing
            Vector3 p = player.transform.position;
            for (int i = 0; i < 8; i++)
            {
                Vector2 r = Random.insideUnitCircle.normalized * Random.Range(2.5f, 5f);
                Vector3 c = p + new Vector3(r.x, 0f, r.y);
                if (!NavMesh.SamplePosition(c, out NavMeshHit hit, 1f, NavMesh.AllAreas)) continue;
                if (!NavMesh.FindClosestEdge(hit.position, out NavMeshHit edge, NavMesh.AllAreas) || edge.distance < 1.4f) continue;

                StartCoroutine(Fall(BuildDebris(hit.position), hit.position));
                return;
            }
        }

        /// <summary>A heap of plaster chunks and a broken beam; blocks the way like furniture once down.</summary>
        GameObject BuildDebris(Vector3 ground)
        {
            var pile = new GameObject("Debris");
            pile.transform.SetPositionAndRotation(ground + Vector3.up * dropHeight, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            for (int i = 0; i < 4; i++)
            {
                var chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(chunk.GetComponent<Collider>());
                chunk.name = "Plaster";
                chunk.transform.SetParent(pile.transform, false);
                float s = Random.Range(0.28f, 0.55f);
                chunk.transform.localPosition = new Vector3(Random.Range(-0.45f, 0.45f), s * 0.4f, Random.Range(-0.35f, 0.35f));
                chunk.transform.localRotation = Quaternion.Euler(Random.Range(-25f, 25f), Random.Range(0f, 360f), Random.Range(-25f, 25f));
                chunk.transform.localScale = new Vector3(s, s * Random.Range(0.4f, 0.8f), s * Random.Range(0.7f, 1.2f));
                if (debrisMaterial != null) chunk.GetComponent<MeshRenderer>().sharedMaterial = debrisMaterial;
            }
            var beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(beam.GetComponent<Collider>());
            beam.name = "Beam";
            beam.transform.SetParent(pile.transform, false);
            beam.transform.localPosition = new Vector3(0f, 0.22f, 0f);
            beam.transform.localRotation = Quaternion.Euler(0f, Random.Range(-30f, 30f), Random.Range(8f, 18f));
            beam.transform.localScale = new Vector3(Random.Range(1.3f, 1.8f), 0.2f, 0.2f);
            if (beamMaterial != null) beam.GetComponent<MeshRenderer>().sharedMaterial = beamMaterial;
            return pile;
        }

        IEnumerator Fall(GameObject pile, Vector3 ground)
        {
            Vector3 from = pile.transform.position;
            Puff(from + Vector3.down * 0.2f, falling: true);
            for (float t = 0f; t < 1f && pile != null; t += Time.deltaTime / 0.45f)
            {
                pile.transform.position = Vector3.Lerp(from, ground, t * t); // accelerates
                yield return null;
            }
            if (pile == null) yield break;
            pile.transform.position = ground;
            var block = pile.AddComponent<BoxCollider>();
            block.center = new Vector3(0f, 0.3f, 0f);
            block.size = new Vector3(1.3f, 0.6f, 1f);
            m_Kick = 1f;
            Puff(ground + Vector3.up * 0.2f, falling: false);
            NoiseSystem.Emit(ground, 8f, NoiseType.Impact, gameObject, playerTrace: false);
        }

        void Die()
        {
            m_Dead = true;
            if (rumble != null) rumble.Stop();
            RestCamera();
            if (m_CeilingDust != null) m_CeilingDust.Stop();
            var player = PlayerController.Instance;
            if (player != null) PlayerHealth.Of(player.gameObject).Kill(this, StoryText.CollapseDeath);
        }

        void OnDisable() => RestCamera();
    }
}
