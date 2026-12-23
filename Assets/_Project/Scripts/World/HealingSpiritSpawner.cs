using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;
using UnityEngine.AI;

namespace Ashcombe.World
{
    /// <summary>
    /// Keeps one <see cref="HealingSpirit"/> in the house: placed at a random walkable spot the player can reach
    /// (so never behind a locked door: the locked bedroom carves itself out of the NavMesh), not too close to the
    /// player, inside <see cref="area"/> (the main house, not the Ritual Wing). Comes back <see cref="respawnSeconds"/>
    /// after it was used.
    /// </summary>
    public class HealingSpiritSpawner : MonoBehaviour
    {
        public HealingSpirit spirit;
        [Tooltip("World box the spirit may appear in.")]
        public Bounds area;
        public float respawnSeconds = 60f;
        public float firstSpawnDelay = 2f;
        public float minPlayerDistance = 12f;
        [Tooltip("Keep this far from patrolling enemies so healing isn't a trap.")]
        public float minEnemyDistance = 6f;
        public float hoverHeight = 0f;

        Vector3[] m_Verts;
        int[] m_Tris;
        float[] m_Cumulative;

        void Start()
        {
            if (spirit == null) return;
            spirit.Spawner = this;
            spirit.gameObject.SetActive(false);
            Delayed.Run(firstSpawnDelay, Spawn);
        }

        public void Consumed() => Delayed.Run(respawnSeconds, Spawn);

        void Spawn()
        {
            if (this == null || spirit == null) return;
            if (TryPickSpot(out Vector3 spot))
            {
                spirit.transform.position = spot + Vector3.up * hoverHeight;
                var player = PlayerController.Instance;
                if (player != null)
                {
                    Vector3 face = player.transform.position - spot;
                    face.y = 0f;
                    if (face.sqrMagnitude > 0.01f) spirit.transform.rotation = Quaternion.LookRotation(face);
                }
                spirit.gameObject.SetActive(true);
            }
            else Delayed.Run(5f, Spawn); // e.g. the player is away in the Ritual Wing
        }

        bool TryPickSpot(out Vector3 spot)
        {
            spot = default;
            var player = PlayerController.Instance;
            if (player == null || !NavMesh.SamplePosition(player.transform.position, out NavMeshHit from, 3f, NavMesh.AllAreas))
                return false;
            BuildTriangleTable();
            if (m_Cumulative == null || m_Cumulative.Length == 0) return false;

            var path = new NavMeshPath();
            for (int attempt = 0; attempt < 40; attempt++)
            {
                Vector3 p = RandomPointOnNavMesh();
                if (!area.Contains(new Vector3(p.x, area.center.y, p.z))) continue;
                if (Vector3.Distance(p, player.transform.position) < minPlayerDistance) continue;
                bool nearEnemy = false;
                foreach (var e in Ashcombe.AI.GhostBrain.All)
                    if (Vector3.Distance(e.transform.position, p) < minEnemyDistance) { nearEnemy = true; break; }
                if (nearEnemy) continue;
                if (!NavMesh.CalculatePath(from.position, p, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
                    continue;
                spot = p;
                return true;
            }
            return false;
        }

        void BuildTriangleTable()
        {
            if (m_Cumulative != null) return;
            var tri = NavMesh.CalculateTriangulation();
            m_Verts = tri.vertices;
            m_Tris = tri.indices;
            m_Cumulative = new float[m_Tris.Length / 3];
            float total = 0f;
            for (int i = 0; i < m_Cumulative.Length; i++)
            {
                Vector3 a = m_Verts[m_Tris[i * 3]], b = m_Verts[m_Tris[i * 3 + 1]], c = m_Verts[m_Tris[i * 3 + 2]];
                total += Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                m_Cumulative[i] = total;
            }
        }

        Vector3 RandomPointOnNavMesh()
        {
            float r = Random.value * m_Cumulative[m_Cumulative.Length - 1];
            int i = System.Array.BinarySearch(m_Cumulative, r);
            if (i < 0) i = ~i;
            i = Mathf.Clamp(i, 0, m_Cumulative.Length - 1);
            Vector3 a = m_Verts[m_Tris[i * 3]], b = m_Verts[m_Tris[i * 3 + 1]], c = m_Verts[m_Tris[i * 3 + 2]];
            float u = Random.value, v = Random.value;
            if (u + v > 1f) { u = 1f - u; v = 1f - v; }
            return a + (b - a) * u + (c - a) * v;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.3f, 1f, 0.5f, 0.5f);
            Gizmos.DrawWireCube(area.center, area.size);
        }
    }
}
