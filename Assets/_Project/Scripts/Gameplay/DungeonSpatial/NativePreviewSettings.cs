using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>The name and the save file of the separate native preview program (native_preview.json).</summary>
    internal sealed class NativePreviewSettings
    {
        internal const string ProductionPath = "Assets/_Project/Data/Bootstrap/native_preview.json";
        internal const string InvalidReason = "native.preview.settings_invalid";

        /// <summary>A short measurement on the player's PC: frames, and the wait after an action. It has its own save.</summary>
        [Serializable]
        internal sealed class SpeedCheckSettings
        {
            public string SaveFileName, ReportFileName;
            public double Seconds, WarmUpSeconds, SecondsBetweenActions, LongFrameSeconds, PlayAheadSeconds;
            public FineRoomPurchase[] Purchases;
            public FineDraftLocation MoveTo; // Where one of the purchases moves to, and back again.

            internal bool IsValid => IsFileName(SaveFileName) && IsFileName(ReportFileName) && SaveFileName != ReportFileName &&
                Seconds > 0 && WarmUpSeconds >= 0 && SecondsBetweenActions >= 0 && LongFrameSeconds > 0 && PlayAheadSeconds > 0 && MoveTo != null &&
                Purchases?.Length > 0 && Purchases.All(item => item?.Location != null &&
                    !string.IsNullOrEmpty(item.CategoryId) && !string.IsNullOrEmpty(item.OptionId));
        }

        /// <summary>One building change after another, to end the program by force meanwhile. It has its own save.</summary>
        [Serializable]
        internal sealed class CrashCheckSettings
        {
            public string SaveFileName, JournalFileName, RoomDefinitionId, CategoryId, OptionId;
            public double SecondsBetweenChanges;
            public FineDraftLocation[] Places;

            internal bool IsValid => IsFileName(SaveFileName) && IsFileName(JournalFileName) && SaveFileName != JournalFileName &&
                SecondsBetweenChanges >= 0 && !string.IsNullOrEmpty(RoomDefinitionId) && Places?.Length > 0 &&
                !string.IsNullOrEmpty(CategoryId) && !string.IsNullOrEmpty(OptionId);
        }

        /// <summary>Compares every symbol and picture on the map with what must be there. It has its own save.</summary>
        [Serializable]
        internal sealed class PictureCheckSettings
        {
            public string SaveFileName, ReportFileName;
            public double Seconds, SecondsBetween;
            public int TimesInVisit;
            public float NearPixels, FarPixels; // How large a tile is on the screen.

            internal bool IsValid => IsFileName(SaveFileName) && IsFileName(ReportFileName) && SaveFileName != ReportFileName &&
                Seconds > 0 && SecondsBetween >= 0 && TimesInVisit > 0 && FarPixels > 0 && NearPixels > FarPixels;
        }

        [Serializable]
        private sealed class Record
        {
            public string Schema;
            public int SchemaVersion;
            public string ProductName, SaveFileName;
            public string[] UnlockedResearch;
            public double RefillMana;
            public float[] FigureScales;
            public int KnownReports;
            public SpeedCheckSettings SpeedCheck;
            public CrashCheckSettings CrashCheck;
            public PictureCheckSettings PictureCheck;
        }

        internal SpeedCheckSettings SpeedCheck { get; private set; }
        internal CrashCheckSettings CrashCheck { get; private set; }
        internal PictureCheckSettings PictureCheck { get; private set; }
        internal string ProductName { get; private set; }
        internal string SaveFileName { get; private set; }
        /// <summary>The research that a new dungeon has from the start: permits that no project grants yet, and projects whose result
        /// is to be tried without waiting. For tests only: a release build does not contain the code that uses it.</summary>
        internal string[] UnlockedResearch { get; private set; }
        /// <summary>How full the button for more mana makes the store. For play tests only, like the permits above.</summary>
        internal double RefillMana { get; private set; }
        /// <summary>The sizes of the pictures on the map that can be tried. 1 fills the space exactly and comes first. For play tests
        /// only as well.</summary>
        internal float[] FigureScales { get; private set; }
        /// <summary>How many parties have told of the dungeon when a play test makes it known. For play tests only as well.</summary>
        internal int KnownReports { get; private set; }

        internal static NativePreviewSettings Load(TextAsset asset)
        {
            Record record;
            try { record = asset == null ? null : JsonUtility.FromJson<Record>(asset.text); }
            catch (ArgumentException) { record = null; }
            if (record == null || record.Schema != "native_preview" || record.SchemaVersion != 1 ||
                string.IsNullOrWhiteSpace(record.ProductName) || !IsFileName(record.SaveFileName) ||
                record.UnlockedResearch == null || record.UnlockedResearch.Distinct().Count() != record.UnlockedResearch.Length ||
                record.UnlockedResearch.Any(id => id != FloorConstructionResearchAuthority.ResearchId && id != BasicBranchingResearchAuthority.ResearchId &&
                    id?.StartsWith("research.project.", StringComparison.Ordinal) != true) ||
                !(record.RefillMana > 0 && record.RefillMana <= double.MaxValue) ||
                record.FigureScales == null || record.FigureScales.Length == 0 || record.FigureScales[0] != 1 || record.FigureScales.Any(value => !(value >= 1 && value <= 2)) || record.KnownReports < 1 ||
                record.SpeedCheck?.IsValid != true || record.SpeedCheck.SaveFileName == record.SaveFileName ||
                record.CrashCheck?.IsValid != true || new[] { record.SaveFileName, record.SpeedCheck.SaveFileName }.Contains(record.CrashCheck.SaveFileName) ||
                record.PictureCheck?.IsValid != true || new[] { record.SaveFileName, record.SpeedCheck.SaveFileName, record.CrashCheck.SaveFileName }.Contains(record.PictureCheck.SaveFileName)) return null;
            return new NativePreviewSettings { ProductName = record.ProductName, SaveFileName = record.SaveFileName,
                UnlockedResearch = record.UnlockedResearch, RefillMana = record.RefillMana, FigureScales = record.FigureScales, KnownReports = record.KnownReports, SpeedCheck = record.SpeedCheck,
                CrashCheck = record.CrashCheck, PictureCheck = record.PictureCheck };
        }

        internal static bool IsFileName(string name) => !string.IsNullOrWhiteSpace(name) && Path.GetFileName(name) == name &&
            name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name.EndsWith(".json", StringComparison.Ordinal);
    }

    /// <summary>The first layouts that the player can choose for a new floor (fine_floor_layouts.json): one room and its
    /// route. The building rules check a layout again when the player looks at it and when it is built.</summary>
    internal static class FineFloorLayouts
    {
        internal const string ProductionPath = "Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_floor_layouts.json";

        [Serializable]
        private sealed class Record
        {
            public string Schema;
            public int SchemaVersion;
            public FineFloorLayoutIntent[] Layouts;
        }

        internal static FineFloorLayoutIntent[] Load(byte[] bytes)
        {
            Record record;
            try { record = bytes == null ? null : JsonUtility.FromJson<Record>(new UTF8Encoding(false, true).GetString(bytes)); }
            catch (ArgumentException) { record = null; }
            return record?.Schema == "fine_floor_layouts" && record.SchemaVersion == 1 && record.Layouts?.Length > 0 &&
                record.Layouts.All(layout => layout?.HasExactPayload == true) ? record.Layouts : null;
        }
    }

    /// <summary>Where the first room of a new native dungeon and its connections are built (fine_first_room.json). The
    /// building rules check it again when the player confirms the room.</summary>
    internal static class FineFirstRoom
    {
        internal const string ProductionPath = "Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_first_room.json";
        internal const string InvalidReason = "fine.first_room.invalid";

        [Serializable]
        private sealed class Record
        {
            public string Schema;
            public int SchemaVersion;
            public double StartingMana = double.NaN; // Not a number until the file gives one.
            public StructuralRouteRenovation[] Route;
        }

        internal static FineStarterIntent Load(byte[] bytes) => Load(bytes, out _);

        /// <summary>Also the mana that a new native dungeon starts with (approved starter design, workshop W1 P2).</summary>
        internal static FineStarterIntent Load(byte[] bytes, out double startingMana)
        {
            startingMana = double.NaN;
            Record record;
            try { record = bytes == null ? null : JsonUtility.FromJson<Record>(new UTF8Encoding(false, true).GetString(bytes)); }
            catch (ArgumentException) { record = null; }
            if (record == null || record.Schema != "fine_first_room" || record.SchemaVersion != 1 ||
                !Economy.StructuralEconomySnapshot.Nonnegative(record.StartingMana)) return null;
            startingMana = record.StartingMana;
            var intent = new FineStarterIntent { Route = record.Route };
            return intent.HasExactPayload ? intent.Copy() : null;
        }
    }
}
