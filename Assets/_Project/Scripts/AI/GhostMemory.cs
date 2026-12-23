using System;
using System.Collections.Generic;
using Ashcombe.Core;
using Ashcombe.World;
using UnityEngine;

namespace Ashcombe.AI
{
    /// <summary>
    /// Rule 4: "The Bound remember the house as it should be." Scans for disturbed
    /// <see cref="MemoryObject"/>s in view; each newly noticed change raises suspicion with the
    /// object as stimulus, so the ghost investigates it, then puts it back.
    /// </summary>
    [DefaultExecutionOrder(5)]
    [RequireComponent(typeof(GhostBrain))]
    public class GhostMemory : MonoBehaviour
    {
        [Tooltip("Max distance at which a changed door/candle is noticed.")]
        public float noticeDistance = 13.5f;
        [Tooltip("Suspicion added when a change is noticed (capped like noise: investigate, never chase).")]
        public float suspicionGain = 40f;
        public float suspicionCap = 90f;
        public float scanInterval = 0.25f;

        [Header("Restoring")]
        public float restoreDistance = 2.7f;
        public float restoreTime = 1.2f;

        /// <summary>The changed object this ghost intends to put back, if any.</summary>
        public MemoryObject Target { get; private set; }

        public event Action<MemoryObject> OnNoticed;
        public event Action<MemoryObject> OnRestored;

        GhostBrain m_Brain;
        readonly Dictionary<MemoryObject, int> m_Acknowledged = new Dictionary<MemoryObject, int>();
        float m_NextScan;
        float m_RestoreProgress;

        void Awake() => m_Brain = GetComponent<GhostBrain>();

        void Update()
        {
            if (m_Brain.CurrentStateId == GhostStateId.Caught) return;

            if (Time.time >= m_NextScan)
            {
                m_NextScan = Time.time + scanInterval;
                Scan();
            }

            UpdateRestore();
        }

        void Scan()
        {
            foreach (var mo in MemoryObject.All)
            {
                if (!mo.IsDisturbed) continue;
                if (m_Acknowledged.TryGetValue(mo, out int seen) && seen == mo.ChangeVersion) continue;
                if (!CanSee(mo)) continue;

                m_Acknowledged[mo] = mo.ChangeVersion;
                Target = mo;
                m_RestoreProgress = 0f;
                m_Brain.Suspicion.AddExternal(suspicionGain, suspicionCap, mo.NoticePoint);
                OnNoticed?.Invoke(mo);
            }
        }

        bool CanSee(MemoryObject mo)
        {
            var p = m_Brain.Perception;
            Vector3 eye = p.EyePosition;
            Vector3 point = mo.NoticePoint;
            Vector3 to = point - eye;
            if (to.magnitude > noticeDistance * p.alertMultiplier) return false;

            Vector3 flat = new Vector3(to.x, 0f, to.z);
            float halfFov = Mathf.Min(180f, p.fieldOfView * 0.5f * p.alertMultiplier);
            if (Vector3.Angle(transform.forward, flat) > halfFov) return false;

            // The object itself may be what the ray hits (a door panel); that still counts as seen.
            if (Physics.Linecast(eye, point, out RaycastHit hit, GameLayers.SightBlockerMask, QueryTriggerInteraction.Ignore))
                return mo.Owns(hit.collider);
            return true;
        }

        void UpdateRestore()
        {
            if (Target == null) return;
            if (!Target.IsDisturbed)
            {
                Target = null;
                return;
            }

            // Only fix things while checking things out, not mid-chase.
            var state = m_Brain.CurrentStateId;
            if (state != GhostStateId.Investigate && state != GhostStateId.Search && state != GhostStateId.Return) return;

            Vector3 d = Target.NoticePoint - transform.position;
            d.y = 0f;
            if (d.magnitude > restoreDistance)
            {
                m_RestoreProgress = 0f;
                return;
            }

            m_RestoreProgress += Time.deltaTime;
            if (m_RestoreProgress < restoreTime) return;

            Target.Restore();
            OnRestored?.Invoke(Target);
            Target = null;
        }
    }
}
