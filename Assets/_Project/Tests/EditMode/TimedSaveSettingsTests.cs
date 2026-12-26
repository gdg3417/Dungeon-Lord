#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Timed saves (design 2026-12-22, section 4): one validated file, no defaults, nothing in a save or an identity.
    public class TimedSaveSettingsTests
    {
        static string Production => File.ReadAllText(TimedSaveSettingsLoader.ProductionPath);
        static TimedSaveSettingsLoadResult Load(string json) => TimedSaveSettingsLoader.Load(Encoding.UTF8.GetBytes(json));
        static string With(string name, int value) => Regex.Replace(Production, "\"" + name + "\":[0-9]+", "\"" + name + "\":" + value);
        static string Intervals(string rows) => Regex.Replace(Production, "\"SaveIntervals\":\\[.*?\\]", "\"SaveIntervals\":" + rows);

        [Test]
        public void ProductionTimedSaveSettingsLoadWithTheApprovedValues()
        {
            var loaded = Load(Production);
            Assert.That(loaded.IsSuccess, Is.True, loaded.Reason);
            var s = loaded.Settings;
            Assert.That(new[] { s.SaveIntervalSeconds(1), s.SaveIntervalSeconds(5), s.StepMilliseconds, s.PanelRefreshMilliseconds, s.MaximumLagMilliseconds,
                s.SaveRetrySeconds, s.MaximumUnsavedSeconds, s.ActionSaveAttempts, s.ActionRetryMilliseconds, s.ThreadStallSeconds, s.PauseWaitSeconds,
                s.QuitWaitSeconds, s.ThreadEndWaitMilliseconds, s.AwayMessageSeconds, s.AccessAttempts, s.AccessRetryMilliseconds, s.SlowSaveMilliseconds }, Is.EqualTo(new[] { 5, 5, 33, 250, 2000, 2, 30, 3, 100, 10, 4, 30, 1000, 60, 10, 100, 1500 }));
        }

        [TestCase("StepMilliseconds", 16, 250), TestCase("PanelRefreshMilliseconds", 33, 2000), TestCase("MaximumLagMilliseconds", 250, 10000)]
        [TestCase("SaveRetrySeconds", 1, 60), TestCase("MaximumUnsavedSeconds", 10, 300), TestCase("ActionSaveAttempts", 1, 5)]
        [TestCase("ActionRetryMilliseconds", 10, 1000), TestCase("ThreadStallSeconds", 2, 120), TestCase("PauseWaitSeconds", 1, 30)]
        [TestCase("QuitWaitSeconds", 2, 60), TestCase("ThreadEndWaitMilliseconds", 100, 10000)]
        [TestCase("AwayMessageSeconds", 1, 86400), TestCase("AccessAttempts", 1, 50), TestCase("AccessRetryMilliseconds", 10, 1000)]
        [TestCase("SlowSaveMilliseconds", 100, 30000)]
        public void TimedSaveSettingOutsideItsRangeIsRefusedAndItsLimitsAreAccepted(string name, int minimum, int maximum)
        {
            Assert.That(Load(With(name, minimum)).IsSuccess, Is.True);
            Assert.That(Load(With(name, maximum)).IsSuccess, Is.True);
            foreach (int value in new[] { minimum - 1, maximum + 1 })
            {
                var refused = Load(With(name, value));
                Assert.That(refused.Settings, Is.Null, name + "=" + value);
                Assert.That(refused.Reason, Is.EqualTo(TimedSaveSettingsLoader.InvalidReason));
            }
            Assert.That(Load(With(name, minimum).Replace("\"" + name + "\"", "\"" + name + "X\"")).Reason, Is.EqualTo(TimedSaveSettingsLoader.InvalidReason));
        }

        [Test]
        public void TimedSaveIntervalMayDependOnTheNumberOfActiveFloors()
        {
            var loaded = Load(Intervals("[{\"MinimumActiveFloors\":1,\"Seconds\":2},{\"MinimumActiveFloors\":3,\"Seconds\":5},{\"MinimumActiveFloors\":5,\"Seconds\":10}]"));
            Assert.That(loaded.IsSuccess, Is.True, loaded.Reason);
            CollectionAssert.AreEqual(new[] { 2, 2, 2, 5, 5, 10, 10 }, Enumerable.Range(0, 7).Select(loaded.Settings.SaveIntervalSeconds));
            foreach (string rows in new[] { "[]", "[{\"MinimumActiveFloors\":2,\"Seconds\":5}]", "[{\"MinimumActiveFloors\":1,\"Seconds\":0}]",
                "[{\"MinimumActiveFloors\":1,\"Seconds\":61}]", "[{\"MinimumActiveFloors\":1,\"Seconds\":5},{\"MinimumActiveFloors\":1,\"Seconds\":6}]",
                "[{\"MinimumActiveFloors\":1,\"Seconds\":16}]", // More than half of the longest unsaved play.
                "[" + string.Join(",", Enumerable.Range(1, 9).Select(i => "{\"MinimumActiveFloors\":" + i + ",\"Seconds\":5}")) + "]" })
                Assert.That(Load(Intervals(rows)).Reason, Is.EqualTo(TimedSaveSettingsLoader.InvalidReason), rows);
        }

        [Test]
        public void TimedSaveSettingsAreRefusedWithAStableReasonWhenMissingOrMalformed()
        {
            Assert.That(TimedSaveSettingsLoader.Load((byte[])null).Reason, Is.EqualTo(TimedSaveSettingsLoader.MissingReason));
            Assert.That(TimedSaveSettingsLoader.Load(new byte[0]).Reason, Is.EqualTo(TimedSaveSettingsLoader.MissingReason));
            foreach (string json in new[] { "{}\n", Production.TrimEnd('\n'), Production + "\n", Production.Replace("\n", "\r\n"), "\uFEFF" + Production,
                With("SchemaVersion", 2), Production.Replace("timed_save", "other"), Production.Replace("33,", "33.5,") })
                Assert.That(Load(json).Reason, Is.EqualTo(TimedSaveSettingsLoader.InvalidReason), json);
        }
    }
}
#endif
