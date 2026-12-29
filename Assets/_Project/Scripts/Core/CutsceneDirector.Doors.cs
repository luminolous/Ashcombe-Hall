using System.Collections;
using System.Collections.Generic;
using Ashcombe.Player;
using Ashcombe.World;
using UnityEngine;

namespace Ashcombe.Core
{
    /// <summary>
    /// Smooth, atmospheric micro-cutscenes for Ashcombe Hall's three locked doors:
    /// Bedroom Door (<c>BedroomKey</c>), Storage Door (<c>StorageKey</c>), and the Ritual Wing Door (<c>CodeLock</c>).
    /// Uses exact 1:1 visual proxies pivoted on the true hinge edge (opposite the built-in ornate bronze handle),
    /// inserts and turns the real key beneath the door's own handle, and opens the Ritual Wing door genuinely inward
    /// into a 3D recessed dark-crimson gothic passage before seamlessly entering the Ritual Wing.
    /// </summary>
    public partial class CutsceneDirector
    {
        [Header("Door Unlock Cutscenes")]
        public float keyDoorDuration = 2.65f;
        public float ritualDoorDuration = 2.65f;

        /// <summary>
        /// Plays a crisp cinematic unlock sequence for a key-locked <see cref="Door"/> (Bedroom / Storage):
        /// glides to the door's built-in ornate bronze handle, inserts and turns the actual key model beneath it,
        /// swings the 1:1 door proxy smoothly INWARD from the handle side into the unveiled room, then blends back to FPS.
        /// Call right before <c>door.gameObject.SetActive(false)</c> so the visual proxy captures the intact door leaf.
        /// </summary>
        public bool PlayKeyDoorUnlock(Door door, GameObject interactor, KeyItem usedKey)
        {
            var player = PlayerController.Instance;
            if (!isActiveAndEnabled || IsPlaying || door == null || player == null || player.InputLocked)
                return false;

            Transform hingeSrc = door.hinge != null ? door.hinge : door.transform;
            Bounds leafBounds = ComputeMeshWorldBounds(hingeSrc);
            if (leafBounds.size.sqrMagnitude < 0.001f)
                return false;

            // Determine which side of the door the player is standing on so the door swings strictly INWARD (away from player).
            Vector3 playerPos = interactor != null ? interactor.transform.position : player.transform.position;
            Vector3 toPlayerFlat = Vector3.ProjectOnPlane(playerPos - leafBounds.center, Vector3.up);
            Vector3 doorFwd = Vector3.ProjectOnPlane(door.transform.forward, Vector3.up);
            if (doorFwd.sqrMagnitude < 0.001f) doorFwd = Vector3.forward;
            doorFwd.Normalize();
            float sideSign = Vector3.Dot(toPlayerFlat, doorFwd) >= 0f ? 1f : -1f;
            Vector3 outDir = doorFwd * sideSign;
            Vector3 inDir = -outDir;

            var session = BeginCutscene();
            if (session == null) return false;

            // Create visual-only rig parented under _Ashcombe Story (ignored by HouseBlackout).
            var rig = CreateDoorCutsceneRig("Door Unlock • Cutscene");

            // In Door.FBX / Door.prefab, the original Hinge sits on the HANDLE edge (x=0), while the leaf extends
            // along hingeToCenter toward the far (true hinge) edge! Place our cutscene pivot on that FAR edge so
            // the door swings open naturally from the side with the real ornate bronze handle!
            Vector3 origHingePos = hingeSrc.position;
            Vector3 hingeToCenter = Vector3.ProjectOnPlane(leafBounds.center - origHingePos, Vector3.up);
            if (hingeToCenter.sqrMagnitude < 0.001f) hingeToCenter = Vector3.Cross(Vector3.up, outDir);
            Vector3 handleToTrueHingeDir = hingeToCenter.normalized;
            Vector3 trueHingeToHandleDir = -handleToTrueHingeDir;
            float doorWidth = Mathf.Max(0.85f, hingeToCenter.magnitude * 2f);

            Vector3 trueHingePos = new Vector3(
                origHingePos.x + handleToTrueHingeDir.x * doorWidth,
                leafBounds.min.y,
                origHingePos.z + handleToTrueHingeDir.z * doorWidth);

            GameObject doorProxy = CloneVisualDoorAtPivot(hingeSrc, trueHingePos, rig.transform, out MeshFilter primaryLeafMesh);

            // Compute exact player-facing surface of the wooden leaf along outDir
            float doorThickness = Mathf.Clamp(
                Mathf.Abs(leafBounds.size.x * outDir.x) + Mathf.Abs(leafBounds.size.z * outDir.z),
                0.06f, 0.16f);

            // Built-in ornate bronze handle in Door.FBX sits at ~27% from center toward the handle edge
            // with the lever at u_y ≈ 0.488 and the lower diamond escutcheon directly beneath it at u_y ≈ 0.435!
            float handleY = Mathf.Lerp(leafBounds.min.y, leafBounds.max.y, 0.488f);
            float keyholeY = Mathf.Lerp(leafBounds.min.y, leafBounds.max.y, 0.435f);
            Vector3 handleEdgeXY = new Vector3(leafBounds.center.x, 0f, leafBounds.center.z)
                                   + trueHingeToHandleDir * (doorWidth * 0.270f);
            Vector3 surfaceOffset = outDir * (doorThickness * 0.5f + 0.004f);

            Vector3 handleWorld = new Vector3(handleEdgeXY.x, handleY, handleEdgeXY.z) + surfaceOffset;
            Vector3 keyholeWorld = new Vector3(handleEdgeXY.x, keyholeY, handleEdgeXY.z) + surfaceOffset;

            // Add ONLY a subtle dark keyhole bore directly on the lower bronze diamond below the real handle (no duplicate handle!)
            BuildKeyholeBoreOnly(doorProxy != null ? doorProxy.transform : rig.transform, keyholeWorld, outDir);

            // Clone a visual-only copy of the exact key used (automatically showcases Anggota 3's custom Blender keys too).
            Transform keyPivot = null;
            if (usedKey != null)
            {
                keyPivot = CreateVisualKeyProxy(
                    usedKey,
                    doorProxy != null ? doorProxy.transform : rig.transform,
                    keyholeWorld, inDir);
            }

            // Mathematically guarantee the door proxy swings INWARD (handle edge swings cleanly away into the room).
            float targetSwing = ComputeInwardSwingAngle(doorProxy != null ? doorProxy.transform : null, primaryLeafMesh, inDir, Mathf.Abs(door.openAngle));
            Vector3 doorCenter = new Vector3(leafBounds.center.x, Mathf.Lerp(leafBounds.min.y, leafBounds.max.y, 0.48f), leafBounds.center.z);

            StartCoroutine(KeyDoorUnlockSequence(
                session, rig, doorProxy != null ? doorProxy.transform : null, keyPivot,
                doorCenter, handleWorld, keyholeWorld, outDir, inDir, trueHingeToHandleDir, targetSwing, door.audioSource));
            return true;
        }

