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

        [Serializable]
        private sealed class Record
        {
            public string Schema;
            public int SchemaVersion;
            public string ProductName, SaveFileName;
            public double StartingMana = double.NaN; // Not a number until the file gives one.
            public SpeedCheckSettings SpeedCheck;
        }

        internal SpeedCheckSettings SpeedCheck { get; private set; }
        internal string ProductName { get; private set; }
        internal string SaveFileName { get; private set; }
        /// <summary>The mana of a new dungeon in the preview. The normal game keeps the value of the shared price file.</summary>
        internal double StartingMana { get; private set; }

        internal static NativePreviewSettings Load(TextAsset asset)
        {
            Record record;
            try { record = asset == null ? null : JsonUtility.FromJson<Record>(asset.text); }
            catch (ArgumentException) { record = null; }
            if (record == null || record.Schema != "native_preview" || record.SchemaVersion != 1 ||
                string.IsNullOrWhiteSpace(record.ProductName) || !IsFileName(record.SaveFileName) ||
                !Economy.StructuralEconomySnapshot.Nonnegative(record.StartingMana) ||
                record.SpeedCheck?.IsValid != true || record.SpeedCheck.SaveFileName == record.SaveFileName) return null;
            return new NativePreviewSettings { ProductName = record.ProductName, SaveFileName = record.SaveFileName,
                StartingMana = record.StartingMana, SpeedCheck = record.SpeedCheck };
        }

        internal static bool IsFileName(string name) => !string.IsNullOrWhiteSpace(name) && Path.GetFileName(name) == name &&
            name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name.EndsWith(".json", StringComparison.Ordinal);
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
            public StructuralRouteRenovation[] Route;
        }

        internal static FineStarterIntent Load(byte[] bytes)
        {
            Record record;
            try { record = bytes == null ? null : JsonUtility.FromJson<Record>(new UTF8Encoding(false, true).GetString(bytes)); }
            catch (ArgumentException) { record = null; }
            if (record == null || record.Schema != "fine_first_room" || record.SchemaVersion != 1) return null;
            var intent = new FineStarterIntent { Route = record.Route };
            return intent.HasExactPayload ? intent.Copy() : null;
        }
    }
}
