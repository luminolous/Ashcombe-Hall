using UnityEngine;

namespace Ashcombe.Core
{
    /// <summary>Fades a light out, then removes the object (burst flashes, pickups).</summary>
    public class FadeAndDestroy : MonoBehaviour
    {
        public float duration = 0.5f;
        Light m_Light;
        float m_Start, m_Intensity;

        void Start()
        {
            m_Light = GetComponent<Light>();
            m_Start = Time.time;
            if (m_Light != null) m_Intensity = m_Light.intensity;
        }

        void Update()
        {
            float t = (Time.time - m_Start) / duration;
            if (m_Light != null) m_Light.intensity = m_Intensity * (1f - t);
            if (t >= 1f) Destroy(gameObject);
        }
    }
}
