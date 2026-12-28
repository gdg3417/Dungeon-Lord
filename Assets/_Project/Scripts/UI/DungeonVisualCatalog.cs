using System;
using System.Linq;
using UnityEngine;

namespace DungeonBuilder.M0
{
    [Serializable]
    public sealed class DungeonContentVisual
    {
        public string CategoryId, OptionId;
        public Sprite Sprite, Triggered;
        // Height of the drawn figure in feet, or 0 for a picture that fills the space of its item.
        public float HeightFeet;
        // Where the feet stand, as a part of the drawn width, and the empty border of the picture in pixels.
        public float FootX = .5f;
        public int Padding;
    }

    // One of the pictures of a class, for example a woman or a man. Only a look: it has no name, no stats and no save.
    [Serializable]
    public sealed class DungeonAdventurerLook
    {
        public Sprite Sprite;
        public float HeightFeet = 6, FootX = .5f;
        public int Padding;
    }

    [Serializable]
    public sealed class DungeonClassVisual
    {
        public string ClassId;
        // The symbol of the class.
        public Sprite Sprite;
        public float HeightFeet = 2.6f;
        public DungeonAdventurerLook[] Looks = Array.Empty<DungeonAdventurerLook>();

        // Chosen by the fixed identity of the adventurer alone, so that it is the same all the time and after a restart.
        // The simulation and its random numbers do not take part. A missing picture gives nothing, and the symbol is shown.
        public DungeonAdventurerLook LookOf(string identity)
        {
            if (Looks == null || Looks.Length == 0 || identity == null) return null;
            uint mixed = 2166136261;
            foreach (char letter in identity) mixed = unchecked((mixed ^ letter) * 16777619);
            mixed = unchecked((mixed ^ mixed >> 16) * 2246822507); mixed = unchecked((mixed ^ mixed >> 13) * 3266489909); mixed ^= mixed >> 16;
            var look = Looks[mixed % (uint)Looks.Length];
            return look?.Sprite != null ? look : null;
        }
    }

    /// <summary>Cosmetics only. Stable identity is independent of array ordering and gameplay data.</summary>
    [CreateAssetMenu(menuName = "Dungeon Lord/Dungeon Visual Catalog")]
    public sealed class DungeonVisualCatalog : ScriptableObject
    {
        public Sprite[] RoomStone, Boundaries, SelectedEdges;
        public Sprite Corridor, Surrounding, Entrance, Terminal, Selection, Invalid, Grid, Anchor;
        public Sprite DoorwayThreshold, CorridorThreshold;
        public Sprite MonsterFallback, TrapFallback, LootFallback, ClassFallback;
        public Sprite MonsterMarker, TrapMarker, UsedTrapMarker, LootMarker;
        public Sprite DefeatedMark, BlockedMark, UsedMark, ArrowMark, TargetMark;
        public Shader Outline;
        // For every picture without an outline.
        public Material Plain;
        // How large monsters and adventurers are drawn, compared with their height in feet: a map is seen from above.
        public float FigureScale = 1;
        public DungeonContentVisual[] Contents = Array.Empty<DungeonContentVisual>();
        public DungeonClassVisual[] Classes = Array.Empty<DungeonClassVisual>();
        public DungeonContentVisual Find(string category, string option)
        {
            foreach (var value in Contents ?? Array.Empty<DungeonContentVisual>())
                if (value != null && value.CategoryId == category && value.OptionId == option && value.Sprite != null) return value;
            return null;
        }
        public DungeonClassVisual FindClass(string id)
        {
            foreach (var value in Classes ?? Array.Empty<DungeonClassVisual>())
                if (value != null && value.ClassId == id && value.Sprite != null) return value;
            return null;
        }
        public Sprite Resolve(string category, string option) => Find(category, option)?.Sprite ??
            (category == Gameplay.DungeonSpatial.CanonicalSpatialSaveContracts.TrapCategoryId ? TrapFallback :
                category == Gameplay.DungeonSpatial.CanonicalSpatialSaveContracts.LootNodeCategoryId ? LootFallback : MonsterFallback);
        public bool IsComplete => RoomStone?.Length > 0 && RoomStone.All(v=>v!=null) && Boundaries?.Length == 16 && Boundaries.All(v=>v!=null) &&
            SelectedEdges?.Length==16 && SelectedEdges.All(v=>v!=null) && Corridor != null && Surrounding != null &&
            Entrance != null && Terminal != null && Selection != null && Invalid != null && Grid != null && Anchor != null && DoorwayThreshold != null && CorridorThreshold != null &&
            MonsterFallback != null && TrapFallback != null && LootFallback != null && ClassFallback != null &&
            MonsterMarker != null && TrapMarker != null && UsedTrapMarker != null && LootMarker != null &&
            DefeatedMark != null && BlockedMark != null && UsedMark != null && ArrowMark != null && TargetMark != null && Plain != null && FigureScale > 0 && FigureScale <= 1;
    }
}
