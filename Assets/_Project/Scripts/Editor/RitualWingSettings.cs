using System.Collections.Generic;
using UnityEngine;

namespace Ashcombe.Editor
{
    /// <summary>
    /// Layout for the generated Ritual Wing (long candle corridor + Ritual Room), placed far from the
    /// main map in the same scene and reached through a <see cref="World.TransitionDoor"/>.
    /// Cells are 1 m, matching the tutorial's modular walls. Edit, then Ashcombe → Ritual Wing → Rebuild.
    /// </summary>
    [CreateAssetMenu(menuName = "Ashcombe/Ritual Wing Settings")]
    public class RitualWingSettings : ScriptableObject
    {
        [Header("Placement")]
        [Tooltip("World position of grid cell (0,0). Far from the main map so the two never meet.")]
        public Vector3 origin = new Vector3(150f, 0f, 0f);
        [Tooltip("Uniform scale of the whole wing (matches the 1.5x player). Cells stay 1 unit in the layout below.")]
        public float scale = 1.5f;

        [Header("Layout (1 m cells, x → east, y → north)")]
        [Tooltip("Corridor pieces. Overlapping/adjacent rects merge; walls are generated on the outline.")]
        public List<RectInt> corridor = new List<RectInt>
        {
            new RectInt(0, 0, 3, 21),   // north, 21 m
            new RectInt(0, 18, 14, 3),  // turn east, 14 m
            new RectInt(11, 21, 3, 8),  // turn north again, 8 m
        };
        public RectInt ritualRoom = new RectInt(8, 29, 9, 9);
        [Tooltip("Cell where the player arrives (facing north). Its south edge gets the return door.")]
        public Vector2Int arrivalCell = new Vector2Int(1, 0);

        [Header("Candles")]
        [Tooltip("Distance between proximity candles along the corridor, alternating sides.")]
        public float candleSpacing = 3.5f;
        public float candleLightRange = 4f;
        public float candleLightIntensity = 2f;
        [Tooltip("Proximity candles in a ring around the sigil circle.")]
        public int ritualRingCandles = 7;

        [Header("Materials")]
        public Material corridorFloor;
        public Material ritualFloor;
        public Material ceiling;
        [Tooltip("Optional: replaces the tutorial wallpaper on corridor walls.")]
        public Material corridorWallOverride;
        [Tooltip("Optional: replaces the tutorial wallpaper on Ritual Room walls.")]
        public Material ritualWallOverride;
        public Material sigilMaterial;
        public Material altarMaterial;
        [Tooltip("Metres per texture repeat on floor and ceiling tiles.")]
        public float floorTextureMeters = 2f;

        [Tooltip("Seed for picking wall variants.")]
        public int seed = 1893;
    }
}
