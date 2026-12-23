#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public partial class H1F4RecoveryIntegrationTests
    {
        // Native saves keep reports and Analysis of finished runs, not their detailed playback (owner decision 2026-12-22).
        // The player is told so with localized text, not that evidence is missing.
        [Test]
        public void NativeReplayReasonsAreStableAndLocalized()
        {
            string table = File.ReadAllText("Assets/_Project/Data/Bootstrap/string_table_en.json");
            foreach (string key in new[] { DungeonRunReplay.Retired, DungeonRunReplay.Missing })
                Assert.That(Regex.IsMatch(table, "\"key\"\\s*:\\s*\"" + Regex.Escape(key) + "\"\\s*,\\s*\"text\"\\s*:\\s*\"[^\"]+\""), Is.True, key);
            Assert.That(DungeonRunReplay.Retired, Is.EqualTo("ui.dungeon.replay.retired"));
        }
    }
}
#endif
