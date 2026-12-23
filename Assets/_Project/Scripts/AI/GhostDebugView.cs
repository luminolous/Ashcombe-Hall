using UnityEngine;
using UnityEngine.InputSystem;

namespace Ashcombe.AI
{
    /// <summary>
    /// Development view of a ghost's mind: state and suspicion label over its head (Game view),
    /// view cone at current effective range, last known position and search area (Gizmos).
    /// Labels show only with the Game view's Gizmos on (Editor), never in a build.
    /// </summary>
    [RequireComponent(typeof(GhostBrain))]
    public class GhostDebugView : MonoBehaviour
    {
        public static bool ShowLabels => Ashcombe.Core.DevView.GizmosOn;

        public float labelHeight = 2.1f;

        GhostBrain m_Brain;
        GUIStyle m_Style;

        void Awake() => m_Brain = GetComponent<GhostBrain>();

        static Color StateColor(GhostStateId id) => id switch
        {
            GhostStateId.Patrol => new Color(0.4f, 1f, 0.5f),
            GhostStateId.Return => new Color(0.6f, 0.9f, 0.6f),
            GhostStateId.Suspicious => new Color(1f, 0.9f, 0.2f),
            GhostStateId.Investigate => new Color(1f, 0.7f, 0.2f),
            GhostStateId.Search => new Color(1f, 0.5f, 0.1f),
            GhostStateId.Chase => new Color(1f, 0.15f, 0.1f),
            _ => Color.magenta
        };

        static string StateGlyph(GhostStateId id) => id switch
        {
            GhostStateId.Suspicious or GhostStateId.Investigate or GhostStateId.Search => "?",
            GhostStateId.Chase or GhostStateId.Caught => "!",
            _ => ""
        };

        void OnGUI()
        {
            if (!ShowLabels || m_Brain == null) return;
            Camera cam = Camera.main;
            if (cam == null) return;

            Vector3 sp = cam.WorldToScreenPoint(transform.position + Vector3.up * labelHeight);
            if (sp.z <= 0f) return;

            m_Style ??= new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleCenter, richText = true };

            GhostStateId id = m_Brain.CurrentStateId;
            Color c = StateColor(id);
            string hex = ColorUtility.ToHtmlStringRGB(c);
            float s = m_Brain.Suspicion.Value;
            string text = $"<size=26><b><color=#{hex}>{StateGlyph(id)}</color></b></size>\n<color=#{hex}>{id}</color>  {s:0}%";

            float x = sp.x, y = Screen.height - sp.y;
            GUI.Label(new Rect(x - 80, y - 50, 160, 50), text, m_Style);

            // Suspicion bar
            var prev = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(x - 40, y + 2, 80, 6), Texture2D.whiteTexture);
            GUI.color = c;
            GUI.DrawTexture(new Rect(x - 40, y + 2, 80 * (s / SuspicionMeter.Max), 6), Texture2D.whiteTexture);
            GUI.color = prev;
        }

        void OnDrawGizmos()
        {
            if (!Application.isPlaying || m_Brain == null) return;

            var p = m_Brain.Perception;
            Color c = StateColor(m_Brain.CurrentStateId);

            // View cone at the current effective range against the player.
            Gizmos.color = c;
            float range = p.EffectiveViewDistance > 0f ? p.EffectiveViewDistance : p.litViewDistance;
            float half = Mathf.Min(180f, p.fieldOfView * 0.5f * p.alertMultiplier);
            Vector3 eye = p.EyePosition;
            Vector3 prevPoint = eye;
            const int seg = 16;
            for (int i = 0; i <= seg; i++)
            {
                float a = Mathf.Lerp(-half, half, i / (float)seg);
                Vector3 point = eye + Quaternion.Euler(0f, a, 0f) * transform.forward * range;
                if (i == 0 || i == seg) Gizmos.DrawLine(eye, point);
                if (i > 0) Gizmos.DrawLine(prevPoint, point);
                prevPoint = point;
            }

            if (p.CanSeePlayer && m_Brain.Player != null)
            {
                Gizmos.color = Color.red;
                Gizmos.DrawLine(eye, m_Brain.Player.ChestPosition);
            }

            if (m_Brain.CurrentStateId != GhostStateId.Patrol)
            {
                Gizmos.color = new Color(1f, 0.3f, 0.3f);
                Gizmos.DrawWireCube(m_Brain.LastKnownPosition + Vector3.up * 0.1f, new Vector3(0.4f, 0.2f, 0.4f));
            }

            if (m_Brain.CurrentStateId == GhostStateId.Search)
            {
                Gizmos.color = new Color(1f, 0.5f, 0.1f, 0.6f);
                DrawCircle(m_Brain.SearchCenter, m_Brain.SearchArea);
            }
        }

        static void DrawCircle(Vector3 c, float r)
        {
            const int seg = 32;
            Vector3 prev = c + new Vector3(r, 0.05f, 0f);
            for (int i = 1; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                Vector3 next = c + new Vector3(Mathf.Cos(a) * r, 0.05f, Mathf.Sin(a) * r);
                Gizmos.DrawLine(prev, next);
                prev = next;
            }
        }
    }
}
