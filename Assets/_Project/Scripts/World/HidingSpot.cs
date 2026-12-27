using System.Collections.Generic;
using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// Wardrobe, cabinet, etc. The player can hide inside; ghosts in Search state
    /// check the spots nearest the player's last known position (Rule 5 is a lie).
    /// Builds a dark, collider-free Outlast-style wooden interior with louvered slatted doors
    /// while occupied so the player genuinely feels enclosed inside the wardrobe while peeking out.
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
        public GameObject InteriorRoot => m_InteriorRoot;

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

        // ---------- Outlast-style interior enclosure (collider-free, active only while occupied) ----------
        static Material s_WoodMat, s_TrimMat, s_SlatMat, s_BrassMat;

        GameObject m_InteriorRoot;
        Transform m_LeftDoorPivot, m_RightDoorPivot;
        float m_DoorOpenAngle;
        float m_DoorTargetAngle;

        void OnEnable() => All.Add(this);
        void OnDisable()
        {
            All.Remove(this);
            if (m_InteriorRoot != null) m_InteriorRoot.SetActive(false);
        }

        void Update()
        {
            if (m_InteriorRoot == null || !m_InteriorRoot.activeSelf) return;
            float speed = m_DoorTargetAngle > 45f ? 420f : 210f;
            m_DoorOpenAngle = Mathf.MoveTowards(m_DoorOpenAngle, m_DoorTargetAngle, speed * Time.deltaTime);
            ApplyDoorAngles();
        }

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
                SetInteriorActive(false);
                Pose exit = SafeExit();
                player.ExitHiding(exit.position, exit.rotation);
                Occupant = null;
            }
            else
            {
                player.EnterHiding(this, InsidePosition, ExitPose.rotation * Vector3.forward);
                Occupant = player;
                SetInteriorActive(true, startAjar: true);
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
            ForceOpenDoors();
            return Occupant;
        }

        /// <summary>Flings the interior wardrobe doors wide open (used when a Volac or ghost drags you out).</summary>
        public void ForceOpenDoors()
        {
            if (m_InteriorRoot != null && m_InteriorRoot.activeSelf)
                m_DoorTargetAngle = 82f;
        }

        /// <summary>Forcibly ejects the occupant onto <see cref="SafeExit"/> and hides the interior enclosure.</summary>
        public Pose ForceEject(PlayerController player)
        {
            Pose exit = SafeExit();
            SetInteriorActive(false);
            if (Occupant == player) Occupant = null;
            if (player != null && player.IsHidden)
                player.ExitHiding(exit.position, exit.rotation);
            return exit;
        }

        // ---------- Procedural Outlast-style Wardrobe Interior ----------

        void SetInteriorActive(bool active, bool startAjar = false)
        {
            if (active && m_InteriorRoot == null) BuildInterior();
            if (m_InteriorRoot == null) return;

            if (active)
            {
                // Align cleanly to InsidePosition & ExitPose facing (+Z = out through the front doors)
                Pose exit = ExitPose;
                m_InteriorRoot.transform.SetPositionAndRotation(InsidePosition, exit.rotation);
                m_DoorOpenAngle = startAjar ? 36f : 0f;
                m_DoorTargetAngle = 0f;
                ApplyDoorAngles();
                m_InteriorRoot.SetActive(true);
            }
            else
            {
                m_InteriorRoot.SetActive(false);
            }
        }

        void ApplyDoorAngles()
        {
            // Doors swing outward (+Z): left hinge opens negative Y, right hinge opens positive Y
            if (m_LeftDoorPivot != null) m_LeftDoorPivot.localRotation = Quaternion.Euler(0f, -m_DoorOpenAngle, 0f);
            if (m_RightDoorPivot != null) m_RightDoorPivot.localRotation = Quaternion.Euler(0f, m_DoorOpenAngle, 0f);
        }

        void BuildInterior()
        {
            EnsureMaterials();

            m_InteriorRoot = new GameObject("Interior (HiddenView)");
            m_InteriorRoot.transform.SetParent(transform, false);

            const float w = 1.08f;      // interior width
            const float d = 0.86f;      // interior depth (eye at z=0 sits 0.43m behind the front doors)
            const float h = 2.68f;      // interior height (eye at y=1.85m sits comfortably below ceiling)
            const float wallT = 0.045f; // wall thickness

            // Enclosed wooden box: left, right, back, ceiling, floor (zero colliders!)
            AddPart(m_InteriorRoot.transform, "Wall_Left",  new Vector3(-w * 0.5f - wallT * 0.5f, h * 0.5f, 0f), new Vector3(wallT, h, d + wallT * 2f), s_WoodMat);
            AddPart(m_InteriorRoot.transform, "Wall_Right", new Vector3( w * 0.5f + wallT * 0.5f, h * 0.5f, 0f), new Vector3(wallT, h, d + wallT * 2f), s_WoodMat);
            AddPart(m_InteriorRoot.transform, "Wall_Back",  new Vector3(0f, h * 0.5f, -d * 0.5f - wallT * 0.5f), new Vector3(w + wallT * 2f, h, wallT), s_WoodMat);
            AddPart(m_InteriorRoot.transform, "Ceiling",    new Vector3(0f, h + wallT * 0.5f, 0f),               new Vector3(w + wallT * 2f, wallT, d + wallT * 2f), s_TrimMat);
            AddPart(m_InteriorRoot.transform, "Floor",      new Vector3(0f, -0.02f, 0f),                         new Vector3(w + wallT * 2f, wallT, d + wallT * 2f), s_TrimMat);

            // Subtle interior wood plank ribs + overhead coat rod + top/side front frame jambs
            AddPart(m_InteriorRoot.transform, "Rib_L1", new Vector3(-w * 0.5f + 0.01f, h * 0.5f, -0.14f), new Vector3(0.02f, h, 0.04f), s_TrimMat);
            AddPart(m_InteriorRoot.transform, "Rib_R1", new Vector3( w * 0.5f - 0.01f, h * 0.5f, -0.14f), new Vector3(0.02f, h, 0.04f), s_TrimMat);
            AddPart(m_InteriorRoot.transform, "Header_Jamb", new Vector3(0f, h - 0.05f, d * 0.5f), new Vector3(w, 0.10f, 0.06f), s_TrimMat);
            AddPart(m_InteriorRoot.transform, "CoatRod", new Vector3(0f, 2.38f, -0.05f), new Vector3(w, 0.032f, 0.032f), s_BrassMat);

            // Hinged front solid double doors at z = +d/2 with a narrow vertical peep crack down the centre
            float doorZ = d * 0.5f;
            const float centerGap = 0.068f; // ~6.8 cm vertical seam left ajar to peek through
            float doorW = (w - centerGap) * 0.5f;

            m_LeftDoorPivot = new GameObject("Door_Left_Pivot").transform;
            m_LeftDoorPivot.SetParent(m_InteriorRoot.transform, false);
            m_LeftDoorPivot.localPosition = new Vector3(-w * 0.5f, 0f, doorZ);
            BuildSolidDoor(m_LeftDoorPivot, doorW, h - 0.10f, isLeft: true);

            m_RightDoorPivot = new GameObject("Door_Right_Pivot").transform;
            m_RightDoorPivot.SetParent(m_InteriorRoot.transform, false);
            m_RightDoorPivot.localPosition = new Vector3(w * 0.5f, 0f, doorZ);
            BuildSolidDoor(m_RightDoorPivot, doorW, h - 0.10f, isLeft: false);

            m_InteriorRoot.SetActive(false);
        }

        static void BuildSolidDoor(Transform pivot, float doorW, float doorH, bool isLeft)
        {
            float dir = isLeft ? 1f : -1f; // local +X from left hinge, local -X from right hinge
            float cx = dir * doorW * 0.5f;
            const float doorT = 0.036f;
            const float trimW = 0.065f;
            const float trimZ = -0.020f; // raised Victorian panel trim on the inside face

            // Solid full-height wooden door slab (matches the solid exterior Wardrobe.prefab)
            AddPart(pivot, "DoorSlab", new Vector3(cx, doorH * 0.5f, 0f), new Vector3(doorW, doorH, doorT), s_WoodMat);

            // Recessed Victorian door frame rails & stiles on the inner face for depth
            AddPart(pivot, "OuterStile", new Vector3(dir * (trimW * 0.5f), doorH * 0.5f, trimZ), new Vector3(trimW, doorH, 0.018f), s_TrimMat);
            AddPart(pivot, "InnerStile", new Vector3(dir * (doorW - trimW * 0.5f), doorH * 0.5f, trimZ), new Vector3(trimW, doorH, 0.018f), s_TrimMat);
            AddPart(pivot, "TopRail",    new Vector3(cx, doorH - 0.06f, trimZ), new Vector3(doorW, 0.12f, 0.018f), s_TrimMat);
            AddPart(pivot, "MidRail",    new Vector3(cx, 1.18f, trimZ),         new Vector3(doorW, 0.085f, 0.018f), s_TrimMat);
            AddPart(pivot, "BotRail",    new Vector3(cx, 0.07f, trimZ),         new Vector3(doorW, 0.14f, 0.018f), s_TrimMat);

            // Interior brass latch & hinges
            AddPart(pivot, "Latch",      new Vector3(dir * (doorW - 0.036f), 1.38f, -0.034f), new Vector3(0.026f, 0.055f, 0.028f), s_BrassMat);
            AddPart(pivot, "Hinge_Top",  new Vector3(dir * 0.016f, 2.15f, -0.028f), new Vector3(0.024f, 0.075f, 0.016f), s_BrassMat);
            AddPart(pivot, "Hinge_Bot",  new Vector3(dir * 0.016f, 0.55f, -0.028f), new Vector3(0.024f, 0.075f, 0.016f), s_BrassMat);
        }

        static GameObject AddPart(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var r = go.GetComponent<MeshRenderer>();
            if (r != null)
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return go;
        }

        static void EnsureMaterials()
        {
            if (s_WoodMat != null) return;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material Make(string name, Color col, float smooth, float metal = 0f, float subtleGlow = 0f)
            {
                var m = new Material(shader) { name = name };
                m.SetColor("_BaseColor", col);
                m.SetColor("_Color", col);
                m.SetFloat("_Smoothness", smooth);
                m.SetFloat("_Metallic", metal);
                if (subtleGlow > 0f)
                {
                    m.SetColor("_EmissionColor", col * subtleGlow);
                    m.EnableKeyword("_EMISSION");
                }
                return m;
            }
            s_WoodMat  = Make("WardrobeInt_Wood",  new Color(0.14f, 0.085f, 0.052f), 0.22f, 0f, 0.10f);
            s_TrimMat  = Make("WardrobeInt_Trim",  new Color(0.085f, 0.052f, 0.032f), 0.18f, 0f, 0.08f);
            s_SlatMat  = Make("WardrobeInt_Slat",  new Color(0.11f, 0.068f, 0.042f), 0.20f, 0f, 0.09f);
            s_BrassMat = Make("WardrobeInt_Brass", new Color(0.45f, 0.33f, 0.15f), 0.55f, 0.75f, 0.10f);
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
