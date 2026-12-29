#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using Ashcombe.AI;
using Ashcombe.Core;
using Ashcombe.Player;
using Ashcombe.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Ashcombe.Tests
{
    public class EffigyCutsceneTests
    {
        [UnityTest] public IEnumerator TimelineWakesEffigy() => Check(false);
        [UnityTest] public IEnumerator EarlySkipStillWakesEffigy() => Check(true);

        [UnityTest]
        public IEnumerator PlaysWhileHiddenInWardrobe()
        {
            Time.timeScale = 1;
            Checkpoint.Clear();
            SceneFlow.PendingOpeningCutscene = false;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/_3DStealthGame/Scenes/Ashcombe.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return new WaitForSeconds(.4f);

            var a = Object.FindAnyObjectByType<EffigyAwakener>();
            var p = PlayerController.Instance;
            var spot = Object.FindAnyObjectByType<HidingSpot>();
            Assert.IsNotNull(spot, "Scene must contain a HidingSpot");

            spot.Interact(p.gameObject);
            Assert.IsTrue(p.IsHidden, "Player should be hidden in wardrobe");
            var cam = p.cameraPivot.GetComponentInChildren<Camera>();
            var start = cam.transform.localPosition;
            float fov = cam.fieldOfView;

            a.RequestWake();
            Assert.IsTrue(CutsceneDirector.IsPlaying, "Effigy cutscene must still play while hidden");
            Assert.IsTrue(p.InputLocked);
            CutsceneDirector.Instance.SkipCurrent();
            yield return new WaitForSeconds(.2f);

            Assert.IsTrue(a.IsAwake);
            Assert.IsTrue(HouseBlackout.Active);
            Assert.IsFalse(CutsceneDirector.IsPlaying);
            Assert.IsFalse(p.InputLocked);
            Assert.IsTrue(p.IsHidden, "Player must remain safely hidden in the wardrobe after cutscene");
            Assert.AreSame(p, spot.Occupant);
            Assert.Less(Vector3.Distance(start, cam.transform.localPosition), .1f);
            Assert.AreEqual(fov, cam.fieldOfView, 2f);
            Checkpoint.Clear();
        }

        [UnityTest, Explicit]
        public IEnumerator CaptureEffigyCutsceneFrames()
        {
            string outDir = System.Environment.GetEnvironmentVariable("EFFIGY_FRAME_DIR") ?? "Temp/EffigyFrames";
            System.IO.Directory.CreateDirectory(outDir);
            Time.timeScale = 1;
            Checkpoint.Clear();
            SceneFlow.PendingOpeningCutscene = false;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/_3DStealthGame/Scenes/Ashcombe.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return new WaitForSeconds(.4f);

            var a = Object.FindAnyObjectByType<EffigyAwakener>();
            var p = PlayerController.Instance;
            var cam = p.cameraPivot.GetComponentInChildren<Camera>();
            const int w = 640, h = 360;
            var rt = new RenderTexture(w, h, 24);
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);

            a.RequestWake();
            Assert.IsTrue(CutsceneDirector.IsPlaying);

            int idx = 0;
            float nextShot = 0f;
            float elapsed = 0f;
            while ((CutsceneDirector.IsPlaying || elapsed < 3.45f) && elapsed < 4.5f)
            {
                if (elapsed >= nextShot && cam != null)
                {
                    nextShot += 0.08f; // ~12.5 fps crisp capture
                    idx++;
                    cam.targetTexture = rt;
                    cam.Render();
                    cam.targetTexture = null;
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    tex.Apply();
                    RenderTexture.active = null;
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(outDir, $"frame_{idx:D4}.png"), tex.EncodeToPNG());
                }
                yield return null;
                elapsed += Time.deltaTime;
            }

            Object.Destroy(rt);
            Object.Destroy(tex);
            Assert.IsTrue(a.IsAwake);
            Checkpoint.Clear();
        }

        [UnityTest, Explicit]
        public IEnumerator CaptureEffigyJumpscareFrames()
        {
            string outDir = System.Environment.GetEnvironmentVariable("JUMPSCARE_FRAME_DIR") ?? "Temp/JumpscareFrames";
            System.IO.Directory.CreateDirectory(outDir);

            foreach (bool lit in new[] { true, false })
            {
                Time.timeScale = 1;
                Checkpoint.Clear();
                SceneFlow.PendingOpeningCutscene = false;
                yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                    "Assets/_3DStealthGame/Scenes/Ashcombe.unity", new LoadSceneParameters(LoadSceneMode.Single));
                yield return new WaitForSeconds(0.4f);

                var p = PlayerController.Instance;
                var pickup = Object.FindAnyObjectByType<FlashlightPickup>();
                if (pickup != null) pickup.Interact(p.gameObject);
                var flashlight = PlayerFlashlight.Of(p.gameObject);
                flashlight.SetOn(lit);
                yield return null;

                var a = Object.FindAnyObjectByType<EffigyAwakener>();
                a.WakeNow();
                var effigy = a.effigy;
                effigy.HoldUntil = 0f;
                yield return null;
                effigy.Agent.Warp(p.transform.position + p.transform.forward * 2f);
                yield return null;

                var cam = p.cameraPivot.GetComponentInChildren<Camera>();
                var handler = p.GetComponent<PlayerCaughtHandler>();
                GameEvents.RaisePlayerCaught(effigy);
                // Wait until the exact FNAF peak freeze-frame starts, then capture after rendering settles!
                float guard = 0f;
                while (handler != null && !handler.Freezing && guard < 2.5f) { guard += Time.unscaledDeltaTime; yield return null; }
                yield return new WaitForEndOfFrame();

                const int w = 960, h = 540;
                var rt = new RenderTexture(w, h, 24);
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = null;
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = null;

                string tag = lit ? "lit" : "dark";
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(outDir, $"jumpscare_{tag}.png"), tex.EncodeToPNG());
                Object.Destroy(rt);
                Object.Destroy(tex);
                Checkpoint.Clear();
            }
        }

        IEnumerator Check(bool skip)
        {
            Time.timeScale = 1;
            Checkpoint.Clear();
            SceneFlow.PendingOpeningCutscene = false;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/_3DStealthGame/Scenes/Ashcombe.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return new WaitForSeconds(.5f);
            var a = Object.FindAnyObjectByType<EffigyAwakener>();
            var p = PlayerController.Instance;
            var cam = p.cameraPivot.GetComponentInChildren<Camera>();
            var start = cam.transform.localPosition;
            float fov = cam.fieldOfView;
            int count = a.statues.Count(s => s.activeSelf);
            a.RequestWake();
            Assert.IsTrue(CutsceneDirector.IsPlaying);
            Assert.IsTrue(p.InputLocked);
            Assert.IsFalse(a.IsAwake);
            if (skip) CutsceneDirector.Instance.SkipCurrent();
            yield return new WaitForSeconds(skip ? .2f : 1.65f);
            Assert.IsTrue(a.IsAwake);
            Assert.IsTrue(HouseBlackout.Active);
            Assert.IsNotNull(GameObject.Find("Statue Burst"));
            Assert.AreEqual(count-1, a.statues.Count(s => s.activeSelf));
            if (!skip) {
                Assert.IsTrue(CutsceneDirector.IsPlaying);
                yield return new WaitForSeconds(1.95f);
            }
            Assert.IsFalse(CutsceneDirector.IsPlaying);
            Assert.IsFalse(p.InputLocked);
            Assert.Less(Vector3.Distance(start,cam.transform.localPosition),.1f);
            Assert.AreEqual(fov,cam.fieldOfView,2f);
            Checkpoint.Clear();
        }
    }
}
#endif
