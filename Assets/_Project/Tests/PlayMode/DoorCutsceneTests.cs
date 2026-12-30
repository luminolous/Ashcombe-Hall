#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using Ashcombe.Core;
using Ashcombe.Player;
using Ashcombe.Puzzles;
using Ashcombe.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Ashcombe.Tests
{
    public class DoorCutsceneTests
    {
        static IEnumerator LoadAshcombe()
        {
            Time.timeScale = 1f;
            Checkpoint.Clear();
            SceneFlow.PendingOpeningCutscene = false;
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/_3DStealthGame/Scenes/Ashcombe.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return new WaitForSeconds(0.35f);
        }

        /// <summary>
        /// Cutscenes advance at most 0.05 s per frame, so slow frames (the first cold load in batch mode) make them
        /// outlast a fixed WaitForSeconds: wait for the end itself, with a real-time limit.
        /// </summary>
        static IEnumerator WaitForCutsceneEnd(float timeout = 30f)
        {
            float limit = Time.realtimeSinceStartup + timeout;
            while (CutsceneDirector.IsPlaying && Time.realtimeSinceStartup < limit) yield return null;
            yield return null; // objects destroyed at the end are gone next frame
        }

        static Vector3 CorridorSideOf(Transform door, float dist, float y)
        {
            Vector3 a = door.position + door.forward * dist;
            Vector3 b = door.position - door.forward * dist;
            bool aNav = UnityEngine.AI.NavMesh.SamplePosition(a, out var hitA, 1.0f, UnityEngine.AI.NavMesh.AllAreas);
            bool bNav = UnityEngine.AI.NavMesh.SamplePosition(b, out var hitB, 1.0f, UnityEngine.AI.NavMesh.AllAreas);
            Vector3 pick = aNav && !bNav ? hitA.position : bNav && !aNav ? hitB.position : a;
            pick.y = y;
            return pick;
        }

        static (Door door, KeyItem key) PrepareKeyDoor(string keyId, PlayerController p)
        {
            var marker = Object.FindObjectsByType<DoorwayMarker>(FindObjectsSortMode.None)
                .First(m => m.keyId == keyId);
            var door = marker.GetComponentInChildren<Door>(true);
            var key = Object.FindObjectsByType<KeyItem>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .First(k => k.keyId == keyId);
            key.gameObject.SetActive(true);

            // Position the player right outside the front (+forward) of the locked door looking at it.
            Vector3 front = door.transform.position + door.transform.forward * 1.45f;
            front.y = p.transform.position.y;
            p.Teleport(front, Quaternion.LookRotation(-door.transform.forward, Vector3.up));

            var inv = PlayerInventory.Of(p.gameObject);
            key.Interact(p.gameObject);
            inv.EquipKey(key);
            if (inv.Active != Hand.Key) inv.Select(Hand.Key);
            return (door, key);
        }

        [UnityTest]
        public IEnumerator BedroomDoorUnlockPlaysAndRestores()
        {
            yield return LoadAshcombe();
            var p = PlayerController.Instance;
            var cam = p.cameraPivot.GetComponentInChildren<Camera>();
            var (door, _) = PrepareKeyDoor("BedroomKey", p);
            Vector3 startPos = cam.transform.localPosition;
            float startFov = cam.fieldOfView;

            door.Interact(p.gameObject);
            Assert.IsFalse(door.locked, "Bedroom door must unlock immediately");
            Assert.IsFalse(door.gameObject.activeSelf, "vanishOnUnlock contract preserved");
            Assert.IsTrue(CutsceneDirector.IsPlaying, "Bedroom unlock cutscene must start");
            Assert.IsTrue(p.InputLocked);
            Assert.IsNotNull(GameObject.Find("Door_VisualProxy"), "Visual proxy animates the swinging door");

            yield return WaitForCutsceneEnd();

            Assert.IsFalse(CutsceneDirector.IsPlaying, "Cutscene finished cleanly");
            Assert.IsFalse(p.InputLocked, "Input unlocked after cutscene");
            Assert.IsNull(GameObject.Find("Door_VisualProxy"), "Visual proxy cleaned up");
            Assert.Less(Vector3.Distance(startPos, cam.transform.localPosition), 0.1f);
            Assert.AreEqual(startFov, cam.fieldOfView, 1.5f);
            Checkpoint.Clear();
        }

        [UnityTest]
        public IEnumerator StorageDoorUnlockPlaysAndSkipsCleanly()
        {
            yield return LoadAshcombe();
            var p = PlayerController.Instance;
            var cam = p.cameraPivot.GetComponentInChildren<Camera>();
            var (door, _) = PrepareKeyDoor("StorageKey", p);
            Vector3 startPos = cam.transform.localPosition;

            door.Interact(p.gameObject);
            Assert.IsFalse(door.locked);
            Assert.IsFalse(door.gameObject.activeSelf);
            Assert.IsTrue(CutsceneDirector.IsPlaying);

            yield return new WaitForSeconds(0.55f);
            CutsceneDirector.Instance.SkipCurrent();
            yield return new WaitForSeconds(0.40f);

            Assert.IsFalse(CutsceneDirector.IsPlaying, "Skip ended cutscene smoothly");
            Assert.IsFalse(p.InputLocked);
            Assert.IsNull(GameObject.Find("Door_VisualProxy"));
            Assert.Less(Vector3.Distance(startPos, cam.transform.localPosition), 0.1f);
            Checkpoint.Clear();
        }

        [UnityTest]
        public IEnumerator RitualWingDoorUnlockAutoEntersRitualWing()
        {
            yield return LoadAshcombe();
            var p = PlayerController.Instance;
            var codeLock = Object.FindAnyObjectByType<CodeLock>();
            var td = codeLock.Door;
            Assert.IsTrue(td.locked);

            Vector3 front = CorridorSideOf(td.transform, 1.9f, p.transform.position.y);
            p.Teleport(front, Quaternion.LookRotation(Vector3.ProjectOnPlane(td.transform.position - front, Vector3.up), Vector3.up));

            Assert.IsTrue(codeLock.Submit(GameState.Instance.RitualCode));
            Assert.IsFalse(td.locked);
            Assert.IsTrue(CutsceneDirector.Instance.PlayRitualDoorUnlock(td));
            Assert.IsTrue(CutsceneDirector.IsPlaying);
            Assert.IsTrue(p.InputLocked);

            // Wait for unlock + crimson reveal + fade + auto-teleport + fade-in
            yield return WaitForCutsceneEnd();

            Assert.IsFalse(CutsceneDirector.IsPlaying);
            Assert.IsFalse(p.InputLocked);
            Assert.Less(ScreenFader.Alpha, 0.05f, "Screen fader cleared after arrival");
            Assert.Greater(p.transform.position.x, 100f, "Player automatically arrived inside the Ritual Wing");
            Checkpoint.Clear();
        }

        [UnityTest, Explicit]
        public IEnumerator CaptureAllDoorCutsceneFrames()
        {
            string baseDir = System.Environment.GetEnvironmentVariable("DOOR_FRAME_DIR") ?? "Temp/DoorFrames";
            Directory.CreateDirectory(baseDir);

            // 1) Bedroom Door
            yield return CaptureKeyDoor("BedroomKey", Path.Combine(baseDir, "bedroom"));
            // 2) Storage Door
            yield return CaptureKeyDoor("StorageKey", Path.Combine(baseDir, "storage"));
            // 3) Ritual Wing Door (unlock + auto-enter)
            yield return CaptureRitualDoor(Path.Combine(baseDir, "ritual"));
        }

        static IEnumerator CaptureKeyDoor(string keyId, string outDir)
        {
            Directory.CreateDirectory(outDir);
            yield return LoadAshcombe();
            var p = PlayerController.Instance;
            var cam = p.cameraPivot.GetComponentInChildren<Camera>();
            var (door, _) = PrepareKeyDoor(keyId, p);
            yield return null;

            door.Interact(p.gameObject);
            yield return RecordCutscene(cam, outDir, CutsceneDirector.Instance.keyDoorDuration + 0.12f, 0.07f);
            Checkpoint.Clear();
        }

        static IEnumerator CaptureRitualDoor(string outDir)
        {
            Directory.CreateDirectory(outDir);
            yield return LoadAshcombe();
            var p = PlayerController.Instance;
            var cam = p.cameraPivot.GetComponentInChildren<Camera>();
            var codeLock = Object.FindAnyObjectByType<CodeLock>();
            var td = codeLock.Door;

            // Stand clearly in front of the Ritual Wing door on the corridor side
            Vector3 front = CorridorSideOf(td.transform, 2.0f, p.transform.position.y);
            p.Teleport(front, Quaternion.LookRotation(Vector3.ProjectOnPlane(td.transform.position - front, Vector3.up), Vector3.up));
            yield return null;

            codeLock.Submit(GameState.Instance.RitualCode);
            CutsceneDirector.Instance.PlayRitualDoorUnlock(td);
            yield return RecordCutscene(cam, outDir, CutsceneDirector.Instance.ritualDoorDuration + 1.15f, 0.075f);
            Checkpoint.Clear();
        }

        static IEnumerator RecordCutscene(Camera cam, string outDir, float maxDuration, float stepSec)
        {
            const int w = 640, h = 360;
            var rt = new RenderTexture(w, h, 24);
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            int idx = 0;
            float nextShot = 0f;
            float elapsed = 0f;
            while ((CutsceneDirector.IsPlaying || elapsed < maxDuration) && elapsed < maxDuration + 0.6f)
            {
                if (elapsed >= nextShot && cam != null)
                {
                    nextShot += stepSec;
                    idx++;
                    cam.targetTexture = rt;
                    cam.Render();
                    cam.targetTexture = null;
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    tex.Apply();
                    RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(outDir, $"frame_{idx:D4}.png"), tex.EncodeToPNG());
                }
                yield return null;
                elapsed += Time.deltaTime;
            }
            Object.Destroy(rt);
            Object.Destroy(tex);
        }
    }
}
#endif
