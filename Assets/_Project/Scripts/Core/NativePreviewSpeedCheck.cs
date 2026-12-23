#if UNITY_EDITOR || DUNGEON_LORD_NATIVE_PREVIEW
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine;

namespace DungeonBuilder.M0
{
    /// <summary>
    /// The speed check of the native preview (native_preview.json, started with -speedCheck). It plays its own small dungeon
    /// with the real screens, writes frames per second, the longest frame and the wait after an action to a report beside
    /// its save, and closes the program.
    /// </summary>
    internal sealed class NativePreviewSpeedCheck : MonoBehaviour
    {
        internal const string Argument = "-speedCheck";

        [Serializable]
        internal sealed class Report
        {
            public string Result, Processor, Graphics, Resolution;
            public int DisplayHertz, VSync, Frames, LongFrames, AutomaticSaves, FinishedRuns, ActionsRefused;
            public double MeasuredSeconds, PausedSeconds, FramesPerSecond, MedianFrameMs, LongestFrameMs, LongestFrameAtSeconds;
            // While adventurers are inside, a floor cannot be changed yet. This shows how often that is.
            public double VisitedSeconds, LongestEmptySeconds;
            public string[] Refusals;
            public double[] ActionWaitMs;
            public double MedianActionWaitMs, LongestActionWaitMs, PlayAheadSeconds;
            public string[] PlayAhead; // Fingerprints that the Editor must reproduce from the same save.
        }

        private readonly List<double> frames = new List<double>(), waits = new List<double>();
        private NativePreviewSettings.SpeedCheckSettings settings;
        private GameRoot root;
        private bool measuring;
        private const double GiveUpFactor = 3d; // A check that hangs still ends and reports.
        private double started, paused, total, longest, longestAt;
        private double visited, empty, longestEmpty;
        private readonly SortedDictionary<string, int> refusals = new SortedDictionary<string, int>(StringComparer.Ordinal);

        internal void Begin(GameRoot owner, NativePreviewSettings.SpeedCheckSettings check)
        {
            root = owner; settings = check;
            StartCoroutine(Check());
        }

        private FineLiveDungeon Live => root.Native.Live;

        private void Update()
        {
            if (!measuring) return;
            if (Time.realtimeSinceStartupAsDouble - started > settings.Seconds * GiveUpFactor) { Finish("not finished in time"); return; }
            double frame = Time.unscaledDeltaTime;
            if (Live.Status != FineLiveDungeon.State.Running) { paused += frame; return; }
            if (frame > longest) { longest = frame; longestAt = total; }
            total += frame;
            frames.Add(frame);
            if (Live.Latest.OccupiedFloors?.Count > 0) { visited += frame; empty = 0; }
            else { empty += frame; longestEmpty = Math.Max(longestEmpty, empty); }
        }

        private IEnumerator Check()
        {
            yield return new WaitForSecondsRealtime((float)settings.WarmUpSeconds);
            string failure = null;
            measuring = true;
            started = Time.realtimeSinceStartupAsDouble;
            if (root.Native.IsNew)
            {
                yield return Act(() => root.Native.BuildFirstRoom(), action => failure = action.State.ToString() + " " + action.Reason);
                var floor = Live.Latest.Runtime.validatedCanonicalSpatialState.Floors.FirstOrDefault();
                foreach (var item in settings.Purchases) item.Location.RoomInstanceId = floor?.Layout.Rooms.Single().RoomInstanceId;
                if (failure == null) yield return Change(floor.FloorInstanceId, settings.Purchases.Select(item =>
                    new FineRoomContentIntent { Purchases = new[] { item } }).ToArray(), reason => failure = reason);
            }
            string moved = null;
            FineDraftLocation home = null;
            while (failure == null && Time.realtimeSinceStartupAsDouble - started < settings.Seconds)
            {
                yield return new WaitForSecondsRealtime((float)settings.SecondsBetweenActions);
                var item = moved == null ? Live.Latest.Placements.Last() : Live.Latest.Placements.Single(value => value.AssignmentId == moved);
                moved = item.AssignmentId;
                FineDraftLocation At(int x, int y) => new FineDraftLocation { RoomInstanceId = item.RoomInstanceId, Segment = -1, X = x, Y = y };
                var source = At(item.Local.X, item.Local.Y);
                bool away = source.X == settings.MoveTo.X && source.Y == settings.MoveTo.Y;
                // In a dungeon from an earlier check the item can already be away. Its way back is a bought place that is free.
                home = home ?? (!away ? source : settings.Purchases.Select(value => At(value.Location.X, value.Location.Y)).First(place =>
                    !Live.Latest.Placements.Any(value => value.RoomInstanceId == place.RoomInstanceId && value.Local.X == place.X && value.Local.Y == place.Y)));
                // While adventurers are inside, the floor cannot be changed yet. That is counted and tried again.
                yield return Change(item.FloorInstanceId, new[] { new FineRoomContentIntent { Moves = new[] { new FineDraftReposition {
                    FloorInstanceId = item.FloorInstanceId, AssignmentId = item.AssignmentId, Source = source,
                    Destination = away ? home : At(settings.MoveTo.X, settings.MoveTo.Y) } } } }, reason => refusals[reason] = refusals.TryGetValue(reason, out int count) ? count + 1 : 1);
            }
            Finish(failure);
        }

