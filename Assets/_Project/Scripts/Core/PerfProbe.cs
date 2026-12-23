using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ashcombe.Core
{
    /// <summary>
    /// Diagnostics for a built game, off unless asked for on the command line:
    /// <c>-ashcombe-perf</c> logs frame rate every 5 s, <c>-ashcombe-game</c> skips the menu straight into the
    /// house, <c>-ashcombe-quit N</c> closes after N seconds, <c>-ashcombe-ai</c> logs whether every enemy is on the
    /// NavMesh and how far it walked after 12 s (a build loads objects in another order than the Editor). Example:
    /// <c>"Ashcombe Hall - Midnight Adieu.exe" -ashcombe-perf -ashcombe-game -ashcombe-quit 40 -logFile perf.log</c>
    /// </summary>
    public class PerfProbe : MonoBehaviour
    {
        float m_Window, m_Worst;
        int m_Frames;
        float m_QuitAt = -1f;
        bool m_CheckAi;
        float m_AiStart = -1f;
        readonly System.Collections.Generic.Dictionary<Ashcombe.AI.GhostBrain, Vector3> m_Start =
            new System.Collections.Generic.Dictionary<Ashcombe.AI.GhostBrain, Vector3>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = System.Environment.GetCommandLineArgs();
            bool perf = args.Contains("-ashcombe-perf"), game = args.Contains("-ashcombe-game"), ai = args.Contains("-ashcombe-ai");
            int q = System.Array.IndexOf(args, "-ashcombe-quit");
            if (!perf && !game && !ai && q < 0) return;
            Application.runInBackground = true; // a diagnostic run must not pause when its window loses focus
            var probe = new GameObject("Perf Probe").AddComponent<PerfProbe>();
            DontDestroyOnLoad(probe.gameObject);
            probe.enabled = perf || ai || q >= 0;
            probe.m_CheckAi = ai;
            if (q >= 0 && q + 1 < args.Length && float.TryParse(args[q + 1], out float secs)) probe.m_QuitAt = secs;
            if (game && SceneManager.GetActiveScene().name != SceneFlow.GameScene) SceneManager.LoadScene(SceneFlow.GameScene);
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            m_Window += dt;
            m_Frames++;
            m_Worst = Mathf.Max(m_Worst, dt);
            if (m_Window >= 5f && System.Environment.GetCommandLineArgs().Contains("-ashcombe-perf"))
            {
                Debug.Log($"[Perf] {SceneManager.GetActiveScene().name}: avg {m_Frames / m_Window:0} fps, worst frame {m_Worst * 1000f:0} ms, " +
                          $"{Screen.width}x{Screen.height}, {QualitySettings.names[QualitySettings.GetQualityLevel()]}");
                m_Window = 0f;
                m_Frames = 0;
                m_Worst = 0f;
            }
            if (m_CheckAi) CheckAi();
            if (m_QuitAt > 0f && Time.realtimeSinceStartup >= m_QuitAt) Application.Quit();
        }

        void CheckAi()
        {
            if (SceneManager.GetActiveScene().name != SceneFlow.GameScene) return;
            if (m_AiStart < 0f)
            {
                m_AiStart = Time.time;
                foreach (var b in FindObjectsByType<Ashcombe.AI.GhostBrain>(FindObjectsSortMode.None)) m_Start[b] = b.transform.position;
                return;
            }
            if (Time.time - m_AiStart < 12f) return;
            foreach (var kv in m_Start)
            {
                var b = kv.Key;
                if (b == null) continue;
                Debug.Log($"[AI] {b.name}: onNavMesh={b.Agent.isOnNavMesh} state={b.CurrentStateId} walked={Vector3.Distance(kv.Value, b.transform.position):0.0} m");
            }
            m_CheckAi = false;
        }
    }
}
