using UnityEngine;

namespace Ashcombe.Core
{
    /// <summary>Gentle hover for floating figures (eyes, the healing spirit): bobs and sways its local pose.</summary>
    public class FloatBob : MonoBehaviour
    {
        public float amplitude = 0.15f;
        public float period = 2.4f;
        public float swayDegrees = 6f;

        Vector3 m_Base;
        Quaternion m_BaseRot;
        float m_Phase;

        void Awake()
        {
            m_Base = transform.localPosition;
            m_BaseRot = transform.localRotation;
            m_Phase = Random.value * Mathf.PI * 2f;
        }

        void Update()
        {
            float t = Time.time * Mathf.PI * 2f / period + m_Phase;
            transform.localPosition = m_Base + Vector3.up * (Mathf.Sin(t) * amplitude);
            transform.localRotation = m_BaseRot * Quaternion.Euler(Mathf.Sin(t * 0.5f) * swayDegrees, 0f, Mathf.Cos(t * 0.5f) * swayDegrees);
        }
    }
}
