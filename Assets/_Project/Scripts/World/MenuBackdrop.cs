using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// Main menu backdrop: the camera drifts slowly between two poses in the Foyer and the candle lights flicker.
    /// Purely visual, no game logic.
    /// </summary>
    public class MenuBackdrop : MonoBehaviour
    {
        public Transform cameraRig;
        public Vector3 poseA, poseB;
        public Vector3 lookA, lookB;
        [Tooltip("Seconds for one sweep A → B → A.")]
        public float period = 40f;
        public Light[] candles;
        public float flickerSpeed = 7f;
        [Range(0f, 1f)] public float flickerAmount = 0.35f;

        float[] m_Base;

        void Start()
        {
            m_Base = new float[candles != null ? candles.Length : 0];
            for (int i = 0; i < m_Base.Length; i++) m_Base[i] = candles[i] != null ? candles[i].intensity : 0f;
        }

        void Update()
        {
            float t = Time.unscaledTime;
            if (cameraRig != null)
            {
                float k = 0.5f - 0.5f * Mathf.Cos(t / period * Mathf.PI * 2f);
                Vector3 pos = Vector3.Lerp(poseA, poseB, k);
                pos.y += Mathf.Sin(t * 0.35f) * 0.04f;
                cameraRig.position = pos;
                cameraRig.rotation = Quaternion.LookRotation(Vector3.Lerp(lookA, lookB, k) - pos);
            }
            for (int i = 0; i < m_Base.Length; i++)
            {
                if (candles[i] == null) continue;
                float n = Mathf.PerlinNoise(t * flickerSpeed, i * 13.7f);
                candles[i].intensity = m_Base[i] * (1f - flickerAmount + n * flickerAmount * 1.4f);
            }
        }
    }
}
