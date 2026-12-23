using Ashcombe.Core;
using Ashcombe.Player;
using Ashcombe.World;
using TMPro;
using UnityEngine;

namespace Ashcombe.Puzzles
{
    /// <summary>
    /// Bedroom candle cipher: the Ritual Wing code shows on the mirror only while every candle in the house burns
    /// (owner, 2026-10-20): the three on the mantel under the mirror plus all the house candles (not the Ritual
    /// Wing). The house starts dark; each candle lit makes the player easier to see (Rule 2). Servants snuff only
    /// the three mirror candles (Rule 4). Looking at the mirror too early tells how many still burn; reading the
    /// code writes it into the journal.
    /// </summary>
    public class CandleCipher : MonoBehaviour
    {
        [Tooltip("The three mirror candles (servants snuff these).")]
        public CandleLight[] candles;
        [Tooltip("Every other CandleLight in the scene counts too, except those under roots with this prefix.")]
        public bool includeHouseCandles = true;
        public string excludeRootPrefix = "Ritual Wing";
        public float faintHintInterval = 8f;
        [Tooltip("Text on the mirror, hidden until every candle is lit.")]
        public TMP_Text code;
        [Tooltip("Mirror surface the player must look at to read the code.")]
        public Transform mirror;
        public float readDistance = 7f;
        public float fadeSpeed = 1.5f;

        public bool CodeVisible => AllLit;

        /// <summary>Every candle the code needs (mirror + house).</summary>
        public System.Collections.Generic.List<CandleLight> Required { get; } = new System.Collections.Generic.List<CandleLight>();
        public int LitCount { get; private set; }

        bool AllLit => Required.Count > 0 && LitCount == Required.Count;

        float m_Alpha;
        float m_NextHint;

        void Awake()
        {
            if (candles != null)
                foreach (var c in candles)
                    if (c != null) Required.Add(c);
            if (!includeHouseCandles) return;
            foreach (var c in FindObjectsByType<CandleLight>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (Required.Contains(c) || c.transform.root.name.StartsWith(excludeRootPrefix)) continue;
                c.watched = false;     // the house candles are the player's to light; nobody snuffs them
                c.startsLit = false;   // the house starts dark
                c.RestoreLit(false);
                Required.Add(c);
            }
        }

        void Start()
        {
            if (code != null)
            {
                code.text = GameState.Instance.RitualCode;
                code.alpha = 0f;
            }
        }

        void Update()
        {
            if (code == null) return;
            code.text = GameState.Instance.RitualCode; // a checkpoint restore may bring the saved code back
            int lit = 0;
            foreach (var c in Required)
                if (c != null && c.IsLit) lit++;
            LitCount = lit;
            m_Alpha = Mathf.MoveTowards(m_Alpha, AllLit ? 1f : 0f, fadeSpeed * Time.deltaTime);
            code.alpha = m_Alpha;

            if (!AllLit && Time.time >= m_NextHint && PlayerReads())
            {
                m_NextHint = Time.time + faintHintInterval;
                GameState.ShowToast($"Something is written on the mirror, too faint to read. {LitCount} / {Required.Count} candles burn in the house.");
            }

            if (m_Alpha > 0.8f && !GameState.Instance.MirrorCodeSeen && PlayerReads())
            {
                GameState.Instance.Collect(GameState.MirrorCodeId);
                GameState.ShowToast($"Numbers in the mirror: {GameState.Instance.RitualCode}. You note them in your journal.");
            }
        }

        bool PlayerReads()
        {
            var player = PlayerController.Instance;
            if (player == null || player.IsHidden) return false;
            Vector3 target = mirror != null ? mirror.position : code.transform.position;
            Vector3 eye = player.EyePosition;
            Vector3 to = target - eye;
            if (to.magnitude > readDistance || Vector3.Dot(player.LookDirection, to.normalized) < 0.85f) return false;
            // Nothing solid in between (the mirror itself sits on the wall, so stop just short of it).
            return !Physics.Raycast(eye, to.normalized, to.magnitude - 0.15f, GameLayers.SightBlockerMask & ~GameLayers.InteractableMask,
                QueryTriggerInteraction.Ignore);
        }
    }
}
