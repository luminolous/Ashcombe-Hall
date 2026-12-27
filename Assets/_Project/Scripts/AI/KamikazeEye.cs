using System.Collections;
using Ashcombe.Core;
using Ashcombe.Player;
using Ashcombe.World;
using UnityEngine;

namespace Ashcombe.AI
{
    /// <summary>
    /// Floating eye: a <see cref="GhostBrain"/> that stalks like the others (patrol → suspicion → chase, opens hiding
    /// spots) but instead of catching it swells and bursts next to the player, taking <see cref="damageFraction"/> of
    /// their health. The burst is loud (other enemies come to look). It reforms on its route after
    /// <see cref="respawnSeconds"/>, away from the player.
    /// </summary>
    [RequireComponent(typeof(GhostBrain))]
    public class KamikazeEye : MonoBehaviour
    {
        [Range(0f, 1f)] public float damageFraction = 0.3f;
        [Tooltip("Player within this distance when it bursts takes the damage.")]
        public float blastRadius = 3.2f;
        [Tooltip("Swell before the burst (the player sees it coming).")]
        public float windUp = 0.35f;
        public float burstNoiseRadius = 12f;
        public float respawnSeconds = 40f;
        [Tooltip("Respawn on the route point farthest from the player when the first one is closer than this.")]
        public float minRespawnDistance = 12f;
        public Color flashColor = new Color(0.75f, 0.35f, 1f);
        [Tooltip("Visual root that swells (defaults to the first child).")]
        public Transform model;
        public AudioSource burstAudio;

        public bool IsDead { get; private set; }

        [Header("Flashlight (owner, 2026-10-26)")]
        [Tooltip("Suspicion per second while the beam is on it and it faces the light (curious, not a sighting).")]
        public float lightCuriosityGain = 55f;
        [Tooltip("It only notices a beam it is facing: angle between its front and the light, degrees.")]
        public float lightFacingAngle = 70f;
        float m_NextLightCheck;

        GhostBrain m_Brain;
        Vector3 m_Home;
        float m_HomeYaw;
        Vector3 m_ModelScale;

        void Awake()
        {
            m_Brain = GetComponent<GhostBrain>();
            m_Brain.wardrobesNeedSight = true; // a Volac opens wardrobes only when it saw the player vanish
            if (model == null && transform.childCount > 0) model = transform.GetChild(0);
            if (model != null) m_ModelScale = model.localScale;
            m_Home = transform.position;
            m_HomeYaw = transform.eulerAngles.y;
        }

        void Update() => CheckLight();

        /// <summary>
        /// A flashlight shining on its pupil makes it curious: it comes to the light (an investigate, not a sighting,
        /// so no wardrobes). Only if its front faces the beam's source, never from behind.
        /// </summary>
        void CheckLight()
        {
            if (IsDead || Time.time < m_NextLightCheck) return;
            const float interval = 0.2f;
            m_NextLightCheck = Time.time + interval;
            var light = PlayerFlashlight.Instance;
            if (light == null || !light.IsOn || light.Beam == null) return;
            var state = m_Brain.CurrentStateId;
            if (state == GhostStateId.Chase || state == GhostStateId.Caught) return;

            Vector3 eye = m_Brain.Perception.EyePosition;
            Vector3 origin = light.BeamOrigin;
            Vector3 toEye = eye - origin;
            if (toEye.magnitude > light.Beam.range) return;
            if (Vector3.Angle(light.BeamForward, toEye) > light.Beam.spotAngle * 0.5f) return;
            Vector3 front = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            Vector3 toLight = Vector3.ProjectOnPlane(origin - eye, Vector3.up);
            if (Vector3.Angle(front, toLight) > lightFacingAngle) return;
            int mask = GameLayers.SightBlockerMask & ~GameLayers.EnemyMask & ~GameLayers.PlayerMask;
            if (Physics.Linecast(origin, eye, mask, QueryTriggerInteraction.Ignore)) return;

            var player = PlayerController.Instance;
            Vector3 source = player != null ? player.transform.position : origin;
            m_Brain.Suspicion.AddExternal(lightCuriosityGain * interval, 90f, source, playerTrace: false);
            NoticedLightAt = Time.time;
        }

        /// <summary>Last time the beam caught its eye (tests, debug).</summary>
        public float NoticedLightAt { get; private set; } = -999f;

