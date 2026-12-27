#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Decimal numbers in the saves of the current game keep the bytes they had (owner decision 2026-12-25).
    public partial class H1F4RecoveryIntegrationTests
    {
        static readonly double[] AwkwardNumbers = { 457.63424281433095, 1d / 3, 0.1 + 0.2, 1e-7, 123456.78901234567, 40, 0.5, 2.0000000000000004, 1e15, 0 };

        // Every decimal field of an object gets one of the awkward numbers, and every empty array one element.
        static void Fill(object value, ref int next, int depth = 0)
        {
            foreach (var field in value.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public).OrderBy(f => f.MetadataToken))
            {
                if (field.IsInitOnly || field.IsNotSerialized || depth > 6) continue;
                var type = field.FieldType;
                if (type == typeof(double)) field.SetValue(value, AwkwardNumbers[next++ % AwkwardNumbers.Length]);
                else if (type == typeof(float)) field.SetValue(value, (float)AwkwardNumbers[next++ % AwkwardNumbers.Length]);
                else if (type == typeof(string) || type.IsPrimitive || type.IsEnum) continue;
                else if (type.IsArray)
                {
                    var element = type.GetElementType();
                    if (element != typeof(double) && element.Namespace?.StartsWith("DungeonBuilder", StringComparison.Ordinal) != true) continue;
                    var items = Array.CreateInstance(element, 1);
                    object item = element == typeof(double) ? AwkwardNumbers[next++ % AwkwardNumbers.Length] : Activator.CreateInstance(element);
                    if (element != typeof(double)) Fill(item, ref next, depth + 1);
                    items.SetValue(item, 0);
                    field.SetValue(value, items);
                }
                else if (type.IsClass && type.Namespace?.StartsWith("DungeonBuilder", StringComparison.Ordinal) == true)
                {
                    object child = field.GetValue(value) ?? Activator.CreateInstance(type);
                    Fill(child, ref next, depth + 1);
                    field.SetValue(value, child);
                }
            }
        }

        static string Masked(string text) => Regex.Replace(Regex.Replace(text, "[0-9a-f]{64}", "#"), "[0-9a-f]{32}", "@");

        // The current game (schema 23) writes the same bytes as before the own number form existed. The digests were taken from
        // the code before it (commit a3ea0749) with this same test.
        [Test]
        public void TheCurrentGameKeepsItsBytes()
        {
            const string engine = "6000.3.2f1";
            const string members = "2fa4b158c31ec0fa5677e429a5b9c486b113da34e4ae2598a62d575b2aeb5868",
                owners = "d2a1c32f0ad47ddd2e0d7a65bc2ad8c18c42a1eef6e98d7e8e9ff0b0ea553b9f",
                whole = "f74c5fa4ff9492c9894048a092d71558611cce909bac764f70b76b6c604de341";
            var results = new List<string>();

            // Every recognized member of a save, with every decimal field filled.
            var data = new SaveData();
            int next = 0;
            Fill(data, ref next);
            Assert.That(next, Is.GreaterThan(40));
            var profile = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile;
            var captured = DetachedRecognizedSaveStateSnapshot.CaptureWithMana(data, 457.63424281433095, profile);
            Assert.That(captured.IsSuccess, Is.True, captured.Reason);
            var text = new StringBuilder();
            foreach (string name in DetachedCanonicalSaveSession.RecognizedMembers(true))
                if (captured.Snapshot.TryGet(name, out var bytes)) text.Append(name).Append(':').Append(Encoding.UTF8.GetString(bytes)).Append('\n');
            StringAssert.Contains("\"ManaReserve\":" + 457.63424281433095.ToString("R", CultureInfo.InvariantCulture), text.ToString());
            // Unity's own text of this one number is not stable: the Editor ended it with 6 until 2026-12-26 and with 7 since 2026-12-27,
            // with the same code. Both read back as the same number, so both count as the same text. Every other byte is compared.
            const string unityOld = "457.63424281433096", unityNew = "457.63424281433097";
            foreach (string one in new[] { unityOld, unityNew })
                Assert.That(double.Parse(one, CultureInfo.InvariantCulture), Is.EqualTo(457.63424281433095));
            results.Add(SpatialContractSha256.Compute(Encoding.UTF8.GetBytes(text.ToString().Replace(unityNew, unityOld))));

            // The members that the game writes itself.
            var writer = new ContractJsonWriter(profile.Canonical.Serialized);
            string print = new string('a', 64);
            StructuralInvestment.Write(writer, AwkwardNumbers.Select((n, i) => new StructuralInvestmentRecord {
                StructureId = "floor.0.room." + i, ConstructionMana = n, RenovationMana = AwkwardNumbers[(i + 1) % AwkwardNumbers.Length] }).ToArray());
            PhaseFiveSaveContracts.Write(writer, new SharedBranchKnowledgeAuthority { Records = AwkwardNumbers.Where(n => n <= 1e6).Select((n, i) => new BranchKnowledgeRecord {
                FloorInstanceId = "floor.0", OptionalBranchId = "branch." + i, EdgeId = "edge." + i, TopologyFingerprint = print, TopologyKnown = true,
                IncentiveKnown = true, PerceivedIncentive = n, DangerKnown = true, PerceivedDanger = n, ConfidenceKnown = true, Confidence = 1d / 3 }).ToArray() });
            PhaseSixFloorKnowledge.Write(writer, new SharedFloorKnowledgeAuthority { Records = new[] { new FloorKnowledgeRecord { FloorInstanceId = "floor.1",
                ApplicabilityFingerprint = print, RewardKnown = true, PerceivedRewardScore = 457.63424281433095, DangerKnown = true,
                PerceivedDangerScore = 0.1 + 0.2, ConfidenceKnown = true, Confidence = 1d / 3 } } });
            MonsterContinuity.Write(writer, new MonsterContinuityState(new[] {
                new MonsterContinuityRecord("monster.0", 3, 5, false, new MonsterInvestment(457.63424281433095, 1, new[] { 1d / 3, 2.5 })) }));
            results.Add(SpatialContractSha256.Compute(writer.Finish()));

            // A whole save of the current game with a mana store that has a long number.
            var f = MonsterologyStarterRoom();
            PhaseSixA4Tests.AddContent(f, 0, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId);
            var service = OpenMonsterology(f, WithActiveMana(f, traps: true, monsterology: true));
            var live = service.LoadOrCreate("current-game-bytes", out var reason);
            Assert.That(live, Is.Not.Null, reason);
            var snapshot = DetachedRecognizedSaveStateSnapshot.CaptureWithMana(live, 57.63424281433095, f.Profile);
            var prepared = service.CanonicalSession.PrepareLiveReplacement(snapshot, live.validatedCanonicalSpatialState);
            Assert.That(prepared.IsSuccess, Is.True, prepared.Reason);
            string save = Encoding.UTF8.GetString(prepared.Update.GetBytes());
            StringAssert.Contains(57.63424281433095.ToString("R", CultureInfo.InvariantCulture), save);
            results.Add(SpatialContractSha256.Compute(Encoding.UTF8.GetBytes(Masked(save))));

            TestContext.WriteLine("PINS " + string.Join(" ", results));
            Assert.That((Application.unityVersion, string.Join(" ", results)), Is.EqualTo((engine, string.Join(" ", members, owners, whole))));
        }
    }
}
#endif
