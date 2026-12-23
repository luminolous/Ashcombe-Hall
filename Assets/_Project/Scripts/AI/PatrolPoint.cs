using UnityEngine;

namespace Ashcombe.AI
{
    /// <summary>Optional per-waypoint settings for a <see cref="PatrolRoute"/>.</summary>
    public class PatrolPoint : MonoBehaviour
    {
        [Tooltip("Seconds to wait here.")]
        public float wait = 2f;
    }
}
