using UnityEngine;

namespace Ashcombe.AI
{
    // Visuals follow the existing AI. Only Gargoyle controls the sweep and field of view.
    [RequireComponent(typeof(Animator))]
    public sealed class CreatureAnimator : MonoBehaviour
    {
        Animator animator;
        KamikazeEye eye;
        GhostBrain brain;
        Gargoyle watcher;
        string playing;

        void Awake()
        {
            animator = GetComponent<Animator>();
            eye = GetComponentInParent<KamikazeEye>();
            brain = GetComponentInParent<GhostBrain>();
            watcher = GetComponentInParent<Gargoyle>();
        }

        void OnEnable() => playing = null;

        void Update()
        {
            string next = "Idle";
            if (watcher)
                next = watcher.IsScreaming ? "Scream" : watcher.Alarm > 0 ? "Alert" : "Idle";
            else if (eye && brain)
                next = eye.IsDead ? "Attack" : brain.CurrentStateId == GhostStateId.Chase ? "Chase" : "Idle";

            if (next == playing) return;
            animator.speed = next == "Attack" ? (20f / 24f) / Mathf.Max(.05f, eye.windUp) : 1f;
            animator.CrossFadeInFixedTime("Base Layer." + next, .075f, 0, 0f);
            playing = next;
        }
    }
}
