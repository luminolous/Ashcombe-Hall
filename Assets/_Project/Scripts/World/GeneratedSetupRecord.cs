using System.Collections.Generic;
using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// Bookkeeping left by the editor's Setup Main Scene tool so a re-run can undo its own edits to
    /// hand-made objects (deactivated originals, light shadow changes) before regenerating.
    /// Does nothing at runtime.
    /// </summary>
    [AddComponentMenu("")]
    public class GeneratedSetupRecord : MonoBehaviour
    {
        public List<GameObject> deactivated = new List<GameObject>();
        public List<Light> lights = new List<Light>();
        public List<LightShadows> originalShadows = new List<LightShadows>();

        /// <summary>Player created by the tool; removed on re-run only if still at its spawn (not moved by hand).</summary>
        public GameObject createdPlayer;
        public Vector3 playerSpawn;
    }
}