        private void Finish(string failure)
        {
            measuring = false;
            StopAllCoroutines();
            Write(failure);
            NativePreviewQuit.End(failure == null ? 0 : 1);
        }

        private IEnumerator Act(Func<FineLiveDungeon.PlayerAction> request, Action<FineLiveDungeon.PlayerAction> notDone)
        {
            double asked = Time.realtimeSinceStartupAsDouble;
            var action = request();
            while (!Live.Settled(action)) yield return null;
            if (action.State == FineLiveDungeon.ActionState.Done) waits.Add((Time.realtimeSinceStartupAsDouble - asked) * 1000d);
            else notDone(action);
        }

        private IEnumerator Change(string floor, FineRoomContentIntent[] changes, Action<string> notDone)
        {
            var editor = root.Native.OpenRoomEditor();
            foreach (var change in changes)
            {
                change.FloorInstanceId = floor; change.PriceIdentity = editor.PriceIdentity;
                bool asked = editor.Preview(change);
                while (editor.Calculating) { yield return null; editor.Poll(); }
                if (!asked || !editor.Accept()) { string reason = editor.Reason; editor.Discard(); notDone(reason ?? "not accepted"); yield break; }
            }
            string refusal = null;
            yield return Act(() => editor.Save(new GateEvaluationInput(RestrictedActionType.Purchase, root.IsOnline, root.VerificationPending)),
                action => refusal = action.Reason ?? action.State.ToString());
            if (refusal == null) yield break;
            editor.ResumeAfterFailure(); editor.Discard();
            notDone(refusal);
        }

        private void Write(string failure)
        {
            double Median(IEnumerable<double> values) { var sorted = values.OrderBy(value => value).ToArray(); return sorted.Length == 0 ? 0 : (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2; }
            var report = new Report {
                Result = failure ?? (Live.Stopped == FineLiveDungeon.StopReason.None ? "Done" : Live.Stopped.ToString()),
                Processor = SystemInfo.processorType, Graphics = SystemInfo.graphicsDeviceName, Resolution = Screen.width + " x " + Screen.height,
                DisplayHertz = (int)Math.Round(Screen.currentResolution.refreshRateRatio.value), VSync = QualitySettings.vSyncCount,
                Frames = frames.Count, LongFrames = frames.Count(value => value > settings.LongFrameSeconds), AutomaticSaves = Live.AutomaticSaves,
                FinishedRuns = (int)Math.Max(0, (root.Save.runHistory?.NextRunSequence ?? 1) - 1), ActionsRefused = refusals.Values.Sum(),
                VisitedSeconds = visited, LongestEmptySeconds = longestEmpty, Refusals = refusals.Select(item => item.Value + " x " + item.Key).ToArray(),
                MeasuredSeconds = total, PausedSeconds = paused, FramesPerSecond = total > 0 ? frames.Count / total : 0,
                MedianFrameMs = Median(frames) * 1000d, LongestFrameMs = longest * 1000d, LongestFrameAtSeconds = longestAt,
                ActionWaitMs = waits.ToArray(), MedianActionWaitMs = Median(waits), LongestActionWaitMs = waits.DefaultIfEmpty(0).Max()
            };
            report.PlayAheadSeconds = settings.PlayAheadSeconds;
            string folder = Path.GetDirectoryName(root.Native.SavePath);
            report.PlayAhead = root.CloseAndPlayAhead(settings.PlayAheadSeconds);
            File.WriteAllText(Path.Combine(folder, settings.ReportFileName), JsonUtility.ToJson(report, true));
        }
    }
}
#endif
