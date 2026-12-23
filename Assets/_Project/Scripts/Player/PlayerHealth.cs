using System;
using UnityEngine;

namespace Ashcombe.Player
{
    /// <summary>
    /// Player hit points. Eyes deal a share of <see cref="maxHealth"/> when they burst, the healing spirit restores a
    /// share, the Effigy and a ghost's catch kill outright. Reaching 0 raises <see cref="Died"/> once.
    /// </summary>
    public class PlayerHealth : MonoBehaviour
    {
        public float maxHealth = 100f;

        public float Current { get; private set; }
        public float Normalized => maxHealth > 0f ? Current / maxHealth : 0f;
        public bool IsDead { get; private set; }

        /// <summary>Amount changed (negative = damage) and its source (may be null).</summary>
        public event Action<float, Component> Changed;
        /// <summary>Killer (may be null) and the line shown on the game over screen.</summary>
        public event Action<Component, string> Died;

        void Awake() => Current = maxHealth;

        /// <summary>Damage as a fraction of max health (0.3 = 30%).</summary>
        public void DamageFraction(float fraction, Component source, string deathMessage = "You died.") =>
            Damage(fraction * maxHealth, source, deathMessage);

        public void Damage(float amount, Component source, string deathMessage = "You died.")
        {
            if (IsDead || amount <= 0f) return;
            float before = Current;
            Current = Mathf.Max(0f, Current - amount);
            Changed?.Invoke(Current - before, source);
            if (Current <= 0f) Die(source, deathMessage);
        }

        /// <summary>Heal as a fraction of max health; never above max. Returns the amount restored.</summary>
        public float HealFraction(float fraction, Component source)
        {
            if (IsDead || Current >= maxHealth) return 0f;
            float before = Current;
            Current = Mathf.Min(maxHealth, Current + fraction * maxHealth);
            Changed?.Invoke(Current - before, source);
            return Current - before;
        }

        public void Kill(Component source, string deathMessage)
        {
            if (IsDead) return;
            float before = Current;
            Current = 0f;
            Changed?.Invoke(-before, source);
            Die(source, deathMessage);
        }

        void Die(Component source, string message)
        {
            IsDead = true;
            Died?.Invoke(source, message);
        }

        public static PlayerHealth Of(GameObject player)
        {
            var h = player.GetComponent<PlayerHealth>();
            return h != null ? h : player.AddComponent<PlayerHealth>();
        }
    }
}