        /// <summary>
        /// Plays the dramatic INWARD unlock &amp; seamless auto-entry cutscene for the Ritual Wing <see cref="TransitionDoor"/>
        /// right after the 4-digit mirror code is accepted on the keypad.
        /// </summary>
        public bool PlayRitualDoorUnlock(TransitionDoor door)
        {
            var player = PlayerController.Instance;
            if (!isActiveAndEnabled || IsPlaying || door == null || player == null || player.InputLocked)
                return false;

            var session = BeginCutscene();
            if (session == null)
            {
                door.CompleteArrival(player);
                return false;
            }

            StartCoroutine(RitualDoorUnlockSequence(session, door));
            return true;
        }

        // ---------- Key Door Sequence (Bedroom / Storage) ----------

        IEnumerator KeyDoorUnlockSequence(
            Session s, GameObject rig, Transform doorProxyHinge, Transform keyPivot,
            Vector3 doorCenter, Vector3 handleWorld, Vector3 keyholeWorld,
            Vector3 outDir, Vector3 inDir, Vector3 hingeToHandleDir,
            float targetSwingAngle, AudioSource doorCreakAudio)
        {
            var cam = s.Cam;
            Vector3 startPos = cam.transform.position;
            Quaternion startRot = cam.transform.rotation;
            float startFov = s.Fov;

            Quaternion hingeStartRot = doorProxyHinge != null ? doorProxyHinge.localRotation : Quaternion.identity;
            Vector3 keyBaseLocalPos = keyPivot != null ? keyPivot.localPosition : Vector3.zero;
            Quaternion keyBaseLocalRot = keyPivot != null ? keyPivot.localRotation : Quaternion.identity;
            Vector3 keyPullBackOffset = keyPivot != null && keyPivot.parent != null
                ? keyPivot.parent.InverseTransformVector(outDir * 0.16f)
                : Vector3.zero;

            // Crisp 3/4 medium close-up aimed squarely between the real bronze handle and the turning key below it
            Vector3 lockFocus = Vector3.Lerp(keyholeWorld, handleWorld, 0.42f);
            Vector3 closeDir = (outDir * 0.93f - hingeToHandleDir * 0.30f + Vector3.down * 0.04f).normalized;
            float closeDist = SafeCameraDistance(lockFocus, closeDir, 1.02f, 0.62f, rig.transform, s.Player.transform);
            Vector3 closePos = lockFocus + closeDir * closeDist;

            // Centered doorway reveal: camera backs slightly to frame the entire swinging door leaf & room interior
            Vector3 revealDir = (outDir * 0.97f - hingeToHandleDir * 0.06f + Vector3.down * 0.04f).normalized;
            float revealDist = SafeCameraDistance(doorCenter, revealDir, 1.92f, 1.10f, rig.transform, s.Player.transform);
            Vector3 revealPosA = doorCenter + revealDir * revealDist;
            Vector3 revealPosB = doorCenter + outDir * Mathf.Max(1.05f, revealDist - 0.42f) + Vector3.down * 0.04f;

            Vector3 peekTarget = doorCenter + inDir * 2.5f + Vector3.down * 0.08f;

            // Warm antique brass glint on the real handle & key + cool moody room-reveal fill inside the room
            Light lockGlint = MakeDoorLight(rig.transform, "Door_LockGlint",
                lockFocus + outDir * 0.65f - hingeToHandleDir * 0.18f + Vector3.up * 0.25f,
                new Color(1.0f, 0.84f, 0.56f), 4.2f, 0f);
            Light roomSpill = MakeDoorLight(rig.transform, "Door_RoomSpill",
                doorCenter + inDir * 1.55f + Vector3.up * 0.55f,
                new Color(0.60f, 0.74f, 0.94f), 7.5f, 0f);

            bool unlockClickPlayed = false;
            bool creakPlayed = false;
            float total = Mathf.Max(2.0f, keyDoorDuration);
            float elapsed = 0f;

            try
            {
                while (elapsed < total && !m_SkipRequested && cam != null)
                {
                    float dt = Mathf.Min(Time.deltaTime, 0.05f);
                    elapsed += dt;
                    float u = Mathf.Clamp01(elapsed / total);

                    float boxIn = Smoother(Mathf.Clamp01(u / 0.13f));
                    float boxOut = 1f - Smoother(Mathf.Clamp01((u - 0.84f) / 0.16f));
                    m_Letterbox = boxIn * boxOut;

                    // Beat 1 & 2: Key glides smoothly into keyhole below real bronze handle (0.08..0.24), then twists 90° (0.24..0.37)
                    if (keyPivot != null)
                    {
                        float insertU = Smoother(Mathf.Clamp01((u - 0.08f) / 0.16f));
                        float turnU = Smoother(Mathf.Clamp01((u - 0.24f) / 0.13f));
                        keyPivot.localPosition = Vector3.Lerp(keyBaseLocalPos + keyPullBackOffset, keyBaseLocalPos, insertU);
                        keyPivot.localRotation = keyBaseLocalRot * Quaternion.Euler(0f, 0f, -90f * turnU);
                    }

                    if (!unlockClickPlayed && u >= 0.28f)
                    {
                        unlockClickPlayed = true;
                        if (GameAudio.Bank != null && GameAudio.Bank.unlockKey != null)
                            GameAudio.PlayAt(GameAudio.Bank.unlockKey, keyholeWorld, 0.85f);
                    }

                    // Beat 3: Heavy door smoothly creaks & swings wide open INWARD from the handle side (0.39..0.81)
                    if (!creakPlayed && u >= 0.39f)
                    {
                        creakPlayed = true;
                        AudioClip creak = doorCreakAudio != null && doorCreakAudio.clip != null
                            ? doorCreakAudio.clip
                            : GameAudio.Bank != null ? GameAudio.Bank.doorOpen : null;
                        if (creak != null) GameAudio.PlayAt(creak, doorCenter, 0.78f);
                    }

                    float swingU = Smoother(Mathf.Clamp01((u - 0.38f) / 0.43f));
                    if (doorProxyHinge != null)
                        doorProxyHinge.localRotation = hingeStartRot * Quaternion.Euler(0f, targetSwingAngle * swingU, 0f);

                    // Subtle metallic lock click jolt at u = 0.29..0.40
                    float clickJolt = 0f;
                    if (u > 0.29f && u < 0.40f)
                        clickJolt = Mathf.Sin(Mathf.Clamp01((u - 0.29f) / 0.11f) * Mathf.PI) * 0.009f;

                    // Camera trajectory: FPS -> close-up on bronze handle & turning key -> centered doorway reveal -> FPS handoff
                    Vector3 camPos;
                    Vector3 lookAt;
                    float targetFov;

                    if (u < 0.38f)
                    {
                        float w = Smoother(u / 0.38f);
                        camPos = Vector3.Lerp(startPos, closePos, w);
                        lookAt = Vector3.Lerp(startPos + startRot * Vector3.forward * 2.0f, lockFocus, w);
                        targetFov = Mathf.Lerp(startFov, Mathf.Max(44f, startFov - 8f), w);
                    }
                    else if (u < 0.83f)
                    {
                        float w = Smoother((u - 0.38f) / 0.45f);
                        Vector3 arc = Vector3.Lerp(closePos, revealPosA, Smooth(Mathf.Clamp01(w * 1.15f)));
                        camPos = Vector3.Lerp(arc, revealPosB, w * w);
                        lookAt = Vector3.Lerp(lockFocus, peekTarget, w);
                        targetFov = Mathf.Lerp(Mathf.Max(44f, startFov - 8f), startFov - 2f, w);
                    }
                    else
                    {
                        float w = Smoother((u - 0.83f) / 0.17f);
                        Vector3 liveFpsPos = s.Pivot.TransformPoint(s.LocalPos);
                        Quaternion liveFpsRot = s.Pivot.rotation * s.LocalRot;
                        camPos = Vector3.Lerp(revealPosB, liveFpsPos, w);
                        Quaternion fromRot = Quaternion.LookRotation((peekTarget - revealPosB).normalized, Vector3.up);
                        cam.transform.SetPositionAndRotation(camPos, Quaternion.Slerp(fromRot, liveFpsRot, w));
                        cam.fieldOfView = Mathf.Lerp(startFov - 2f, startFov, w);

                        if (lockGlint) lockGlint.intensity = Mathf.Lerp(lockGlint.intensity, 0f, w);
                        if (roomSpill) roomSpill.intensity = Mathf.Lerp(1.85f, 0f, w);
                        yield return null;
                        continue;
                    }

                    Vector3 jitter = new Vector3(
                        (Mathf.PerlinNoise(elapsed * 28f, 1.1f) - 0.5f) * 2f * clickJolt,
                        (Mathf.PerlinNoise(3.7f, elapsed * 28f) - 0.5f) * 2f * clickJolt,
                        0f);
                    camPos += cam.transform.right * jitter.x + Vector3.up * jitter.y;

                    Vector3 lookDir = lookAt - camPos;
                    Quaternion desiredRot = lookDir.sqrMagnitude > 0.0001f
                        ? Quaternion.LookRotation(lookDir.normalized, Vector3.up)
                        : startRot;
                    cam.transform.SetPositionAndRotation(camPos, desiredRot);
                    cam.fieldOfView = targetFov;

                    if (lockGlint)
                    {
                        float glintEnvelope = Mathf.Sin(Mathf.Clamp01(u / 0.55f) * Mathf.PI);
                        lockGlint.intensity = 2.0f * glintEnvelope;
                    }
                    if (roomSpill)
                        roomSpill.intensity = 1.85f * swingU * boxOut;

                    yield return null;
                }

                // Fast smooth blend back to FPS if skipped early
                if (m_SkipRequested && cam != null)
                {
                    Vector3 fromPos = cam.transform.position;
                    Quaternion fromRot = cam.transform.rotation;
                    float fromFov = cam.fieldOfView;
                    float fromBox = m_Letterbox;
                    const float skipBlend = 0.20f;
                    for (float t = 0f; t < skipBlend; t += Time.deltaTime)
                    {
                        float w = Smoother(t / skipBlend);
                        Vector3 liveFpsPos = s.Pivot.TransformPoint(s.LocalPos);
                        Quaternion liveFpsRot = s.Pivot.rotation * s.LocalRot;
                        cam.transform.SetPositionAndRotation(
                            Vector3.Lerp(fromPos, liveFpsPos, w),
                            Quaternion.Slerp(fromRot, liveFpsRot, w));
                        cam.fieldOfView = Mathf.Lerp(fromFov, startFov, w);
                        m_Letterbox = Mathf.Lerp(fromBox, 0f, w);
                        yield return null;
                    }
                }
            }
            finally
            {
                if (rig != null) Destroy(rig);
                m_Letterbox = 0f;
                EndCutscene(s);
            }
        }

