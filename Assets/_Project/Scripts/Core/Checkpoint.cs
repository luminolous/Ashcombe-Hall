using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Ashcombe.AI;
using Ashcombe.Player;
using Ashcombe.World;
using UnityEngine;

namespace Ashcombe.Core
{
    /// <summary>
    /// Checkpoints follow the Effigy (owner's rule, 2026-10-20): none before it wakes (death = start over), one when
    /// it wakes, one when it grows stronger. A checkpoint keeps the story progress (notes, keys, opened doors, puzzle
    /// flags, the Book) and the Effigy's timeline; the player comes back in the Foyer with full health, the other
    /// enemies back on their rounds. Survives the scene reload in memory for this play session.
    /// </summary>
    public static class Checkpoint
    {
        public class Snapshot
        {
            public GameState.Data state;
            public List<string> keys = new List<string>();
            public string keySlot;
            /// <summary>Bag items other than keys (batteries, Eleanor's card), by collect id.</summary>
            public List<string> bag = new List<string>();
            /// <summary>Flashlight battery, -1 = not found yet.</summary>
            public float flashlight = -1f;
            public float effigyElapsed;
            public bool effigyAwake;
            public bool effigyEmpowered;
            public List<string> litCandles = new List<string>();
            public string label;
        }

        static Snapshot s_Saved;
        static bool s_RestorePending;

        public static bool Has => s_Saved != null;
        public static string Label => s_Saved?.label;
        public static bool Restoring { get; private set; }

        /// <summary>Hooked up by <see cref="GameState"/>: the Effigy's beats save automatically.</summary>
        internal static void Watch()
        {
            EffigyAwakener.Awakened -= OnAwakened;
            EffigyAwakener.Awakened += OnAwakened;
            EffigyAwakener.Empowered -= OnEmpowered;
            EffigyAwakener.Empowered += OnEmpowered;
        }

        static void OnAwakened(EffigyAwakener a) => Save("The Effigy has woken");
        static void OnEmpowered(EffigyAwakener a) => Save("The Effigy grows stronger");

        public static void Save(string label)
        {
            if (Restoring || !GameState.Exists) return;
            if (!GameDifficulty.Profile.checkpoints) return; // Hardcore: death means starting over
            var snap = new Snapshot { state = GameState.Instance.Capture(), label = label };
            var player = PlayerController.Instance;
            if (player != null)
            {
                var inv = PlayerInventory.Of(player.gameObject);
                snap.keys.AddRange(inv.Keys);
                snap.keySlot = inv.KeySlot != null ? inv.KeySlot.keyId : null;
                foreach (var item in inv.Bag)
                    if (!(item is KeyItem)) snap.bag.Add(item.CollectId);
                var light = PlayerFlashlight.Of(player.gameObject);
                snap.flashlight = light.Owned ? light.Charge : -1f;
            }
            foreach (var c in Object.FindObjectsByType<CandleLight>(FindObjectsSortMode.None))
                if (c.IsLit) snap.litCandles.Add(c.SaveId);
            var awakener = Object.FindAnyObjectByType<EffigyAwakener>();
            if (awakener != null)
            {
                snap.effigyElapsed = awakener.Elapsed;
                snap.effigyAwake = awakener.IsAwake;
                snap.effigyEmpowered = awakener.IsEmpowered;
            }
            s_Saved = snap;
            GameState.ShowToast("Checkpoint");
            Debug.Log($"[Ashcombe] Checkpoint: {label}.");
        }

        /// <summary>Game over → Retry. With a checkpoint the next scene load restores it; without, a fresh start.</summary>
        public static void Retry()
        {
            SceneFlow.PendingOpeningCutscene = false;
            s_RestorePending = s_Saved != null;
            PlayerCaughtHandler.ReloadActiveScene();
        }

        public static void Clear()
        {
            s_Saved = null;
            s_RestorePending = false;
        }

        internal static void ApplyPendingRestore(GameState state)
        {
            Watch();
            if (!s_RestorePending || s_Saved == null) return;
            s_RestorePending = false;
            state.StartCoroutine(Restore(state, s_Saved));
        }

        // A frame later, so every other Start (Effigy timer, doors, confined eyes) has run first.
        static IEnumerator Restore(GameState state, Snapshot snap)
        {
            yield return null;
            Restoring = true;
            try
            {
                state.Apply(snap.state);

                foreach (var c in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None).OfType<ICollectible>())
                    if (state.IsCollected(c.CollectId)) ((MonoBehaviour)c).gameObject.SetActive(false);

                foreach (var door in Object.FindObjectsByType<Door>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (!state.IsDoorUnlocked(door.name)) continue;
                    door.Unlock();
                    if (door.vanishOnUnlock) door.gameObject.SetActive(false);
                }

                foreach (var door in Object.FindObjectsByType<TransitionDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (state.IsDoorUnlocked(door.name)) door.Unlock();

                var player = PlayerController.Instance;
                if (player != null)
                {
                    var inventory = PlayerInventory.Of(player.gameObject);
                    foreach (var k in snap.keys) inventory.AddKey(k);
                    if (!string.IsNullOrEmpty(snap.keySlot)) inventory.EquipKey(snap.keySlot);

                    var all = Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                    if (snap.flashlight >= 0f)
                    {
                        var pickup = all.OfType<FlashlightPickup>().FirstOrDefault();
                        if (pickup != null) PlayerFlashlight.Of(player.gameObject).Give(pickup, snap.flashlight);
                    }
                    foreach (var id in snap.bag)
                    {
                        var item = all.OfType<IBagItem>().FirstOrDefault(i => i.CollectId == id);
                        if (item != null) inventory.PutInBag(item, quiet: true);
                    }
                }

                foreach (var c in Object.FindObjectsByType<CandleLight>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    c.RestoreLit(snap.litCandles.Contains(c.SaveId));

                var awakener = Object.FindAnyObjectByType<EffigyAwakener>();
                if (awakener != null) awakener.RestoreTimeline(snap.effigyElapsed, snap.effigyAwake, snap.effigyEmpowered);

                // With the Book, the way out starts at the Ritual Wing door (owner): not back in the Foyer.
                if (player != null && state.HasBook)
                {
                    var arrival = BookRespawn();
                    if (arrival != null) player.Teleport(arrival.position, arrival.rotation);
                }
            }
            finally
            {
                Restoring = false;
            }
            GameState.ShowToast($"Checkpoint — {snap.label}");
        }

        /// <summary>Where the wing's way back lands in the house: in front of the Ritual Wing door.</summary>
        public static Transform BookRespawn()
        {
            foreach (var door in Object.FindObjectsByType<TransitionDoor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (door.name == "Door_ReturnToHall" && door.destination != null) return door.destination;
            return null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Saved = null;
            s_RestorePending = false;
            Restoring = false;
        }
    }
}
