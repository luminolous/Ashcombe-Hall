using Unity.AI.Navigation;
using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// Bakes the attached NavMeshSurface on load. Used by generated test scenes so no baked
    /// asset needs to be saved; the real level bakes in the editor instead.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [RequireComponent(typeof(NavMeshSurface))]
    public class RuntimeNavMeshBaker : MonoBehaviour
    {
        void Awake() => GetComponent<NavMeshSurface>().BuildNavMesh();
    }
}
