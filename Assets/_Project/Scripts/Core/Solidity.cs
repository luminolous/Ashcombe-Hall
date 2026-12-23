using UnityEngine;

namespace Ashcombe.Core
{
    /// <summary>Is a wall piece really solid? (Shared by the setup tool, the audit and the tests.)</summary>
    public static class Solidity
    {
        /// <summary>
        /// Points along the piece's long axis, at knee and head height, must each be inside a solid collider.
        /// "Some collider nearby" is not enough: a neighbour's collider made posts by doorways look covered.
        /// </summary>
        /// <summary>The piece has its own collider, or colliders really cover it.</summary>
        public static bool IsSolid(Renderer r)
        {
            var own = r.GetComponent<Collider>();
            if (own != null && own.enabled && !own.isTrigger) return true;
            return IsCovered(r.bounds);
        }

        public static bool IsCovered(Bounds b)
        {
            bool alongX = b.size.x >= b.size.z;
            foreach (float h in new[] { 1.0f, 2.6f })
            {
                float y = Mathf.Min(b.min.y + h, b.max.y - 0.1f);
                for (int i = 0; i < 5; i++)
                {
                    float t = (i + 0.5f) / 5f;
                    var p = new Vector3(alongX ? Mathf.Lerp(b.min.x, b.max.x, t) : b.center.x, y,
                                        alongX ? b.center.z : Mathf.Lerp(b.min.z, b.max.z, t));
                    if (!Physics.CheckSphere(p, 0.05f, GameLayers.SolidMask, QueryTriggerInteraction.Ignore)) return false;
                }
            }
            return true;
        }
    }
}