        // ---------- Ritual Wing Door INWARD Unlock + Auto-Enter Sequence ----------

        IEnumerator RitualDoorUnlockSequence(Session s, TransitionDoor door)
        {
            var cam = s.Cam;
            var player = s.Player;
            Vector3 startPos = cam.transform.position;
            Quaternion startRot = cam.transform.rotation;
            float startFov = s.Fov;

            Transform visual = door.transform.Find("Visual");
            var hiddenDoorRenderers = new List<Renderer>();

            Bounds db = ComputeMeshWorldBounds(visual != null ? visual : door.transform);
            Vector3 doorCenter = db.size.sqrMagnitude > 0.01f
                ? new Vector3(db.center.x, Mathf.Lerp(db.min.y, db.max.y, 0.48f), db.center.z)
                : door.transform.position + Vector3.up * 1.45f;

            Vector3 toPlayer = Vector3.ProjectOnPlane(player.transform.position - doorCenter, Vector3.up);
            Vector3 outDir = toPlayer.sqrMagnitude > 0.01f ? toPlayer.normalized : door.transform.forward;
            Vector3 inDir = -outDir;
            Vector3 right = Vector3.Cross(Vector3.up, outDir).normalized;

            var rig = CreateDoorCutsceneRig("Ritual Door Unlock • Cutscene");

            // Temporarily hide ONLY the solid backing wall behind Door_ToRitualWing ("Gap Wall (corridor end)")
            // so the ornate door swings genuinely INWARD into a deep 3D recessed crimson passage (restored in finally).
            var hiddenBackingWalls = HideBackingWallBehindDoor(door.transform, player.transform, db, doorCenter, outDir, inDir, right);

            // Build a pitch-black light-absorbing void enclosure behind the doorway so opening the door inward
            // reveals pure eerie darkness (seamless continuity into the real Ritual Wing corridor after the fade).
            float chamberW = Mathf.Clamp(Mathf.Abs(db.size.x * right.x) + Mathf.Abs(db.size.z * right.z), 1.35f, 2.2f);
            float chamberH = Mathf.Clamp(db.size.y, 2.5f, 4.6f);
            BuildDarkThresholdVoid(rig.transform, new Vector3(db.center.x, db.min.y, db.center.z), inDir, chamberW, chamberH);

            // Place the visual proxy hinge on the LEFT edge (opposite the built-in ornate bronze handle on the right!)
            // so the Ritual Wing door swings INWARD naturally from the handle side!
            GameObject doorProxy = null;
            MeshFilter proxyLeafMesh = null;
            if (visual != null)
            {
                // Player looks along inDir; player's LEFT is Cross(inDir, Vector3.up) = -Cross(Vector3.up, inDir) = right!
                // Wait: right = Cross(up, outDir). Since outDir = -inDir, Cross(up, -inDir) = -Cross(up, inDir) = player's LEFT!
                Vector3 playerLeftDir = Vector3.Cross(Vector3.up, outDir).normalized;
                float halfW = chamberW * 0.5f;
                Vector3 leftHingePos = new Vector3(
                    db.center.x + playerLeftDir.x * halfW,
                    db.min.y,
                    db.center.z + playerLeftDir.z * halfW);

                doorProxy = CloneVisualDoorAtPivot(visual, leftHingePos, rig.transform, out proxyLeafMesh);
                foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.enabled)
                    {
                        r.enabled = false;
                        hiddenDoorRenderers.Add(r);
                    }
                }
            }