        /// <summary>Called by the brain's Caught state.</summary>
        public void Detonate()
        {
            if (IsDead) return;
            IsDead = true;
            StartCoroutine(Burst());
        }

        IEnumerator Burst()
        {
            var player = PlayerController.Instance;
            bool fromWardrobe = player != null && player.IsHidden && player.CurrentHideSpot is HidingSpot;

            if (fromWardrobe)
            {
                var spot = (HidingSpot)player.CurrentHideSpot;
                // Position the Volac right outside the wardrobe opening facing inward so it looms as the doors fly open.
                Pose exit = spot.ExitPose;
                Vector3 loomPos = exit.position + (exit.rotation * Vector3.forward) * 0.25f;
                if (m_Brain.Agent != null && m_Brain.Agent.isOnNavMesh) m_Brain.Agent.Warp(loomPos);
                else transform.position = loomPos;
                Vector3 toWardrobe = spot.InsidePosition - transform.position;
                toWardrobe.y = 0f;
                if (toWardrobe.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(toWardrobe.normalized);

                bool landed = false;
                player.PlayWardrobeThrowOut(spot, transform, windUp + 0.24f, () => landed = true);
                while (!landed)
                {
                    if (player != null) m_Brain.FaceTowards(player.transform.position);
                    yield return null;
                }
            }

            for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, windUp))
            {
                if (fromWardrobe && player != null) m_Brain.FaceTowards(player.transform.position);
                if (model != null) model.localScale = m_ModelScale * (1f + 0.6f * t * t);
                yield return null;
            }

            Vector3 at = transform.position + Vector3.up * m_Brain.Perception.eyeHeight * 0.8f;
            float hitRadius = fromWardrobe ? Mathf.Max(blastRadius, 4.2f) : blastRadius;
            if (player != null && Vector3.Distance(player.transform.position, transform.position) <= hitRadius)
                PlayerHealth.Of(player.gameObject).DamageFraction(damageFraction, this, "The eye burst in your face.");

            NoiseSystem.Emit(at, burstNoiseRadius, NoiseType.Impact, gameObject, playerTrace: false);
            // The Effigy comes to every burst, wherever it is in the house (owner, 2026-10-26).
            var awakener = FindAnyObjectByType<EffigyAwakener>();
            if (awakener != null && awakener.IsAwake && awakener.effigy != null && awakener.effigy.isActiveAndEnabled)
                awakener.effigy.ReceiveAlert(transform.position);
            Flash(at);
            if (burstAudio != null && burstAudio.clip != null) AudioSource.PlayClipAtPoint(burstAudio.clip, at, burstAudio.volume);

            if (model != null) model.localScale = m_ModelScale;
            Delayed.Run(respawnSeconds, Respawn); // the eye itself is switched off meanwhile
            gameObject.SetActive(false);
        }

        void Flash(Vector3 at)
        {
            var go = new GameObject("Eye Burst");
            go.transform.position = at;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = flashColor;
            light.range = 7f;
            light.intensity = 8f;
            light.shadows = LightShadows.None;
            go.AddComponent<FadeAndDestroy>().duration = 0.6f;
        }

        void Respawn()
        {
            if (this == null) return; // scene unloaded
            if (GameState.Instance.BookUnmade) return; // the house is falling: the servants are gone
            gameObject.SetActive(true); // ConfinedPatrol picks the right route on enable
            IsDead = false;

            Vector3 spot = m_Home;
            float yaw = m_HomeYaw;
            var route = m_Brain.route;
            var player = PlayerController.Instance;
            if (route != null && route.Count > 0)
            {
                int best = 0;
                if (player != null && Vector3.Distance(route.GetPosition(0), player.transform.position) < minRespawnDistance)
                {
                    float far = -1f;
                    for (int i = 0; i < route.Count; i++)
                    {
                        float d = Vector3.Distance(route.GetPosition(i), player.transform.position);
                        if (d > far) { far = d; best = i; }
                    }
                }
                spot = route.GetPosition(best);
                Vector3 next = route.GetPosition((best + 1) % route.Count) - spot;
                next.y = 0f;
                if (next.sqrMagnitude > 0.01f) yaw = Quaternion.LookRotation(next).eulerAngles.y;
            }
            m_Brain.Respawn(spot, yaw);
        }
    }
}
