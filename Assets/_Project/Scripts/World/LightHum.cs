using UnityEngine;

namespace Ashcombe.World
{
    /// <summary>
    /// Electric buzz of a lamp, heard only up close (owner: short range). Goes quiet while its light is off
    /// (flicker, collapse) or the lamp is hidden.
    /// </summary>
    public class LightHum : MonoBehaviour
    {
        public Light lamp;
        public AudioSource source;

        public void Begin(Light light, AudioSource audio)
        {
            lamp = light;
            source = audio;
            if (source != null && !source.isPlaying && isActiveAndEnabled) source.Play();
        }

        void OnEnable()
        {
            if (source != null && !source.isPlaying) source.Play();
        }

        void Update()
        {
            if (source != null) source.mute = lamp == null || !lamp.enabled || !lamp.gameObject.activeInHierarchy || lamp.intensity <= 0.01f;
        }
    }
}
