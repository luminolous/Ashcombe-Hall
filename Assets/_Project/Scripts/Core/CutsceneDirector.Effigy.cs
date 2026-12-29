using System.Collections;
using System.Linq;
using Ashcombe.AI;
using Ashcombe.Player;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Ashcombe.Core
{
    public partial class CutsceneDirector
    {
        public bool PlayEffigy(EffigyAwakener source, Transform statue)
        {
            var player = PlayerController.Instance;
            if (!isActiveAndEnabled || IsPlaying || !player || player.InputLocked)
                return false;
            var timeline = Resources.Load<TimelineAsset>("EffigyAwakening");
            var track = timeline ? timeline.GetOutputTracks().OfType<SignalTrack>().FirstOrDefault() : null;
            var cue = track?.GetMarkers().OfType<SignalEmitter>().FirstOrDefault();
            if (!cue || !cue.asset || timeline.duration <= cue.time) return false;

            Vector3 target = statue.position + Vector3.up * 1.55f;
            Vector3 forward = Vector3.ProjectOnPlane(statue.forward, Vector3.up).normalized;
            Vector3 view = forward;
            float distance = 0;
            // Pick a clear sight line in front of the selected plinth.
            foreach (float yaw in new[] { 12f, -15f, 32f, -32f, 50f, -50f })
            {
                Vector3 dir = Quaternion.Euler(0, yaw, 0) * forward;
                float available = 5.6f;
                foreach (var hit in Physics.SphereCastAll(target, .16f, dir, available, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.transform.IsChildOf(statue) || hit.transform.IsChildOf(player.transform)) continue;
                    available = Mathf.Min(available, hit.distance - .15f);
                }
                if (available > distance) { view = dir; distance = available; }
                if (distance >= 5.5f) break;
            }
            if (distance < 2.6f) return false;
            var session = BeginCutscene();
            if (session == null) return false;
            StartCoroutine(EffigyShot(session, source, timeline, track, cue, target, view, distance));
            return true;
        }

        IEnumerator EffigyShot(Session s, EffigyAwakener source, TimelineAsset timeline,
            SignalTrack track, SignalEmitter cue, Vector3 target, Vector3 view, float distance)
        {
            var rig = new GameObject("Effigy Awakening • Timeline");
            // Parent under _Ashcombe Story when present so HouseBlackout.HouseLamps() never dims our cutaway lights.
            var storyRoot = GameObject.Find("_Ashcombe Story");
            if (storyRoot) rig.transform.SetParent(storyRoot.transform, true);

            var director = rig.AddComponent<PlayableDirector>();
            var receiver = rig.AddComponent<SignalReceiver>();
            var reaction = new UnityEvent();
            reaction.AddListener(source.WakeNow);
            receiver.AddReaction(cue.asset, reaction);
            director.playOnAwake = false;
            director.playableAsset = timeline;
            director.extrapolationMode = DirectorWrapMode.None;
            director.SetGenericBinding(track, receiver);

            // Temporary dramatic cutscene lights (no shadows so URP shadow atlas stays untouched; destroyed with rig).
            Vector3 right = Vector3.Cross(Vector3.up, view).normalized;
            Light preKey = MakeEffigyLight(rig.transform, "Effigy_PreKey",
                target + view * 1.85f + right * 0.65f + Vector3.up * 0.85f,
                new Color(0.64f, 0.76f, 0.94f), 6.5f, 1.2f);
            Light crimsonKey = MakeEffigyLight(rig.transform, "Effigy_CrimsonKey",
                target + view * 1.55f - right * 0.35f + Vector3.down * 0.20f,
                new Color(0.96f, 0.08f, 0.04f), 8.0f, 0f);
            Light rimLight = MakeEffigyLight(rig.transform, "Effigy_RimLight",
                target - view * 1.10f + right * 0.95f + Vector3.up * 0.85f,
                new Color(0.90f, 0.22f, 0.16f), 7.5f, 0f);

            float elapsed = 0;
            try
            {
                m_Letterbox = 1;
                director.Play();
                while (source && s.Cam && !m_SkipRequested && director.state == PlayState.Playing
                       && elapsed < timeline.duration + .25)
                {
                    float t = (float)director.time;
                    float dur = (float)timeline.duration;
                    float cueT = (float)cue.time;
                    float u = Mathf.Clamp01(t / dur);
                    float postT = t - cueT;
                    float reveal = Smooth(Mathf.Clamp01(postT / .55f));
                    float outroFade = 1f - Smooth(Mathf.InverseLerp(.86f, 1f, u));

                    Vector3 focus = source.IsAwake && source.effigy
                        ? Vector3.Lerp(target, source.effigy.transform.position + Vector3.up * 1.65f, reveal)
                        : target;

                    // Update dramatic horror lighting synced to StatueBurst + Roar + HouseBlackout
                    if (preKey)
                    {
                        float preBuild = Mathf.Lerp(1.25f, 2.2f, Smooth(Mathf.Clamp01(t / Mathf.Max(0.1f, cueT))));
                        float preFade = postT > 0f ? 1f - Smooth(Mathf.Clamp01(postT / 0.28f)) : 1f;
                        preKey.intensity = preBuild * preFade;
                    }
                    if (crimsonKey)
                    {
                        crimsonKey.transform.position = focus + view * 1.55f - right * 0.35f + Vector3.down * 0.18f;
                        if (postT < 0f)
                        {
                            float rumble = Smooth(Mathf.InverseLerp(cueT - 0.40f, cueT, t));
                            crimsonKey.color = new Color(0.92f, 0.06f, 0.03f);
                            crimsonKey.intensity = rumble * 1.35f;
                        }
                        else
                        {
                            float burstFlash = 1f - Smooth(Mathf.Clamp01(postT / 0.30f));
                            float flicker = 0.88f + 0.18f * Mathf.Sin(t * 21f) * Mathf.Sin(t * 8.7f);
                            crimsonKey.color = Color.Lerp(new Color(0.96f, 0.08f, 0.04f), new Color(1.0f, 0.36f, 0.16f), burstFlash);
                            crimsonKey.intensity = (Mathf.Lerp(4.6f, 8.8f, burstFlash) * flicker) * outroFade;
                        }
                    }
                    if (rimLight)
                    {
                        rimLight.transform.position = focus - view * 1.05f + right * 0.90f + Vector3.up * 0.80f;
                        float rimRamp = Smooth(Mathf.Clamp01(postT / 0.22f));
                        float rimPulse = 0.92f + 0.12f * Mathf.Sin(t * 14f);
                        rimLight.intensity = 4.2f * rimRamp * rimPulse * outroFade;
                    }

                    // Multi-beat Perlin camera shake: subtle crack rumble -> StatueBurst jolt -> roar tremor
                    float shakeAmp = 0f;
                    float rollDeg = 0f;
                    if (postT < 0f)
                    {
                        float rumble = Smooth(Mathf.InverseLerp(cueT - 0.38f, cueT, t));
                        shakeAmp = rumble * 0.022f;
                        rollDeg = rumble * 0.45f;
                    }
                    else
                    {
                        float burstDecay = 1f - Smooth(Mathf.Clamp01(postT / 0.48f));
                        float roarFade = 1f - Smooth(Mathf.InverseLerp(dur - 0.55f, dur, t));
                        shakeAmp = Mathf.Lerp(0.028f, 0.105f, burstDecay) * roarFade;
                        rollDeg = Mathf.Lerp(0.65f, 2.35f, burstDecay) * roarFade;
                    }

                    float nx = Mathf.PerlinNoise(t * 26f, 1.7f) * 2f - 1f;
                    float ny = Mathf.PerlinNoise(4.3f, t * 26f) * 2f - 1f;
                    float nr = Mathf.PerlinNoise(t * 19f, 9.1f) * 2f - 1f;

                    Vector3 eyeBase = target + view * (distance - .48f * Smooth(u));
                    Vector3 eye = eyeBase + (right * nx + Vector3.up * ny) * shakeAmp;
                    Quaternion look = Quaternion.LookRotation(focus - eye) * Quaternion.Euler(0f, 0f, nr * rollDeg);
                    s.Cam.transform.SetPositionAndRotation(eye, look);

                    float framing = Mathf.Max(1f, Vector3.Distance(focus, eyeBase));
                    s.Cam.fieldOfView = Mathf.Clamp(2 * Mathf.Atan((2.05f - .47f * u) / framing)
                        * Mathf.Rad2Deg, 34f, 80f);
                    m_Letterbox = outroFade;
                    yield return null;
                    elapsed += Time.deltaTime;
                }
            }
            finally
            {
                if (director) director.Stop();
                if (rig) Destroy(rig);
                m_Letterbox = 0;
                EndCutscene(s);
                // Skipping before the signal must still advance the story exactly once.
                if (source && source.isActiveAndEnabled && !source.IsAwake && gameObject.scene.isLoaded)
                    source.WakeNow();
            }
        }

        static Light MakeEffigyLight(Transform parent, string name, Vector3 pos, Color color, float range, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, true);
            go.transform.position = pos;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            return light;
        }
    }
}
