using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Ashcombe.Puzzles
{
    /// <summary>
    /// Luxury Crimson & Molten Gold VFX controller for the Ritual Wing's Sigil Circle.
    /// Drives animated floor-circle emission, per-plaque aura pillars, rising crimson-gold embers,
    /// energy beams flowing to the circle centre, wrong-sigil blood flash, and the Solved centre vortex.
    /// </summary>
    [RequireComponent(typeof(SigilCircle))]
    public class RitualCircleVFX : MonoBehaviour
    {
        [Header("References (wired by HeroPropModels)")]
        [Tooltip("The floor magic circle renderer(s) (e.g. magic circle model (1)).")]
        public Renderer[] floorCircleRenderers;
        [Tooltip("Soft particle material (e.g. Dust.mat) tinted Crimson & Gold at runtime.")]
        public Material particleMaterial;

        [Header("Crimson & Molten Gold Palette")]
        public Color crimsonDeep = new Color(0.72f, 0.015f, 0.015f);
        public Color moltenGold = new Color(1.0f, 0.62f, 0.14f);
        public Color wrongFlashColor = new Color(1.2f, 0.01f, 0.01f);

        SigilCircle m_Circle;
        MaterialPropertyBlock m_FloorBlock;
        Material m_BeamMat;
        Material m_PillarMat;
        Material m_RingMat;

        class PlaqueVFX
        {
            public SigilPlaque Plaque;
            public GameObject Root;
            public Light PointLight;
            public ParticleSystem Embers;
            public LineRenderer Beam;
            public GameObject Pillar;
            public float TargetIntensity;
        }

        readonly Dictionary<SigilPlaque, PlaqueVFX> m_PlaqueVfx = new Dictionary<SigilPlaque, PlaqueVFX>();
        ParticleSystem m_CenterIdleEmbers;
        ParticleSystem m_CenterSolvedVortex;
        Light m_CenterLight;
        Transform m_CenterRing;
        float m_WrongFlash;
        float m_SolvedBlend;

        void Awake()
        {
            m_Circle = GetComponent<SigilCircle>();
            m_FloorBlock = new MaterialPropertyBlock();
            CreateSharedMaterials();
            BuildCenterVFX();
            BuildPlaqueVFX();
        }

        void OnEnable()
        {
            if (m_Circle == null) return;
            m_Circle.PlaqueActivated += OnPlaqueActivated;
            m_Circle.WrongPlaquePressed += OnWrongPlaque;
            m_Circle.CircleSolved += OnSolved;
        }

        void OnDisable()
        {
            if (m_Circle == null) return;
            m_Circle.PlaqueActivated -= OnPlaqueActivated;
            m_Circle.WrongPlaquePressed -= OnWrongPlaque;
            m_Circle.CircleSolved -= OnSolved;
        }

        void Start()
        {
            SyncAllPlaques();
        }

        void Update()
        {
            float t = Time.time;

            // Smoothly blend solved state
            bool solved = m_Circle != null && m_Circle.Solved;
            m_SolvedBlend = Mathf.MoveTowards(m_SolvedBlend, solved ? 1f : 0f, Time.deltaTime * 1.4f);

            // Decay wrong-sigil flash
            if (m_WrongFlash > 0f) m_WrongFlash = Mathf.Max(0f, m_WrongFlash - Time.deltaTime * 1.6f);

            // 1. Animate floor magic circle emission (Crimson idle -> Molten Crimson-Gold solved)
            if (floorCircleRenderers != null && floorCircleRenderers.Length > 0)
            {
                float progressFrac = m_Circle != null ? Mathf.Clamp01(m_Circle.Progress / 4f) : 0f;
                float pulse = 0.85f + 0.15f * Mathf.Sin(t * (solved ? 3.2f : 1.6f));
                Color baseGlow = Color.Lerp(crimsonDeep * 0.85f, Color.Lerp(crimsonDeep, moltenGold, 0.45f) * 3.0f, Mathf.Max(progressFrac * 0.7f, m_SolvedBlend));
                Color finalGlow = Color.Lerp(baseGlow * pulse, wrongFlashColor * 3.5f, m_WrongFlash);

                foreach (var r in floorCircleRenderers)
                {
                    if (r == null) continue;
                    r.GetPropertyBlock(m_FloorBlock);
                    m_FloorBlock.SetColor("_EmissionColor", finalGlow);
                    r.SetPropertyBlock(m_FloorBlock);
                }
            }

            // 2. Animate each plaque's light, beam shimmer, and aura pillar
            foreach (var kv in m_PlaqueVfx)
            {
                var v = kv.Value;
                bool active = v.Plaque != null && v.Plaque.Pressed;
                float target = active ? (solved ? 3.2f : 2.1f) : 0f;
                if (v.PointLight != null)
                {
                    float flicker = 1f + 0.08f * Mathf.Sin(t * 5.3f + v.Plaque.transform.position.x);
                    v.PointLight.intensity = Mathf.MoveTowards(v.PointLight.intensity, target * flicker, Time.deltaTime * 6f);
                    v.PointLight.enabled = v.PointLight.intensity > 0.02f;
                }
                if (v.Pillar != null) v.Pillar.SetActive(active);
                if (v.Beam != null)
                {
                    v.Beam.enabled = active;
                    if (active)
                    {
                        float w = (solved ? 0.055f : 0.038f) * (0.85f + 0.15f * Mathf.Sin(t * 6f));
                        v.Beam.startWidth = w;
                        v.Beam.endWidth = w * 0.65f;
                    }
                }
                if (v.Embers != null)
                {
                    var em = v.Embers.emission;
                    em.enabled = active;
                }
            }

            // 3. Animate centre circle halo ring & vortex light
            if (m_CenterRing != null)
            {
                m_CenterRing.gameObject.SetActive(m_SolvedBlend > 0.02f);
                m_CenterRing.localScale = Vector3.one * Mathf.Lerp(0.2f, 1f, m_SolvedBlend);
                m_CenterRing.Rotate(0f, 28f * Time.deltaTime, 0f, Space.Self);
            }
            if (m_CenterLight != null)
            {
                float cPulse = 1f + 0.14f * Mathf.Sin(t * 3.5f);
                m_CenterLight.intensity = Mathf.Lerp(0.55f, 4.2f, m_SolvedBlend) * cPulse;
                m_CenterLight.color = Color.Lerp(crimsonDeep, moltenGold, m_SolvedBlend * 0.45f);
            }
            if (m_CenterSolvedVortex != null)
            {
                var em = m_CenterSolvedVortex.emission;
                em.enabled = solved;
            }
        }

        void OnPlaqueActivated(SigilPlaque plaque, int progress)
        {
            SyncAllPlaques();
            if (plaque != null) StartCoroutine(ShockwavePulse(plaque.transform.position + Vector3.up * 0.09f));
        }

        void OnWrongPlaque(SigilPlaque plaque)
        {
            m_WrongFlash = 1f;
            SyncAllPlaques();
        }

        void OnSolved()
        {
            SyncAllPlaques();
            StartCoroutine(ShockwavePulse(transform.position + Vector3.up * 0.08f, 3.6f, 0.9f));
        }

        void SyncAllPlaques()
        {
            foreach (var kv in m_PlaqueVfx)
            {
                var v = kv.Value;
                bool active = v.Plaque != null && v.Plaque.Pressed;
                if (v.Embers != null)
                {
                    var em = v.Embers.emission;
                    em.enabled = active;
                }
                if (v.Pillar != null) v.Pillar.SetActive(active);
                if (v.Beam != null) v.Beam.enabled = active;
            }
        }

        // ---------- Runtime VFX Builders ----------

        void CreateSharedMaterials()
        {
            var unlit = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");

            m_BeamMat = new Material(unlit) { name = "RitualBeam_Mat" };
            ConfigureAdditive(m_BeamMat, new Color(1.0f, 0.42f, 0.08f, 0.85f));

            m_PillarMat = new Material(unlit) { name = "RitualPillar_Mat" };
            ConfigureAdditive(m_PillarMat, new Color(0.90f, 0.22f, 0.04f, 0.16f));

            m_RingMat = new Material(unlit) { name = "RitualRing_Mat" };
            ConfigureAdditive(m_RingMat, new Color(1.0f, 0.56f, 0.14f, 0.75f));
        }

        static void ConfigureAdditive(Material mat, Color color)
        {
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 1f); // Additive
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }

        void BuildCenterVFX()
        {
            var root = new GameObject("CircleVFX_Center").transform;
            root.SetParent(transform, false);
            root.localPosition = Vector3.up * 0.05f;

            // Subtle ambient crimson-gold floor light at circle centre (no shadows!)
            var lightGo = new GameObject("CenterLight");
            lightGo.transform.SetParent(root, false);
            lightGo.transform.localPosition = Vector3.up * 0.75f;
            m_CenterLight = lightGo.AddComponent<Light>();
            m_CenterLight.type = LightType.Point;
            m_CenterLight.color = crimsonDeep;
            m_CenterLight.range = 6.5f;
            m_CenterLight.intensity = 0.55f;
            m_CenterLight.shadows = LightShadows.None;

            // Gentle idle ambient embers drifting up from the ritual circle
            m_CenterIdleEmbers = CreateEmberSystem(root, "IdleEmbers", radius: 2.8f, rate: 14f, speedMin: 0.08f, speedMax: 0.24f, sizeMax: 0.032f, orbital: 0f);

            // Dramatic Solved vortex of swirling molten gold & deep crimson embers in the centre!
            m_CenterSolvedVortex = CreateEmberSystem(root, "SolvedVortex", radius: 1.15f, rate: 65f, speedMin: 0.35f, speedMax: 0.85f, sizeMax: 0.048f, orbital: 1.4f);
            var em = m_CenterSolvedVortex.emission;
            em.enabled = false;

            // Rotating golden-crimson energy ring around CircleCentre when solved
            var ringGo = new GameObject("SolvedCenterRing");
            ringGo.transform.SetParent(root, false);
            ringGo.transform.localPosition = Vector3.up * 0.04f;
            var lr = ringGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = 48;
            lr.startWidth = 0.045f;
            lr.endWidth = 0.045f;
            lr.sharedMaterial = m_RingMat;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            for (int i = 0; i < 48; i++)
            {
                float a = i * Mathf.PI * 2f / 48f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * 1.18f, 0f, Mathf.Sin(a) * 1.18f));
            }
            m_CenterRing = ringGo.transform;
            ringGo.SetActive(false);
        }

        void BuildPlaqueVFX()
        {
            if (m_Circle == null) return;
            foreach (var plaque in m_Circle.plaques)
            {
                if (plaque == null || m_PlaqueVfx.ContainsKey(plaque)) continue;

                var root = new GameObject("PlaqueVFX");
                root.transform.SetParent(plaque.transform, false);
                root.transform.localPosition = Vector3.up * 0.08f;

                // Warm crimson-gold point light (no shadows)
                var lgo = new GameObject("GlowLight");
                lgo.transform.SetParent(root.transform, false);
                lgo.transform.localPosition = Vector3.up * 0.45f;
                var pl = lgo.AddComponent<Light>();
                pl.type = LightType.Point;
                pl.color = Color.Lerp(crimsonDeep, moltenGold, 0.55f);
                pl.range = 3.2f;
                pl.intensity = 0f;
                pl.shadows = LightShadows.None;
                pl.enabled = false;

                // Vertical soft light aura pillar
                var pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                pillar.name = "AuraPillar";
                Destroy(pillar.GetComponent<Collider>());
                pillar.transform.SetParent(root.transform, false);
                pillar.transform.localPosition = Vector3.up * 1.05f;
                pillar.transform.localScale = new Vector3(0.72f, 1.05f, 0.72f);
                var pr = pillar.GetComponent<MeshRenderer>();
                pr.sharedMaterial = m_PillarMat;
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pr.receiveShadows = false;
                pillar.SetActive(false);

                // Rising molten gold & crimson sparks from the pressed plaque
                var embers = CreateEmberSystem(root.transform, "PlaqueEmbers", radius: 0.42f, rate: 28f, speedMin: 0.25f, speedMax: 0.65f, sizeMax: 0.036f, orbital: 0.4f);
                var em = embers.emission;
                em.enabled = false;

                // Energy beam flowing from plaque along the floor to the circle centre
                var beamGo = new GameObject("EnergyBeam");
                beamGo.transform.SetParent(root.transform, false);
                var lr = beamGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.SetPosition(0, plaque.transform.position + Vector3.up * 0.07f);
                lr.SetPosition(1, transform.position + Vector3.up * 0.07f);
                lr.startWidth = 0.04f;
                lr.endWidth = 0.028f;
                lr.sharedMaterial = m_BeamMat;
                lr.startColor = moltenGold;
                lr.endColor = crimsonDeep;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.enabled = false;

                m_PlaqueVfx[plaque] = new PlaqueVFX
                {
                    Plaque = plaque,
                    Root = root,
                    PointLight = pl,
                    Embers = embers,
                    Beam = lr,
                    Pillar = pillar
                };
            }
        }

        ParticleSystem CreateEmberSystem(Transform parent, string name, float radius, float rate, float speedMin, float speedMax, float sizeMax, float orbital)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMax * 0.45f, sizeMax);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.88f, 0.03f, 0.02f, 0.95f),
                new Color(1.0f, 0.68f, 0.16f, 0.95f));
            main.gravityModifier = -0.10f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 180;

            var emission = ps.emission;
            emission.rateOverTime = rate;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = radius;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = orbital > 0.01f;
            if (vel.enabled) vel.orbitalY = orbital;

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.18f;
            noise.frequency = 0.8f;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (particleMaterial != null) psr.sharedMaterial = particleMaterial;
            else psr.sharedMaterial = m_RingMat;
            return ps;
        }

        IEnumerator ShockwavePulse(Vector3 center, float maxRadius = 1.45f, float duration = 0.55f)
        {
            var go = new GameObject("ShockwaveRing");
            go.transform.position = center;
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = 36;
            lr.sharedMaterial = m_RingMat;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / duration);
                float ease = 1f - (1f - u) * (1f - u);
                float r = Mathf.Lerp(0.35f, maxRadius, ease);
                float w = Mathf.Lerp(0.06f, 0.004f, u);
                lr.startWidth = w;
                lr.endWidth = w;
                Color c = Color.Lerp(moltenGold, crimsonDeep, u);
                c.a = 1f - u;
                lr.startColor = c;
                lr.endColor = c;
                for (int i = 0; i < 36; i++)
                {
                    float a = i * Mathf.PI * 2f / 36f;
                    lr.SetPosition(i, new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
                }
                yield return null;
            }
            Destroy(go);
        }
    }
}
