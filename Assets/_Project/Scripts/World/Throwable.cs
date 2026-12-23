using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// Bottle, jar, plate... Picked up with Interact, thrown with Throw.
    /// Landing makes a noise that pulls ghosts away (music box puzzle relies on this).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Throwable : MonoBehaviour, IInteractable
    {
        public string itemName = "bottle";

        [Tooltip("Noise radius when it lands after a throw.")]
        public float impactNoiseRadius = 18f;
        [Tooltip("Minimum impact speed that counts as a landing noise.")]
        public float minImpactSpeed = 1.5f;
        [Tooltip("Destroy on impact (bottles shatter). Off = stays and can be picked up again.")]
        public bool breakOnImpact = true;
        [Tooltip("Shards spawned on break when no breakEffect prefab is set.")]
        public int shardCount = 8;

        public AudioSource impactAudio;
        public GameObject breakEffect;

        public string Prompt => $"Pick up {itemName}";
        public bool IsHeld { get; private set; }

        Rigidbody m_Rigidbody;
        Collider[] m_Colliders;
        bool m_InFlight;
        int m_OriginalLayer;

        void Awake()
        {
            m_Rigidbody = GetComponent<Rigidbody>();
            m_Colliders = GetComponentsInChildren<Collider>();
            m_OriginalLayer = gameObject.layer;
        }

        public bool CanInteract(GameObject interactor)
        {
            if (IsHeld || m_InFlight) return false;
            return interactor.GetComponent<PlayerThrower>() != null; // carrying one already: a toast says so
        }

        public void Interact(GameObject interactor)
        {
            var thrower = interactor.GetComponent<PlayerThrower>();
            if (thrower != null) thrower.PickUp(this);
        }

        /// <summary>Attach to a hand/hold point. Physics off.</summary>
        public void OnPickedUp(Transform holdPoint)
        {
            IsHeld = true;
            m_Rigidbody.isKinematic = true;
            foreach (var c in m_Colliders) c.enabled = false;
            transform.SetParent(holdPoint, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
        }

        public void OnThrown(Vector3 velocity, Collider[] ignore)
        {
            IsHeld = false;
            m_InFlight = true;
            transform.SetParent(null, true);
            gameObject.layer = 0; // don't get re-targeted by the interactor mid-air
            foreach (var c in m_Colliders)
            {
                c.enabled = true;
                foreach (var other in ignore)
                    if (other != null) Physics.IgnoreCollision(c, other, true);
            }

            m_Rigidbody.isKinematic = false;
            m_Rigidbody.linearVelocity = velocity;
            m_Rigidbody.angularVelocity = Random.insideUnitSphere * 8f;
        }

        /// <summary>Set down quietly on the ground at <paramref name="position"/>. No noise.</summary>
        public void OnDropped(Vector3 position, Quaternion rotation)
        {
            IsHeld = false;
            m_InFlight = false;
            transform.SetParent(null, true);
            transform.SetPositionAndRotation(position, rotation);
            foreach (var c in m_Colliders) c.enabled = true;
            foreach (var r in GetComponentsInChildren<Renderer>()) r.enabled = true;
            m_Rigidbody.isKinematic = false;
            m_Rigidbody.linearVelocity = Vector3.zero;
            m_Rigidbody.angularVelocity = Vector3.zero;
        }

        void Update()
        {
            // Soft landing that never crossed minImpactSpeed: make it usable again once it settles.
            if (m_InFlight && m_Rigidbody.IsSleeping())
            {
                m_InFlight = false;
                gameObject.layer = m_OriginalLayer;
            }
        }

        void OnCollisionEnter(Collision collision)
        {
            if (!m_InFlight) return;
            if (collision.relativeVelocity.magnitude < minImpactSpeed) return;

            m_InFlight = false;
            gameObject.layer = m_OriginalLayer;

            Vector3 point = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
            NoiseSystem.Emit(point, impactNoiseRadius, NoiseType.Impact, gameObject);

            if (impactAudio != null)
            {
                impactAudio.transform.SetParent(null, true);
                impactAudio.Play();
                Destroy(impactAudio.gameObject, impactAudio.clip != null ? impactAudio.clip.length + 0.1f : 2f);
            }

            if (breakOnImpact)
            {
                if (breakEffect != null) Instantiate(breakEffect, point, Quaternion.identity);
                else SpawnShards(point, collision.relativeVelocity);
                Destroy(gameObject);
            }
        }

        /// <summary>Placeholder shatter: a few small shards that fly off and fade out.</summary>
        void SpawnShards(Vector3 point, Vector3 impactVelocity)
        {
            var source = GetComponentInChildren<Renderer>();
            Material mat = source != null ? source.sharedMaterial : null;
            Vector3 bounce = Vector3.Reflect(-impactVelocity, Vector3.up).normalized;

            for (int i = 0; i < shardCount; i++)
            {
                var shard = GameObject.CreatePrimitive(PrimitiveType.Cube);
                shard.name = "Shard";
                shard.layer = 2; // Ignore Raycast: not interactable, doesn't block sight
                shard.transform.position = point + Random.insideUnitSphere * 0.05f + Vector3.up * 0.05f;
                shard.transform.rotation = Random.rotation;
                shard.transform.localScale = Vector3.one * Random.Range(0.02f, 0.05f);
                if (mat != null) shard.GetComponent<Renderer>().sharedMaterial = mat;

                var rb = shard.AddComponent<Rigidbody>();
                rb.mass = 0.02f;
                rb.linearVelocity = (bounce + Random.insideUnitSphere * 0.8f + Vector3.up * 0.5f) * Random.Range(1f, 2.5f);
                rb.angularVelocity = Random.insideUnitSphere * 20f;

                Destroy(shard, Random.Range(2.5f, 4f));
            }
        }
    }
}
