using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// Main menu backdrop: the camera drifts slowly between two poses in the Foyer and the candle lights flicker.
    /// During the 3-page intro, smoothly transitions into cinematic Foyer framing and a slow forward dolly.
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
        Camera m_Cam;
        float m_BaseFov = 55f;

        int m_IntroStage = -1;
        float m_StageStartedAt;
        Vector3 m_CurPos, m_CurLook;
        Vector3 m_PosVel, m_LookVel;
        float m_CurFov, m_FovVel;
        bool m_Initialized;

        /// <summary>-1 = normal title sweep; 0 = Letter; 1 = Night narration dolly; 2 = Objective gaze.</summary>
        public void SetIntroStage(int stage)
        {
            if (m_IntroStage == stage) return;
            m_IntroStage = stage;
            m_StageStartedAt = Time.unscaledTime;
        }

        void Start()
        {
            m_Base = new float[candles != null ? candles.Length : 0];
            for (int i = 0; i < m_Base.Length; i++) m_Base[i] = candles[i] != null ? candles[i].intensity : 0f;
            if (cameraRig != null)
            {
                m_Cam = cameraRig.GetComponent<Camera>();
                if (m_Cam != null) m_BaseFov = m_Cam.fieldOfView;
                m_CurPos = cameraRig.position;
                m_CurLook = lookA;
                m_CurFov = m_BaseFov;
                m_Initialized = true;
            }
        }

        void Update()
        {
            float t = Time.unscaledTime;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            if (cameraRig != null)
            {
                if (!m_Initialized)
                {
                    m_CurPos = cameraRig.position;
                    m_CurLook = lookA;
                    m_CurFov = m_BaseFov;
                    m_Initialized = true;
                }

                Vector3 targetPos, targetLook;
                float targetFov = m_BaseFov;
                float smoothTime = 0.9f;

                if (m_IntroStage < 0)
                {
                    float k = 0.5f - 0.5f * Mathf.Cos(t / period * Mathf.PI * 2f);
                    targetPos = Vector3.Lerp(poseA, poseB, k);
                    targetPos.y += Mathf.Sin(t * 0.35f) * 0.04f;
                    targetLook = Vector3.Lerp(lookA, lookB, k);
                    smoothTime = 0.75f;
                }
                else
                {
                    float elapsed = Mathf.Max(0f, t - m_StageStartedAt);
                    Vector3 midPose = Vector3.Lerp(poseA, poseB, 0.45f);
                    Vector3 midLook = Vector3.Lerp(lookA, lookB, 0.5f);
                    Vector3 forwardDir = midLook - midPose;
                    forwardDir.y = 0f;

                    // Subtle organic breathing sway so the camera never feels frozen
                    Vector3 sway = new Vector3(
                        Mathf.Sin(t * 0.42f) * 0.045f,
                        Mathf.Sin(t * 0.65f + 0.8f) * 0.025f,
                        Mathf.Cos(t * 0.37f) * 0.03f);

                    if (m_IntroStage == 0)
                    {
                        // Page 1 (Letter): calm, slightly warm side angle in the Foyer
                        targetPos = Vector3.Lerp(poseA, midPose, 0.35f) + sway;
                        targetLook = Vector3.Lerp(lookA, midLook, 0.4f);
                        targetFov = m_BaseFov - 3f;
                        smoothTime = 1.15f;
                    }
                    else if (m_IntroStage == 1)
                    {
                        // Page 2 (Narration): slow cinematic dolly forward into the dark Foyer
                        float dolly = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 8.5f));
                        targetPos = midPose + forwardDir * (0.08f + 0.24f * dolly) + Vector3.down * 0.08f + sway;
                        targetLook = midLook + Vector3.up * 0.06f;
                        targetFov = Mathf.Lerp(m_BaseFov - 4f, m_BaseFov - 9f, dolly);
                        smoothTime = 1.1f;
                    }
                    else
                    {
                        // Page 3 (Objective): poised, slightly lower gaze looking deeper into the house
                        float creep = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 6.0f));
                        targetPos = midPose + forwardDir * (0.30f + 0.10f * creep) + Vector3.down * 0.14f + sway * 0.7f;
                        targetLook = midLook + Vector3.up * (0.12f - 0.05f * creep);
                        targetFov = m_BaseFov - 8.5f;
                        smoothTime = 1.0f;
                    }
                }

                if (dt > 0f)
                {
                    m_CurPos = Vector3.SmoothDamp(m_CurPos, targetPos, ref m_PosVel, smoothTime, Mathf.Infinity, dt);
                    m_CurLook = Vector3.SmoothDamp(m_CurLook, targetLook, ref m_LookVel, smoothTime * 1.1f, Mathf.Infinity, dt);
                    m_CurFov = Mathf.SmoothDamp(m_CurFov, targetFov, ref m_FovVel, smoothTime, Mathf.Infinity, dt);
                }
                else
                {
                    m_CurPos = targetPos;
                    m_CurLook = targetLook;
                    m_CurFov = targetFov;
                }

                cameraRig.position = m_CurPos;
                Vector3 dir = m_CurLook - m_CurPos;
                if (dir.sqrMagnitude > 0.0001f)
                    cameraRig.rotation = Quaternion.LookRotation(dir);
                if (m_Cam != null) m_Cam.fieldOfView = m_CurFov;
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
