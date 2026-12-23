using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// A kind ghost lingering somewhere in the house. Walking up to it restores <see cref="healFraction"/> of the
    /// player's health; it then fades and its <see cref="HealingSpiritSpawner"/> brings it back elsewhere later.
    /// At full health it stays and says so (owner, 2026-10-26). It is what is left of Eleanor: the first touch says so.
    /// </summary>
    public class HealingSpirit : MonoBehaviour
    {
        [Range(0f, 1f)] public float healFraction = 0.5f;
        public float healRadius = 2.2f;
        public AudioSource healAudio;
        [TextArea] public string firstHealLine = "A cold hand on your shoulder. For a moment, it feels like hers.";
        [TextArea] public string fullHealthLine = "You are unhurt. Eleanor lingers, waiting until you need her.";

        public HealingSpiritSpawner Spawner { get; set; }

        bool m_Near;

        void OnEnable() => m_Near = false;

        void Update()
        {
            var player = PlayerController.Instance;
            if (player == null || player.IsHidden) return;
            Vector3 d = player.transform.position - transform.position;
            d.y = 0f;
            if (d.magnitude > healRadius)
            {
                m_Near = false;
                return;
            }
            bool arrived = !m_Near; // the notes below once per approach, not every frame while standing by her
            m_Near = true;

            // The objective "Find Eleanor." is met by touching her, hurt or not (owner, 2026-10-26); the first touch of
            // the game says who she is (kept by checkpoints, so not again after a retry).
            bool first = !GameState.Instance.IsCollected(StoryText.FoundEleanorId);
            if (first) GameState.Instance.Collect(StoryText.FoundEleanorId);
            string intro = first ? firstHealLine : null;

            var health = PlayerHealth.Of(player.gameObject);
            if (health.IsDead) return;
            if (health.Normalized >= 1f)
            {
                // Unhurt: she stays where she is and says so (with who she is on the first touch, in one toast).
                if (arrived) Say(string.IsNullOrEmpty(intro) ? fullHealthLine : intro + "\n" + fullHealthLine);
                return;
            }
            if (health.HealFraction(healFraction, this) <= 0f) return;
            Say(intro);

            if (healAudio != null && healAudio.clip != null)
                AudioSource.PlayClipAtPoint(healAudio.clip, transform.position, healAudio.volume);
            var glow = GetComponentInChildren<Light>();
            if (glow != null)
            {
                var flash = Instantiate(glow.gameObject, glow.transform.position, Quaternion.identity);
                flash.GetComponent<Light>().intensity *= 3f;
                flash.AddComponent<FadeAndDestroy>().duration = 0.8f;
            }

            gameObject.SetActive(false);
            if (Spawner != null) Spawner.Consumed();
        }

        static void Say(string line)
        {
            if (!string.IsNullOrEmpty(line)) GameState.ShowToast(line);
        }

    }
}
