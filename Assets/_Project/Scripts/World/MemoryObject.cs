using System.Collections.Generic;
using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// Something the Bound remember "as it should be" (Rule 4): doors, candles.
    /// When the player leaves one in a different state, ghosts that see it get suspicious,
    /// walk over, and put it back.
    /// </summary>
    public abstract class MemoryObject : MonoBehaviour
    {
        public static readonly List<MemoryObject> All = new List<MemoryObject>();

        /// <summary>True while the object differs from how the house expects it.</summary>
        public abstract bool IsDisturbed { get; }

        /// <summary>Bumped every time the player disturbs it, so each ghost notices each change once.</summary>
        public int ChangeVersion { get; private set; }

        /// <summary>Point a ghost looks at to notice the change.</summary>
        public virtual Vector3 NoticePoint => transform.position + Vector3.up;

        /// <summary>Ghost puts the object back to its expected state. Must not bump the version.</summary>
        public abstract void Restore();

        protected virtual void OnEnable() => All.Add(this);
        protected virtual void OnDisable() => All.Remove(this);

        /// <summary>Call after the player changes the object.</summary>
        protected void MarkChanged()
        {
            if (IsDisturbed) ChangeVersion++;
        }

        /// <summary>True if <paramref name="c"/> belongs to this object (for line-of-sight checks).</summary>
        public bool Owns(Collider c) => c != null && c.transform.IsChildOf(transform);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();
    }
}
