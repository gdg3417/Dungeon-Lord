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
        // Native retention (2026-12-16), carried follow-up 3 and the transitional replay limitation:
        // both refusals are stable reasons with localized player text, not a generic invalid result.
        [Test]
        public void NativeRetentionReasonsAreStableAndLocalized()
        {
            string table = File.ReadAllText("Assets/_Project/Data/Bootstrap/string_table_en.json");
            foreach (string key in new[] { DungeonRunReplay.Retired, DetachedCanonicalWriteAuthority.RetentionCapacityReason, DungeonRunReplay.Missing })
                Assert.That(Regex.IsMatch(table, "\"key\"\\s*:\\s*\"" + Regex.Escape(key) + "\"\\s*,\\s*\"text\"\\s*:\\s*\"[^\"]+\""), Is.True, key);
            Assert.That(DungeonRunReplay.Retired, Is.EqualTo("ui.dungeon.replay.retired"));
            Assert.That(DetachedCanonicalWriteAuthority.RetentionCapacityReason, Is.EqualTo("ui.living.retention_capacity"));

            var map = typeof(DetachedCanonicalWriteAuthority).GetMethod("NativeReason", BindingFlags.NonPublic | BindingFlags.Static);
            string Reason(Exception error) => (string)map.Invoke(null, new object[] { error, "fallback" });
            Assert.That(Reason(new InvalidOperationException("fine.foreground.work_exhausted")),
                Is.EqualTo(DetachedCanonicalWriteAuthority.RetentionCapacityReason));
            Assert.That(Reason(new InvalidDataException(FineForegroundReference.CapacityReason)),
                Is.EqualTo(DetachedCanonicalWriteAuthority.RetentionCapacityReason));
            Assert.That(Reason(new InvalidOperationException("fine.foreground.other")), Is.EqualTo("fallback"));
            Assert.That(Reason(new InvalidDataException("fine.foreground.reference_invalid")), Is.EqualTo("fallback"));
            Assert.That(Reason(new ArgumentException("fine.foreground.work_exhausted")), Is.EqualTo("fallback"));
        }
    }
}
#endif
