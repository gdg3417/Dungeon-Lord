using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Timed saves for the native dungeon (design 2026-12-22, section 4). Tuning only: these values are never
    // written to a save and are not an input of any identity or rules hash, so changing one needs no code, save
    // format or migration change.
    public sealed class TimedSaveSettings
    {
        private readonly (int Floors, int Seconds)[] intervals;

        internal TimedSaveSettings((int Floors, int Seconds)[] intervals, int[] values)
        {
            this.intervals = intervals;
            StepMilliseconds = values[0]; PanelRefreshMilliseconds = values[1]; MaximumLagMilliseconds = values[2];
            SaveRetrySeconds = values[3]; MaximumUnsavedSeconds = values[4]; ActionSaveAttempts = values[5];
            ActionRetryMilliseconds = values[6]; ThreadStallSeconds = values[7]; PauseWaitSeconds = values[8];
            QuitWaitSeconds = values[9]; ThreadEndWaitMilliseconds = values[10];
            AwayMessageSeconds = values[11]; AccessAttempts = values[12]; AccessRetryMilliseconds = values[13];
            SlowSaveMilliseconds = values[14];
        }

        public int StepMilliseconds { get; }
        public int PanelRefreshMilliseconds { get; }
        public int MaximumLagMilliseconds { get; }
        public int SaveRetrySeconds { get; }
        public int MaximumUnsavedSeconds { get; }
        public int ActionSaveAttempts { get; }
        public int ActionRetryMilliseconds { get; }
        public int ThreadStallSeconds { get; }
        public int PauseWaitSeconds { get; }
        public int QuitWaitSeconds { get; }
        public int ThreadEndWaitMilliseconds { get; }
        /// <summary>From how long an absence the player is told what happened meanwhile.</summary>
        public int AwayMessageSeconds { get; }
        /// <summary>How often the game tries to change a file that Windows does not release, while a save is opened.</summary>
        public int AccessAttempts { get; }
        public int AccessRetryMilliseconds { get; }
        /// <summary>From how long a save the player is told that the game is still saving.</summary>
        public int SlowSaveMilliseconds { get; }

        /// <summary>The seconds between automatic saves for a dungeon with this many active floors.</summary>
        public int SaveIntervalSeconds(int activeFloors)
        {
            int seconds = intervals[0].Seconds;
            foreach (var row in intervals) if (row.Floors <= activeFloors) seconds = row.Seconds;
            return seconds;
        }
    }

    public readonly struct TimedSaveSettingsLoadResult
    {
        internal TimedSaveSettingsLoadResult(TimedSaveSettings settings, string reason) { Settings = settings; Reason = reason; }
        public TimedSaveSettings Settings { get; }
        public string Reason { get; }
        public bool IsSuccess => Settings != null;
    }

    /// <summary>Strict loader for <c>timed_save.json</c>. Any deviation is refused; nothing is defaulted.</summary>
    public static class TimedSaveSettingsLoader
    {
        public const string ProductionPath = "Assets/_Project/Data/Production/Save/timed_save.json";
        public const string MissingReason = "save.timed.settings.missing";
        public const string InvalidReason = "save.timed.settings.invalid";
        private const int MaximumIntervals = 8;

        private static readonly string[] IntervalFields = { "MinimumActiveFloors", "Seconds" };
        // The allowed range of each value, in file order after SaveIntervals (design, section 4).
        private static readonly (string Name, int Minimum, int Maximum)[] Values =
        {
            ("StepMilliseconds", 16, 250), ("PanelRefreshMilliseconds", 33, 2000), ("MaximumLagMilliseconds", 250, 10000),
            ("SaveRetrySeconds", 1, 60), ("MaximumUnsavedSeconds", 10, 300), ("ActionSaveAttempts", 1, 5),
            ("ActionRetryMilliseconds", 10, 1000), ("ThreadStallSeconds", 2, 120), ("PauseWaitSeconds", 1, 30),
            ("QuitWaitSeconds", 2, 60), ("ThreadEndWaitMilliseconds", 100, 10000),
            ("AwayMessageSeconds", 1, 86400), ("AccessAttempts", 1, 50), ("AccessRetryMilliseconds", 10, 1000),
            ("SlowSaveMilliseconds", 100, 30000)
        };

        public static TimedSaveSettingsLoadResult Load(TextAsset asset) => asset == null ? Failure(MissingReason) : Load(asset.bytes);

        public static TimedSaveSettingsLoadResult Load(byte[] framedBytes)
        {
            if (framedBytes == null || framedBytes.Length == 0) return Failure(MissingReason);
            // Exactly one terminal LF; BOM and CR are refused (the framing of the other save limit files).
            if (framedBytes.Length < 2 || framedBytes[framedBytes.Length - 1] != (byte)'\n' ||
                framedBytes[framedBytes.Length - 2] == (byte)'\n' || Array.IndexOf(framedBytes, (byte)'\r') >= 0 || framedBytes[0] == 0xef)
                return Failure(InvalidReason);
            var bytes = new byte[framedBytes.Length - 1];
            Buffer.BlockCopy(framedBytes, 0, bytes, 0, bytes.Length);
            // These limits bound only the parsing of this small file.
            var parse = new SpatialSerializedInputLimits(8192, 128, 32, 2048, 8);
            var issues = new SpatialIssueCollector(parse.MaximumDiagnostics);
            var fields = new List<string> { "Schema", "SchemaVersion", "SaveIntervals" };
            foreach (var value in Values) fields.Add(value.Name);
            if (!ContractJson.TryParse(bytes, parse, issues, out ContractJsonNode root) ||
                !ContractJson.ValidateShape(root, fields.ToArray(), issues) ||
                !ContractJson.String(root.Fields[0].Value, out string schema) || schema != "timed_save" ||
                !ContractJson.Int(root.Fields[1].Value, out int version) || version != 1)
                return Failure(InvalidReason);
            ContractJsonNode rows = root.Fields[2].Value;
            if (rows.Kind != ContractJsonKind.Array || rows.Items.Count < 1 || rows.Items.Count > MaximumIntervals) return Failure(InvalidReason);
            var intervals = new (int Floors, int Seconds)[rows.Items.Count];
            int longest = 0;
            for (int i = 0; i < intervals.Length; i++)
            {
                if (!ContractJson.ValidateShape(rows.Items[i], IntervalFields, issues) ||
                    !ContractJson.Int(rows.Items[i].Fields[0].Value, out int floors) || !ContractJson.Int(rows.Items[i].Fields[1].Value, out int seconds) ||
                    seconds < 1 || seconds > 60 || (i == 0 ? floors != 1 : floors <= intervals[i - 1].Floors)) return Failure(InvalidReason);
                intervals[i] = (floors, seconds);
                longest = Math.Max(longest, seconds);
            }
            var values = new int[Values.Length];
            for (int i = 0; i < values.Length; i++)
                if (!ContractJson.Int(root.Fields[i + 3].Value, out values[i]) || values[i] < Values[i].Minimum || values[i] > Values[i].Maximum)
                    return Failure(InvalidReason);
            var settings = new TimedSaveSettings(intervals, values);
            return settings.MaximumUnsavedSeconds < 2 * longest ? Failure(InvalidReason) : new TimedSaveSettingsLoadResult(settings, null);
        }

        private static TimedSaveSettingsLoadResult Failure(string reason) => new TimedSaveSettingsLoadResult(null, reason);
    }
}