            // Mathematically guarantee the Ritual Wing door proxy swings INWARD (handle side swings cleanly into the crimson corridor!)
            float ritualInwardAngle = ComputeInwardSwingAngle(doorProxy != null ? doorProxy.transform : null, proxyLeafMesh, inDir, 86f);

            // Clean centered hero shot -> steady glide straight through the inward-opening doorway
            float heroDist = SafeCameraDistance(doorCenter, outDir, 2.45f, 1.35f, rig.transform, player.transform);
            Vector3 heroPos = doorCenter + outDir * heroDist + Vector3.down * 0.08f;
            Vector3 pushInPos = doorCenter + inDir * 0.65f + Vector3.down * 0.02f;
            Vector3 aimDeep = doorCenter + inDir * 3.8f + Vector3.up * 0.02f;

            // Subtle crimson threshold light illuminating the inward-swinging door leaf & doorframe against pure darkness
            Light chamberCrimson = MakeDoorLight(rig.transform, "RitualDoor_ThresholdCrimson",
                doorCenter + inDir * 0.45f + Vector3.up * 0.25f,
                new Color(0.92f, 0.06f, 0.03f), 6.5f, 0f);
            Light frontRim = MakeDoorLight(rig.transform, "RitualDoor_FrontRim",
                doorCenter + outDir * 1.95f + Vector3.up * 0.85f,
                new Color(0.75f, 0.20f, 0.14f), 7.5f, 0.55f);

