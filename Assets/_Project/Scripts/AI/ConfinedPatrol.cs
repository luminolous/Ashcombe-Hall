using Ashcombe.World;
using UnityEngine;

namespace Ashcombe.AI
{
    /// <summary>
    /// Keeps a ghost inside its rooms (Eleanor: the locked bedroom and its bath) until <see cref="gate"/> is unlocked,
    /// then switches it to <see cref="openRoute"/> and lets it roam. While confined it walks <see cref="GhostBrain.route"/>
    /// and every move target is clamped into <see cref="area"/>; the locked door also carves itself out of the NavMesh.
    /// </summary>
    [RequireComponent(typeof(GhostBrain))]
    public class ConfinedPatrol : MonoBehaviour
    {
        public Door gate;
        [Tooltip("Route used once the gate is open. The brain's own route is the confined one.")]
        public PatrolRoute openRoute;
        [Tooltip("World box the ghost may not leave while the gate is locked.")]
        public Bounds area;

        GhostBrain m_Brain;

        void Awake() => m_Brain = GetComponent<GhostBrain>();

        void OnEnable()
        {
            if (gate == null || !gate.locked || !gate.gameObject.activeInHierarchy)
            {
                Release();
                return;
            }
            m_Brain.confineArea = area;
            gate.OnUnlocked += OnGateUnlocked;
        }

        void OnDisable()
        {
            if (gate != null) gate.OnUnlocked -= OnGateUnlocked;
        }

        void OnGateUnlocked(Door door) => Release();

        void Release()
        {
            m_Brain.confineArea = null;
            if (openRoute != null && m_Brain.route != openRoute)
            {
                m_Brain.route = openRoute;
                m_Brain.PatrolIndex = 0;
                if (m_Brain.CurrentStateId == GhostStateId.Patrol) m_Brain.ChangeState(GhostStateId.Return);
            }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.6f, 0.3f, 1f, 0.6f);
            Gizmos.DrawWireCube(area.center, area.size);
        }
    }
}
