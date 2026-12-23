using System.Collections.Generic;
using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// Wardrobe, cabinet, etc. The player can hide inside; ghosts in Search state
    /// check the spots nearest the player's last known position (Rule 5 is a lie).
    /// </summary>
    public class HidingSpot : MonoBehaviour, IInteractable
    {
        /// <summary>All active spots, for AI search queries.</summary>
        public static readonly List<HidingSpot> All = new List<HidingSpot>();

        [Tooltip("Where the player stands while hidden. Defaults to this transform.")]
        public Transform insidePoint;
        [Tooltip("Where the player steps out to; its forward is the exit facing. Defaults to 1m in front.")]
        public Transform exitPoint;
        [Tooltip("Where a searching ghost stands to open this spot. Defaults to the exit point.")]
        public Transform searchPoint;

        [Tooltip("Noise made getting in or out. Doors creak.")]
        public float enterExitNoiseRadius = 3f;

        public string enterPrompt = "Hide";
        public string exitPrompt = "Leave";

        public AudioSource doorAudio;

        public PlayerController Occupant { get; private set; }
        public bool IsOccupied => Occupant != null;

        public string Prompt => IsOccupied ? exitPrompt : enterPrompt;

        public Vector3 InsidePosition => insidePoint != null ? insidePoint.position : transform.position;
        public Vector3 SearchPosition => searchPoint != null ? searchPoint.position : ExitPose.position;

        public Pose ExitPose
        {
            get
            {
                if (exitPoint != null) return new Pose(exitPoint.position, Quaternion.LookRotation(Flat(exitPoint.forward)));
                Vector3 fwd = Flat(transform.forward);
                return new Pose(transform.position + fwd * 1f, Quaternion.LookRotation(fwd));
            }
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public bool CanInteract(GameObject interactor)
        {
            var player = interactor.GetComponent<PlayerController>();
            if (player == null) return false;
            return IsOccupied ? Occupant == player : !player.IsHidden;
        }

        public void Interact(GameObject interactor)
        {
            var player = interactor.GetComponent<PlayerController>();
            if (player == null) return;

            if (IsOccupied)
            {
                if (Occupant != player) return;
                Pose exit = SafeExit();
                player.ExitHiding(exit.position, exit.rotation);
                Occupant = null;
            }
            else
            {
                player.EnterHiding(this, InsidePosition, ExitPose.rotation * Vector3.forward);
                Occupant = player;
            }

            if (doorAudio != null) doorAudio.Play();
            NoiseSystem.Emit(transform.position, enterExitNoiseRadius, NoiseType.Interaction, gameObject);
        }

        /// <summary>
        /// The exit pose, checked when it is used: floor under it, room for the body and no wall between the
        /// wardrobe and it. Otherwise the nearest free NavMesh spot around the wardrobe (never out through a wall).
        /// </summary>
        public Pose SafeExit()
        {
            Pose exit = ExitPose;
            if (FreeFromInside(exit.position)) return exit;
            for (float r = 0.8f; r <= 2.4f; r += 0.4f)
                for (int i = 0; i < 8; i++)
                {
                    Vector3 dir = Quaternion.Euler(0f, i * 45f, 0f) * (exit.rotation * Vector3.forward);
                    Vector3 p = InsidePosition + dir * r;
                    if (!UnityEngine.AI.NavMesh.SamplePosition(p, out var hit, 0.5f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                    if (FreeFromInside(hit.position)) return new Pose(hit.position, Quaternion.LookRotation(Flat(dir)));
                }
            return exit;
        }

        bool FreeFromInside(Vector3 p)
        {
            int solid = GameLayers.SolidMask;
            if (!Physics.Raycast(p + Vector3.up * 1f, Vector3.down, 2.5f, solid, QueryTriggerInteraction.Ignore)) return false;
            if (Physics.CheckCapsule(p + Vector3.up * 0.55f, p + Vector3.up * 2.15f, 0.45f, solid, QueryTriggerInteraction.Ignore)) return false;
            Vector3 a = InsidePosition + Vector3.up * 1.2f, b = p + Vector3.up * 1.2f;
            var own = Physics.OverlapSphere(a, 0.4f, solid, QueryTriggerInteraction.Ignore); // the wardrobe itself
            foreach (var hit in Physics.RaycastAll(a, (b - a).normalized, Vector3.Distance(a, b), solid, QueryTriggerInteraction.Ignore))
                if (System.Array.IndexOf(own, hit.collider) < 0) return false;
            return true;
        }

        /// <summary>Called by a searching ghost that opens this spot. Returns the player if caught.</summary>
        public PlayerController Search()
        {
            if (doorAudio != null) doorAudio.Play();
            return Occupant;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.4f, 0.8f, 1f);
            Gizmos.DrawWireSphere(InsidePosition, 0.2f);
            Pose exit = ExitPose;
            Gizmos.DrawLine(InsidePosition, exit.position);
            Gizmos.DrawRay(exit.position, exit.rotation * Vector3.forward * 0.5f);
            Gizmos.color = new Color(1f, 0.5f, 0.2f);
            Gizmos.DrawWireCube(SearchPosition, Vector3.one * 0.25f);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();
    }
}
