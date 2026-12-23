using System.Collections.Generic;
using UnityEngine;

namespace Ashcombe.AI
{
    /// <summary>
    /// Ordered patrol waypoints. Uses its child transforms unless <see cref="points"/> is filled.
    /// Each waypoint can have a <see cref="PatrolPoint"/> to override the wait time.
    /// </summary>
    public class PatrolRoute : MonoBehaviour
    {
        public enum Mode
        {
            Loop,
            PingPong
        }

        public Mode mode = Mode.Loop;
        [Tooltip("Default seconds to wait (and look around) at each waypoint.")]
        public float defaultWait = 2f;
        public List<Transform> points = new List<Transform>();

        public int Count => Points.Count;

        List<Transform> Points
        {
            get
            {
                if (points.Count > 0) return points;
                points.Clear();
                foreach (Transform child in transform) points.Add(child);
                return points;
            }
        }

        public Vector3 GetPosition(int index) => Points[index].position;

        public float GetWait(int index)
        {
            var p = Points[index].GetComponent<PatrolPoint>();
            return p != null ? p.wait : defaultWait;
        }

        /// <summary>Advance index along the route. <paramref name="direction"/> is flipped at ends in PingPong.</summary>
        public int Next(int index, ref int direction)
        {
            if (Count <= 1) return 0;
            if (mode == Mode.Loop) return (index + 1) % Count;

            int next = index + direction;
            if (next < 0 || next >= Count)
            {
                direction = -direction;
                next = index + direction;
            }
            return next;
        }

        public int NearestIndex(Vector3 position)
        {
            int best = 0;
            float bestDist = float.MaxValue;
            for (int i = 0; i < Count; i++)
            {
                float d = (GetPosition(i) - position).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    best = i;
                }
            }
            return best;
        }

        void OnDrawGizmos()
        {
            var list = points.Count > 0 ? points : null;
            int count = list != null ? list.Count : transform.childCount;
            if (count == 0) return;

            Gizmos.color = new Color(0.3f, 1f, 0.5f);
            for (int i = 0; i < count; i++)
            {
                Vector3 a = list != null ? list[i].position : transform.GetChild(i).position;
                Gizmos.DrawWireSphere(a, 0.2f);

                bool last = i == count - 1;
                if (last && mode == Mode.PingPong) break;
                Vector3 b = list != null ? list[(i + 1) % count].position : transform.GetChild((i + 1) % count).position;
                Gizmos.DrawLine(a, b);
            }
        }
    }
}
