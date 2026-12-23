using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Ashcombe.AI;
using Ashcombe.Core;
using Ashcombe.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ashcombe.World
{
    /// <summary>
    /// When the Effigy wakes, the house's lamps sputter down to 5% (owner, 2026-10-26, every difficulty): from then on
    /// it is sound and the flashlight. Only the main house's lamps: not the Ritual Wing, candles (house and puzzle),
    /// the front door's lamp, enemies' or spirits' lights, pickups or the flashlight. Runtime only: the lamps in the
    /// scene are not touched (the owner placed them by hand). A checkpoint after the waking comes back dark.
    /// </summary>
    public static class HouseBlackout
    {
        public const float Level = 0.05f;
        public const float FadeSeconds = 2.4f;

        public static bool Active { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook()
        {
            Active = false;
            EffigyAwakener.Awakened -= OnAwakened;
            EffigyAwakener.Awakened += OnAwakened;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Active = false;

        static void OnAwakened(EffigyAwakener awakener)
        {
            if (Active) return;
            Active = true;
            awakener.StartCoroutine(Dim(Checkpoint.Restoring));
        }

        /// <summary>Every lamp the blackout dims.</summary>
        public static List<Light> HouseLamps()
        {
            var list = new List<Light>();
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (l.type == LightType.Directional) continue;
                if (l.GetComponentInParent<CandleLight>(true) != null || l.GetComponentInParent<ProximityCandle>(true) != null) continue;
                if (l.GetComponentInParent<GhostBrain>(true) != null || l.GetComponentInParent<Gargoyle>(true) != null) continue;
                if (l.GetComponentInParent<HealingSpirit>(true) != null || l.GetComponentInParent<KeyItem>(true) != null) continue;
                if (l.GetComponentInParent<JournalPickup>(true) != null || l.GetComponentInParent<ExitDoor>(true) != null) continue;
                if (l.GetComponentInParent<PlayerController>(true) != null || l.GetComponentInParent<Drawer>(true) != null) continue;
                var root = l.transform.root.name;
                if (root.StartsWith("Ritual Wing") || root == "_Ashcombe Story" || root == "_Ashcombe Enemies") continue;
                if (l.transform.position.x > 100f) continue; // the wing stands apart at x ≈ 150
                list.Add(l);
            }
            return list;
        }

        static IEnumerator Dim(bool instant)
        {
            var lamps = HouseLamps();
            var flickers = FlickersOf(lamps);
            var start = new Dictionary<Light, float>();
            foreach (var l in lamps) start[l] = l.intensity;

            // The tutorial's flicker drives its light every frame: scale its range so it keeps flickering, dimly.
            foreach (var f in flickers) f.Scale(Level);

            if (!instant)
            {
                for (float t = 0f; t < FadeSeconds; t += Time.deltaTime)
                {
                    float k = Mathf.Lerp(1f, Level, Mathf.SmoothStep(0f, 1f, t / FadeSeconds));
                    foreach (var l in lamps)
                        if (l != null) l.intensity = start[l] * k * (Random.value < 0.25f ? Random.Range(0.1f, 1f) : 1f); // sputtering
                    yield return null;
                }
            }
            foreach (var l in lamps)
                if (l != null && !flickers.Exists(f => f.light == l)) l.intensity = start[l] * Level;

            // Their buzz drops with them.
            var hum = GameAudio.Bank != null ? GameAudio.Bank.lightHum : null;
            foreach (var h in Object.FindObjectsByType<LightHum>(FindObjectsSortMode.None))
                if (h.source != null && lamps.Contains(h.lamp)) h.source.volume *= 0.25f;
            if (hum != null)
                foreach (var s in Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
                    if (s.clip == hum && lamps.Exists(l => l != null && Vector3.Distance(l.transform.position, s.transform.position) < 2f)) s.volume *= 0.25f;
        }

        // ---------- The tutorial's StealthGame.LightFlicker (other assembly: by reflection) ----------

        sealed class Flicker
        {
            public Component component;
            public Light light;
            static FieldInfo s_Min, s_Max, s_Curve;

            public static void Bind(System.Type t)
            {
                s_Min = t.GetField("lightIntensityMin");
                s_Max = t.GetField("lightIntensityMax");
                s_Curve = t.GetField("intensityCurve");
            }

            public void Scale(float k)
            {
                if (s_Min != null) s_Min.SetValue(component, (float)s_Min.GetValue(component) * k);
                if (s_Max != null) s_Max.SetValue(component, (float)s_Max.GetValue(component) * k);
                if (s_Curve != null && s_Curve.GetValue(component) is AnimationCurve curve && curve.length > 0)
                {
                    var keys = curve.keys;
                    for (int i = 0; i < keys.Length; i++)
                    {
                        keys[i].value *= k;
                        keys[i].inTangent *= k;
                        keys[i].outTangent *= k;
                    }
                    s_Curve.SetValue(component, new AnimationCurve(keys) { preWrapMode = curve.preWrapMode, postWrapMode = curve.postWrapMode });
                }
            }
        }

        static List<Flicker> FlickersOf(List<Light> lamps)
        {
            var result = new List<Flicker>();
            foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (mb == null || !mb.enabled || mb.GetType().Name != "LightFlicker") continue;
                var field = mb.GetType().GetField("flickeringLight");
                var light = field != null ? field.GetValue(mb) as Light : null;
                if (light == null || !lamps.Contains(light)) continue;
                Flicker.Bind(mb.GetType());
                result.Add(new Flicker { component = mb, light = light });
            }
            return result;
        }
    }
}
