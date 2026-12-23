using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// A posed figure that never moves: lets its Animator evaluate one frame (so it holds the idle pose instead of a
    /// T-pose), then freezes it. One of these may later "wake" through <see cref="EffigyAwakener"/>.
    /// </summary>
    public class FrozenStatue : MonoBehaviour
    {
        [Tooltip("Normalized time of the pose to hold (0 = first frame of the default state).")]
        [Range(0f, 1f)] public float poseTime = 0.35f;

        void Start()
        {
            foreach (var animator in GetComponentsInChildren<Animator>())
            {
                animator.applyRootMotion = false;
                var state = animator.GetCurrentAnimatorStateInfo(0);
                animator.Play(state.fullPathHash, 0, poseTime);
                animator.Update(0f);
                animator.speed = 0f;
            }
        }
    }
}
