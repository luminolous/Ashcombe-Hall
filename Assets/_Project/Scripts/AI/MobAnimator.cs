using UnityEngine;
using UnityEngine.AI;

namespace Ashcombe.AI
{
    /// <summary>
    /// Drives a humanoid mob's Animator from its NavMeshAgent: float "Speed" (m/s, unscaled by character size)
    /// and trigger "Attack" when it catches the player. Used by the Effigy (zombie).
    /// </summary>
    [RequireComponent(typeof(GhostBrain))]
    public class MobAnimator : MonoBehaviour
    {
        static readonly int k_Speed = Animator.StringToHash("Speed");
        static readonly int k_Attack = Animator.StringToHash("Attack");
        static readonly int k_Rage = Animator.StringToHash("Rage");

        [Tooltip("Divides agent speed before it reaches the Animator, so the blend tree thresholds stay in human units.")]
        public float speedScale = Core.CharacterScale.Value;
        public float damping = 0.15f;

        Animator m_Animator;
        NavMeshAgent m_Agent;
        GhostBrain m_Brain;

        void Awake()
        {
            m_Animator = GetComponentInChildren<Animator>();
            m_Agent = GetComponent<NavMeshAgent>();
            m_Brain = GetComponent<GhostBrain>();
            if (m_Animator != null) m_Animator.applyRootMotion = false;
        }

        void OnEnable() => m_Brain.OnStateChanged += OnStateChanged;
        void OnDisable() => m_Brain.OnStateChanged -= OnStateChanged;

        void Update()
        {
            if (m_Animator == null || m_Agent == null) return;
            float speed = m_Agent.velocity.magnitude / Mathf.Max(0.01f, speedScale);
            m_Animator.SetFloat(k_Speed, speed, damping, Time.deltaTime);
        }

        /// <summary>The roar as it wakes (the controller's Rage state, if it has one).</summary>
        public void Roar()
        {
            if (m_Animator == null) m_Animator = GetComponentInChildren<Animator>();
            if (m_Animator == null || m_Animator.runtimeAnimatorController == null) return;
            foreach (var p in m_Animator.parameters)
                if (p.nameHash == k_Rage) { m_Animator.SetTrigger(k_Rage); return; }
        }

        void OnStateChanged(GhostStateId from, GhostStateId to)
        {
            if (to == GhostStateId.Caught && m_Animator != null) m_Animator.SetTrigger(k_Attack);
        }
    }
}
