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

        [Serializable]
        private sealed class Record
        {
            public string Schema;
            public int SchemaVersion;
            public string ProductName, SaveFileName;
            public double EndAfterSavedSeconds;
            public string[] UnlockedResearch;
            public SpeedCheckSettings SpeedCheck;
            public CrashCheckSettings CrashCheck;
        }

        internal SpeedCheckSettings SpeedCheck { get; private set; }
        internal CrashCheckSettings CrashCheck { get; private set; }
        internal string ProductName { get; private set; }
        internal string SaveFileName { get; private set; }
        /// <summary>How long the program may still need to go away after everything is saved, before Windows ends it.</summary>
        internal double EndAfterSavedSeconds { get; private set; }
        /// <summary>The permits that a new dungeon has from the start, because no research project grants them yet. For tests
        /// only: a release build does not contain the code that uses it.</summary>
        internal string[] UnlockedResearch { get; private set; }

        internal static NativePreviewSettings Load(TextAsset asset)
        {
            Record record;
            try { record = asset == null ? null : JsonUtility.FromJson<Record>(asset.text); }
            catch (ArgumentException) { record = null; }
            if (record == null || record.Schema != "native_preview" || record.SchemaVersion != 1 ||
                string.IsNullOrWhiteSpace(record.ProductName) || !IsFileName(record.SaveFileName) ||
                !(record.EndAfterSavedSeconds >= 1 && record.EndAfterSavedSeconds <= 60) ||
                record.UnlockedResearch == null || record.UnlockedResearch.Distinct().Count() != record.UnlockedResearch.Length ||
                record.UnlockedResearch.Any(id => id != FloorConstructionResearchAuthority.ResearchId && id != BasicBranchingResearchAuthority.ResearchId) ||
                record.SpeedCheck?.IsValid != true || record.SpeedCheck.SaveFileName == record.SaveFileName ||
                record.CrashCheck?.IsValid != true || new[] { record.SaveFileName, record.SpeedCheck.SaveFileName }.Contains(record.CrashCheck.SaveFileName)) return null;
            return new NativePreviewSettings { ProductName = record.ProductName, SaveFileName = record.SaveFileName,
                EndAfterSavedSeconds = record.EndAfterSavedSeconds, UnlockedResearch = record.UnlockedResearch, SpeedCheck = record.SpeedCheck,
                CrashCheck = record.CrashCheck };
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
