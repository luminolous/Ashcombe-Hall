using System.Collections.Generic;
using Ashcombe.Core;
using UnityEngine;

namespace Ashcombe.AI
{
    /// <summary>
    /// A Watcher: stationary sentry statue that slowly sweeps its gaze (a spot light the player can see and
    /// avoid). Seeing the player long enough makes it scream (Rule 3, Shared Alert): every eye not shut behind a
    /// locked door hunts the player down at once, other mobs come to look. Uses the same light-dependent sight
    /// as ghosts (Rule 2), but no hearing.
    /// </summary>
    [RequireComponent(typeof(GhostPerception))]
    public class Gargoyle : MonoBehaviour
    {
        [Header("Detection")]
        [Tooltip("Seconds of seeing the player (at full sight strength) before screaming.")]
        public float screamAfter = 0.9f;
        public float cooldown = 12f;
        [Tooltip("0 = every ghost in the house answers. Otherwise only ghosts within this distance.")]
        public float alertRadius = 0f;
        [Tooltip("How long the Volac look around the Watcher after its scream before going back (owner: 8 s, 15 s with the Book).")]
        public float callSearchSeconds = 8f;

        [Header("Sweep")]
        [Tooltip("Part that turns while watching (head). Defaults to this transform.")]
        public Transform head;
        public float sweepAngle = 40f;
        public float sweepPeriod = 7f;

        [Header("Eyes")]
        public Light eyeLight;
        [Tooltip("Spot light along the gaze: lights up whoever it looks at (and so makes them visible).")]
        public Light gazeLight;
        public Color calmColor = new Color(0.4f, 0.5f, 1f);
        public Color alarmColor = new Color(1f, 0.1f, 0.05f);

        public AudioSource screamAudio;

        /// <summary>0..1 progress toward a scream.</summary>
        public float Alarm => Mathf.Clamp01(m_Seen / screamAfter);
        public bool IsScreaming => Time.time - m_LastScream < 2f;

        GhostPerception m_Perception;
        Quaternion m_BaseRotation;
        float m_Seen;
        float m_LastScream = -999f;
        float m_BaseEyeIntensity = 1f;
        GUIStyle m_Style;
        readonly List<GhostBrain> m_Buffer = new List<GhostBrain>();

        void Awake()
        {
            m_Perception = GetComponent<GhostPerception>();
            m_Perception.hearingMultiplier = 0f;
            if (head == null) head = transform;
            m_BaseRotation = head.localRotation;
            if (eyeLight != null) m_BaseEyeIntensity = eyeLight.intensity;
        }

        void Update()
        {
            if (CutsceneDirector.IsPlaying) return;

            bool cooling = Time.time - m_LastScream < cooldown;

            if (!IsScreaming)
            {
                float yaw = Mathf.Sin(Time.time / sweepPeriod * Mathf.PI * 2f) * sweepAngle;
                head.localRotation = m_BaseRotation * Quaternion.Euler(0f, yaw, 0f);
            }

            if (m_Perception.CanSeePlayer && !cooling)
                m_Seen += Time.deltaTime * Mathf.Lerp(0.5f, 1.5f, m_Perception.SightStrength);
            else
                m_Seen = Mathf.Max(0f, m_Seen - Time.deltaTime * 0.5f);

            if (m_Seen >= screamAfter) Scream(m_Perception.LastSeenPosition);

            UpdateEyes();
        }

        void Scream(Vector3 playerPosition)
        {
            m_LastScream = Time.time;
            m_Seen = 0f;
            if (screamAudio != null) screamAudio.Play();

            GameEvents.RaiseSharedAlert(this, playerPosition);

            m_Buffer.Clear();
            m_Buffer.AddRange(GhostBrain.All);
            foreach (var ghost in m_Buffer)
            {
                if (alertRadius > 0f && Vector3.Distance(ghost.transform.position, transform.position) > alertRadius) continue;
                // Free Volac come to the Watcher and look around it (owner, 2026-10-26); the locked-in eye and the
                // Effigy go where it saw the player, as before.
                if (ghost.GetComponent<KamikazeEye>() != null && !ghost.confineArea.HasValue)
                    ghost.AnswerCall(CallPoint(), callSearchSeconds);
                else
                    ghost.ReceiveAlert(playerPosition);
            }
        }

        /// <summary>Walkable ground in front of the Watcher, where the called Volac gather.</summary>
        public Vector3 CallPoint()
        {
            Vector3 ahead = transform.position + Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized * 2.5f;
            return UnityEngine.AI.NavMesh.SamplePosition(ahead, out var hit, 4f, UnityEngine.AI.NavMesh.AllAreas) ? hit.position : transform.position;
        }

        void UpdateEyes()
        {
            if (gazeLight != null)
                gazeLight.color = IsScreaming ? alarmColor : Color.Lerp(calmColor, alarmColor, Alarm);
            if (eyeLight == null) return;
            if (IsScreaming)
            {
                eyeLight.color = alarmColor;
                eyeLight.intensity = m_BaseEyeIntensity * (2f + Mathf.Sin(Time.time * 30f));
            }
            else
            {
                eyeLight.color = Color.Lerp(calmColor, alarmColor, Alarm);
                eyeLight.intensity = m_BaseEyeIntensity * (1f + Alarm);
            }
        }

        void OnGUI()
        {
            if (!GhostDebugView.ShowLabels) return;
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 sp = cam.WorldToScreenPoint(transform.position + Vector3.up * 2f);
            if (sp.z <= 0f) return;

            m_Style ??= new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleCenter, richText = true };
            string text = IsScreaming ? "<color=#ff3020><b>SCREAM!</b></color>"
                : Time.time - m_LastScream < cooldown ? "Watcher (cooldown)"
                : $"Watcher {Alarm * 100f:0}%";
            GUI.Label(new Rect(sp.x - 80, Screen.height - sp.y - 20, 160, 40), text, m_Style);
        }

        // Play mode: the live view cone (current range against the player), calm → alarm colour, like the eyes'.
        void OnDrawGizmos()
        {
            if (!Application.isPlaying) return;
            var p = GetComponent<GhostPerception>();
            if (p == null) return;
            p.DrawViewCone(Color.Lerp(calmColor, alarmColor, Alarm), p.EffectiveViewDistance > 0f ? p.EffectiveViewDistance : p.litViewDistance);
        }
    }
}