            GameObject emberHost = new GameObject("RitualDoor_Embers");
            emberHost.transform.SetParent(rig.transform, true);
            emberHost.transform.position = new Vector3(doorCenter.x, db.min.y + 0.18f, doorCenter.z) + inDir * 0.35f;
            bool embersSpawned = false;

            bool sealAudioPlayed = false;
            bool arrived = false;
            float total = Mathf.Max(2.2f, ritualDoorDuration);
            float elapsed = 0f;

            try
            {
                // Phase 1: Bolt unlocks -> Door swings smoothly INWARD from handle side -> push inside & fade to black
                while (elapsed < total && !m_SkipRequested && cam != null)
                {
                    float dt = Mathf.Min(Time.deltaTime, 0.05f);
                    elapsed += dt;
                    float u = Mathf.Clamp01(elapsed / total);

                    m_Letterbox = Smoother(Mathf.Clamp01(u / 0.15f));

                    if (!sealAudioPlayed && u >= 0.24f)
                    {
                        sealAudioPlayed = true;
                        if (GameAudio.Bank != null)
                        {
                            if (GameAudio.Bank.gong != null) GameAudio.Play2D(GameAudio.Bank.gong, 0.42f);
                            if (GameAudio.Bank.doorOpen != null) GameAudio.PlayAt(GameAudio.Bank.doorOpen, doorCenter, 0.85f);
                        }
                        if (!embersSpawned)
                        {
                            embersSpawned = true;
                            SpawnCrimsonEmbers(emberHost.transform);
                        }
                    }

                    // Swing the Ritual Wing door proxy smoothly INWARD (0° -> 86° from the bronze handle side!)
                    float openU = Smoother(Mathf.Clamp01((u - 0.24f) / 0.48f));
                    if (doorProxy != null)
                        doorProxy.transform.localRotation = Quaternion.Euler(0f, ritualInwardAngle * openU, 0f);

                    Vector3 camPos;
                    float fov;
                    if (u < 0.28f)
                    {
                        float w = Smoother(u / 0.28f);
                        camPos = Vector3.Lerp(startPos, heroPos, w);
                        fov = Mathf.Lerp(startFov, Mathf.Max(44f, startFov - 7f), w);
                    }
                    else
                    {
                        float w = Smoother((u - 0.28f) / 0.72f);
                        camPos = Vector3.Lerp(heroPos, pushInPos, w);
                        fov = Mathf.Lerp(Mathf.Max(44f, startFov - 7f), startFov - 1f, w);
                    }

                    // Gothic rumble shake peaking as the heavy ancient door unlatches
                    float shakeAmp = 0f;
                    float rollDeg = 0f;
                    if (u < 0.24f)
                    {
                        float build = Smoother(u / 0.24f);
                        shakeAmp = build * 0.008f;
                        rollDeg = build * 0.22f;
                    }
                    else
                    {
                        float burst = 1f - Smoother(Mathf.Clamp01((u - 0.24f) / 0.46f));
                        shakeAmp = Mathf.Lerp(0.008f, 0.042f, burst);
                        rollDeg = Mathf.Lerp(0.20f, 1.15f, burst);
                    }

                    float nx = Mathf.PerlinNoise(elapsed * 24f, 2.3f) * 2f - 1f;
                    float ny = Mathf.PerlinNoise(5.9f, elapsed * 24f) * 2f - 1f;
                    float nr = Mathf.PerlinNoise(elapsed * 16f, 8.4f) * 2f - 1f;

                    Vector3 eye = camPos + (right * nx + Vector3.up * ny) * shakeAmp;
                    Vector3 lookTarget = Vector3.Lerp(doorCenter + Vector3.up * 0.06f, aimDeep, openU);
                    Vector3 lookDir = lookTarget - eye;
                    Quaternion lookRot = lookDir.sqrMagnitude > 0.0001f
                        ? Quaternion.LookRotation(lookDir.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, nr * rollDeg)
                        : startRot;
                    cam.transform.SetPositionAndRotation(eye, lookRot);
                    cam.fieldOfView = fov;

                    float flicker = 0.90f + 0.14f * Mathf.Sin(elapsed * 17f);
                    if (chamberCrimson)
                        chamberCrimson.intensity = Mathf.Lerp(0.15f, 3.6f, openU) * flicker;
                    if (frontRim)
                        frontRim.intensity = Mathf.Lerp(0.60f, 1.75f, openU) * flicker;

                    float fadeOut = Smoother(Mathf.Clamp01((u - 0.74f) / 0.26f));
                    ScreenFader.Set(fadeOut);

                    yield return null;
                }

                ScreenFader.Set(1f);

                RestoreRenderers(hiddenDoorRenderers);
                RestoreRenderers(hiddenBackingWalls);
                if (rig != null)
                {
                    Destroy(rig);
                    rig = null;
                }

                // Teleport directly into the candle-lit Ritual Wing corridor!
                door.CompleteArrival(player);
                arrived = true;

                if (cam != null)
                {
                    cam.transform.localPosition = s.LocalPos;
                    cam.transform.localRotation = s.LocalRot;
                    cam.fieldOfView = startFov;
                }

                if (!m_SkipRequested)
                {
                    yield return new WaitForSeconds(0.26f);
                    const float fadeInTime = 0.68f;
                    for (float t = 0f; t < fadeInTime && !m_SkipRequested; t += Time.deltaTime)
                    {
                        float w = Smoother(t / fadeInTime);
                        ScreenFader.Set(1f - w);
                        m_Letterbox = 1f - w;
                        yield return null;
                    }
                }
            }
            finally
            {
                RestoreRenderers(hiddenDoorRenderers);
                RestoreRenderers(hiddenBackingWalls);
                if (rig != null) Destroy(rig);
                if (!arrived && door != null && player != null && gameObject.scene.isLoaded)
                    door.CompleteArrival(player);
                ScreenFader.Set(0f);
                m_Letterbox = 0f;
                EndCutscene(s, fadeHudIn: true);
            }
        }

        // ---------- Visual Proxy & Geometry Helpers ----------

        static GameObject CreateDoorCutsceneRig(string name)
        {
            var rig = new GameObject(name);
            var storyRoot = GameObject.Find("_Ashcombe Story");
            if (storyRoot != null) rig.transform.SetParent(storyRoot.transform, true);
            return rig;
        }

        /// <summary>Computes accurate world bounds directly from mesh vertices transformed by current Transform matrices (never stale).</summary>
        static Bounds ComputeMeshWorldBounds(Transform root)
        {
            bool any = false;
            Bounds world = default;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled || mf.sharedMesh == null) continue;
                Bounds lb = mf.sharedMesh.bounds;
                Vector3 c = lb.center;
                Vector3 e = lb.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 wp = mf.transform.TransformPoint(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                    if (!any) { world = new Bounds(wp, Vector3.zero); any = true; }
                    else world.Encapsulate(wp);
                }
            }
            return any ? world : new Bounds(root.position + Vector3.up * 1.1f, Vector3.zero);
        }

        /// <summary>
        /// Clones a 1:1 visual-only copy of <paramref name="sourceRoot"/> under an unscaled pivot placed at
        /// <paramref name="pivotWorldPos"/> (the true hinge edge opposite the built-in ornate bronze handle).
        /// </summary>
        static GameObject CloneVisualDoorAtPivot(Transform sourceRoot, Vector3 pivotWorldPos, Transform parent, out MeshFilter primaryLeafMesh)
        {
            primaryLeafMesh = null;
            var proxy = new GameObject("Door_VisualProxy");
            proxy.transform.SetParent(parent, true);
            proxy.transform.SetPositionAndRotation(pivotWorldPos, Quaternion.identity);
            proxy.transform.localScale = Vector3.one;

            foreach (var mf in sourceRoot.GetComponentsInChildren<MeshFilter>(true))
            {
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled || mf.sharedMesh == null) continue;
                var part = new GameObject(mf.name);
                part.transform.SetPositionAndRotation(mf.transform.position, mf.transform.rotation);
                part.transform.localScale = mf.transform.lossyScale;
                part.transform.SetParent(proxy.transform, true);

                var copyMf = part.AddComponent<MeshFilter>();
                copyMf.sharedMesh = mf.sharedMesh;
                var copyMr = part.AddComponent<MeshRenderer>();
                copyMr.sharedMaterials = mr.sharedMaterials;
                copyMr.shadowCastingMode = mr.shadowCastingMode;
                if (primaryLeafMesh == null) primaryLeafMesh = copyMf;
            }
            return proxy;
        }

        /// <summary>
        /// Tests ±15° on <paramref name="hinge"/> using exact <c>TransformPoint</c> math (never stale <c>Renderer.bounds</c>)
        /// and returns +<paramref name="absAngle"/> or -<paramref name="absAngle"/> so the door ALWAYS swings along <paramref name="inDir"/>.
        /// </summary>
        static float ComputeInwardSwingAngle(Transform hinge, MeshFilter leafMesh, Vector3 inDir, float absAngle)
        {
            if (hinge == null || leafMesh == null || leafMesh.sharedMesh == null) return absAngle;
            Vector3 localCenter = leafMesh.sharedMesh.bounds.center;
            Quaternion origRot = hinge.localRotation;
            Vector3 baseWorld = leafMesh.transform.TransformPoint(localCenter);

            hinge.localRotation = origRot * Quaternion.Euler(0f, 15f, 0f);
            Vector3 plusWorld = leafMesh.transform.TransformPoint(localCenter);
            hinge.localRotation = origRot;

            return Vector3.Dot(plusWorld - baseWorld, inDir) >= 0f ? absAngle : -absAngle;
        }

        /// <summary>Adds only a subtle dark keyhole bore directly below the door's own sculpted bronze handle (no extra handle).</summary>
        static void BuildKeyholeBoreOnly(Transform doorProxy, Vector3 keyholeWorld, Vector3 outDir)
        {
            var root = new GameObject("Door_KeyholeBore").transform;
            root.SetParent(doorProxy, true);
            root.position = keyholeWorld;
            root.rotation = Quaternion.LookRotation(outDir, Vector3.up);

            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material brassRing = new Material(shader) { name = "Door_KeyholeRim" };
            brassRing.SetColor("_BaseColor", new Color(0.58f, 0.44f, 0.22f));
            brassRing.SetFloat("_Metallic", 0.78f);
            brassRing.SetFloat("_Smoothness", 0.50f);

            Material darkIron = new Material(shader) { name = "Door_KeyholeCavity" };
            darkIron.SetColor("_BaseColor", new Color(0.025f, 0.02f, 0.02f));
            darkIron.SetFloat("_Metallic", 0.25f);
            darkIron.SetFloat("_Smoothness", 0.15f);

            AddFixturePart(root, PrimitiveType.Cylinder, "EscutcheonRim", new Vector3(0f, 0f, 0.004f), new Vector3(0.050f, 0.004f, 0.068f), brassRing, new Vector3(90f, 0f, 0f));
            AddFixturePart(root, PrimitiveType.Cylinder, "KeyholeTop",    new Vector3(0f, 0.009f, 0.008f), new Vector3(0.022f, 0.004f, 0.022f), darkIron, new Vector3(90f, 0f, 0f));
            AddFixturePart(root, PrimitiveType.Cube,     "KeyholeSlot",   new Vector3(0f, -0.011f, 0.008f), new Vector3(0.011f, 0.032f, 0.006f), darkIron);
        }

        static void AddFixturePart(Transform parent, PrimitiveType type, string name, Vector3 localPos, Vector3 localScale, Material mat, Vector3 localEuler = default)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localEulerAngles = localEuler;
            go.transform.localScale = localScale;
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        static Transform CreateVisualKeyProxy(KeyItem key, Transform parent, Vector3 keyholeWorld, Vector3 intoDoorDir)
        {
            var pivot = new GameObject("Key_VisualProxy").transform;
            pivot.SetParent(parent, true);
            pivot.SetPositionAndRotation(keyholeWorld, Quaternion.LookRotation(intoDoorDir, Vector3.up));

            var visual = Instantiate(key.gameObject, pivot, false);
            visual.name = "KeyMesh";
            visual.SetActive(true);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;

            foreach (var mb in visual.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb);
            foreach (var col in visual.GetComponentsInChildren<Collider>(true)) Destroy(col);
            foreach (var l in visual.GetComponentsInChildren<Light>(true)) Destroy(l.gameObject);
            foreach (var aud in visual.GetComponentsInChildren<AudioSource>(true)) Destroy(aud);
            foreach (var r in visual.GetComponentsInChildren<Renderer>(true)) r.enabled = true;

            Bounds b = ComputeMeshWorldBounds(visual.transform);
            float maxDim = Mathf.Max(b.size.x, b.size.y, b.size.z);
            if (maxDim > 0.001f)
                visual.transform.localScale *= 0.21f / maxDim;

            // Orient the key's longest axis along pivot +Z (pointing straight INTO the keyhole)
            Bounds b2 = ComputeMeshWorldBounds(visual.transform);
            Vector3 localSize = pivot.InverseTransformVector(b2.size);
            localSize = new Vector3(Mathf.Abs(localSize.x), Mathf.Abs(localSize.y), Mathf.Abs(localSize.z));
            if (localSize.x >= localSize.y && localSize.x >= localSize.z)
                visual.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            else if (localSize.y >= localSize.x && localSize.y >= localSize.z)
                visual.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            // Position so the shaft inserts into the keyhole while the bow projects cleanly toward the camera
            Bounds b3 = ComputeMeshWorldBounds(visual.transform);
            Vector3 desiredCenter = pivot.position - intoDoorDir * 0.075f;
            visual.transform.position += desiredCenter - b3.center;
            return pivot;
        }

        /// <summary>Temporarily hides ONLY the solid wall panel(s) directly behind Door_ToRitualWing so it can open inward cleanly.</summary>
        static List<Renderer> HideBackingWallBehindDoor(
            Transform doorRoot, Transform playerRoot, Bounds doorBounds,
            Vector3 doorCenter, Vector3 outDir, Vector3 inDir, Vector3 right)
        {
            var hidden = new List<Renderer>();
            float halfW = (Mathf.Abs(doorBounds.size.x * right.x) + Mathf.Abs(doorBounds.size.z * right.z)) * 0.55f;

            void TryHide(Renderer r)
            {
                if (r == null || !r.enabled || hidden.Contains(r)) return;
                if (r.transform.IsChildOf(doorRoot) || r.transform.IsChildOf(playerRoot)) return;
                string n = r.gameObject.name;
                string pn = r.transform.parent != null ? r.transform.parent.name : "";
                if (n.Contains("Post") || pn.Contains("Post") || n.Contains("Floor") || n.Contains("Ceiling")) return;
                r.enabled = false;
                hidden.Add(r);
            }

            var gapWall = GameObject.Find("Gap Wall (corridor end)");
            if (gapWall != null && Vector3.Distance(gapWall.transform.position, doorCenter) < 3.5f)
            {
                foreach (var r in gapWall.GetComponentsInChildren<Renderer>(true))
                    TryHide(r);
            }

            foreach (float yOff in new[] { -0.55f, 0f, 0.55f })
            foreach (float xOff in new[] { -0.25f, 0f, 0.25f })
            {
                Vector3 origin = doorCenter + Vector3.up * yOff + right * xOff + outDir * 0.05f;
                foreach (var hit in Physics.RaycastAll(origin, inDir, 0.90f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.transform.IsChildOf(doorRoot) || hit.transform.IsChildOf(playerRoot)) continue;
                    float lateral = Mathf.Abs(Vector3.Dot(hit.collider.bounds.center - doorCenter, right));
                    if (lateral > halfW + 0.85f) continue;
                    foreach (var r in hit.transform.GetComponentsInChildren<Renderer>(true))
                        TryHide(r);
                }
            }
            return hidden;
        }

        static void RestoreRenderers(List<Renderer> list)
        {
            if (list == null) return;
            foreach (var r in list)
                if (r != null) r.enabled = true;
            list.Clear();
        }

        /// <summary>Builds a pure pitch-black light-absorbing void box behind Door_ToRitualWing so opening inward reveals eerie darkness with zero fake geometry.</summary>
        static void BuildDarkThresholdVoid(Transform parent, Vector3 floorCenter, Vector3 inDir, float width, float height)
        {
            var chamber = new GameObject("RitualDoor_DarkVoid").transform;
            chamber.SetParent(parent, true);
            chamber.position = floorCenter + inDir * 0.08f;
            chamber.rotation = Quaternion.LookRotation(inDir, Vector3.up);

            var unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            Material voidMat = new Material(unlitShader) { name = "RitualDoor_PitchBlack" };
            voidMat.SetColor("_BaseColor", new Color(0.004f, 0.003f, 0.004f, 1f));
            voidMat.SetColor("_Color", new Color(0.004f, 0.003f, 0.004f, 1f));

            const float depth = 6.0f;
            const float wallT = 0.14f;
            float w = width + 0.80f; // ample clearance for inward-swinging door leaf, completely light-tight
            float h = height + 0.60f;

            AddFixturePart(chamber, PrimitiveType.Cube, "Void_Left",    new Vector3(-w * 0.5f - wallT * 0.5f, h * 0.5f, depth * 0.5f), new Vector3(wallT, h, depth), voidMat);
            AddFixturePart(chamber, PrimitiveType.Cube, "Void_Right",   new Vector3( w * 0.5f + wallT * 0.5f, h * 0.5f, depth * 0.5f), new Vector3(wallT, h, depth), voidMat);
            AddFixturePart(chamber, PrimitiveType.Cube, "Void_Floor",   new Vector3(0f, -0.06f, depth * 0.5f),                         new Vector3(w + wallT * 2f, 0.12f, depth), voidMat);
            AddFixturePart(chamber, PrimitiveType.Cube, "Void_Ceiling", new Vector3(0f, h + 0.06f, depth * 0.5f),                      new Vector3(w + wallT * 2f, 0.12f, depth), voidMat);
            AddFixturePart(chamber, PrimitiveType.Cube, "Void_Back",    new Vector3(0f, h * 0.5f, depth),                              new Vector3(w + wallT * 2f, h + 0.3f, 0.12f), voidMat);
        }

        static float SafeCameraDistance(Vector3 origin, Vector3 dir, float desired, float minDist, Transform ignoreA, Transform ignoreB)
        {
            float dist = desired;
            int mask = GameLayers.SightBlockerMask & ~GameLayers.PlayerMask & ~GameLayers.EnemyMask & ~GameLayers.InteractableMask;
            foreach (var hit in Physics.SphereCastAll(origin, 0.16f, dir, desired, mask, QueryTriggerInteraction.Ignore))
            {
                if (ignoreA != null && hit.transform.IsChildOf(ignoreA)) continue;
                if (ignoreB != null && hit.transform.IsChildOf(ignoreB)) continue;
                dist = Mathf.Min(dist, hit.distance - 0.16f);
            }
            return Mathf.Clamp(dist, minDist, desired);
        }

        static Light MakeDoorLight(Transform parent, string name, Vector3 pos, Color color, float range, float intensity)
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
