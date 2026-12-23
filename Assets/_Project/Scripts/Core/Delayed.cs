using System;
using System.Collections;
using UnityEngine;

namespace Ashcombe.Core
{
    /// <summary>Delayed calls that survive their caller being switched off (respawns). Dies with the scene.</summary>
    public class Delayed : MonoBehaviour
    {
        static Delayed s_Instance;

        public static void Run(float seconds, Action action)
        {
            if (s_Instance == null) s_Instance = new GameObject("Delayed Calls").AddComponent<Delayed>();
            s_Instance.StartCoroutine(s_Instance.After(seconds, action));
        }

        IEnumerator After(float seconds, Action action)
        {
            yield return new WaitForSeconds(seconds);
            action();
        }
    }
}
