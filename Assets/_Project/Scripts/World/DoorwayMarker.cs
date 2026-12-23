using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// Design marker for a locked door. Setup Main Scene builds a working door here every run (so it survives map
    /// edits): centre on the floor of the opening, forward across it, sized to <see cref="width"/> x <see cref="height"/>.
    /// The matching key is placed in <see cref="keyRoom"/>.
    /// </summary>
    public class DoorwayMarker : MonoBehaviour
    {
        public float width = 2f;
        public float height = 3f;
        public string keyId = "BedroomKey";
        public string keyName = "bedroom key";
        [Tooltip("Root room object the key is placed in (placeholder until the music box puzzle hands it out).")]
        public string keyRoom = "Room_Kitchen";
        public bool vanishOnUnlock = true;
        [Tooltip("Root room the door locks away; the door's front (handle side) faces away from it.")]
        public string insideRoom = "Room_Bedroom";

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.8f);
            Gizmos.matrix = Matrix4x4.TRS(transform.position + Vector3.up * height / 2f, transform.rotation, Vector3.one);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(width, height, 0.1f));
        }
    }
}
