#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // The own form of decimal numbers in native saves (owner decision 2026-12-25).
    public sealed class SaveNumberTests
    {
        // Expected texts come from Python 3, which rounds exactly and shares no code with the game.
        [TestCase("407C9A25DBCB1464", "457.63424281433095")]
        [TestCase("0000000000000000", "0")]
        [TestCase("8000000000000000", "-0")]
        [TestCase("3FB999999999999A", "0.1")]
        [TestCase("3FD5555555555555", "0.33333333333333331")]
        [TestCase("3FD3333333333334", "0.30000000000000004")]
        [TestCase("C004000000000000", "-2.5")]
        [TestCase("4044000000000000", "40")]
        [TestCase("430C6BF526340000", "1e15")]
        [TestCase("430C6BF52633FFFF", "999999999999999.88")]
        [TestCase("3EE4F8B588E368F1", "0.00001")]
        [TestCase("4340000000000000", "9.007199254740992e15")]
        [TestCase("7FEFFFFFFFFFFFFF", "1.7976931348623157e308")]
        [TestCase("0010000000000000", "2.2250738585072014e-308")]
        [TestCase("000FFFFFFFFFFFFF", "2.2250738585072009e-308")]
        [TestCase("0000000000000001", "4.94065645841247e-324")]
        [TestCase("0000000000000003", "1.48219693752374e-323")]
        [TestCase("4480F0CF064DD592", "1e22")]
        [TestCase("44B52D02C7E14AF6", "1e23")]
        [TestCase("3FF0000000000001", "1.0000000000000002")]
        public void AFixedNumberHasExactlyThisText(string bits, string text)
        {
            double value = BitConverter.Int64BitsToDouble(long.Parse(bits, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
            string written = SaveNumber.Write(value);
            Assert.That(written, Is.EqualTo(text));
            Assert.That(BitConverter.DoubleToInt64Bits(SaveNumber.Read(written)), Is.EqualTo(BitConverter.DoubleToInt64Bits(value)));
        }

        // The number that the Editor and the Windows build wrote with different digits (step 10).
        [Test]
        public void TheTextsThatDifferedAreOneNumberWithOneText()
        {
            foreach (string text in new[] { "457.63424281433096", "457.63424281433097", "457.63424281433095" })
                Assert.That(SaveNumber.Canonical(text), Is.EqualTo("457.63424281433095"));
            Assert.That(SaveNumber.IsCanonical("457.63424281433096"), Is.False);
        }

        // The same generator and the same rules in Python give this digest over 200,000 texts: half of them any bit pattern,
        // half in the range of the game.
        [Test]
        public void RandomNumbersHaveTheTextThatPythonExpectsAndReadBackExactly()
        {
            const string expected = "aad94e8c3df79237c0a7d75f12e9821d100684d763a681b5ffe2ea58b1fa5e71";
            using var sha = SHA256.Create();
            int refused = 0;
            foreach (var (value, _) in Numbers(200000))
            {
                string text = "refused";
                if (double.IsNaN(value) || double.IsInfinity(value))
                {
                    refused++;
                    Assert.Throws<InvalidDataException>(() => SaveNumber.Write(value));
                }
                else
                {
                    text = SaveNumber.Write(value);
                    if (BitConverter.DoubleToInt64Bits(SaveNumber.Read(text)) != BitConverter.DoubleToInt64Bits(value)) Assert.Fail(text);
                }
                byte[] line = Encoding.ASCII.GetBytes(text + "\n");
                sha.TransformBlock(line, 0, line.Length, null, 0);
            }
            sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            Assert.That(refused, Is.GreaterThan(0));
            Assert.That(BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant(), Is.EqualTo(expected));
        }

        // Halfway between two numbers and just beside it, in both directions.
        [TestCase("9007199254740993", 9007199254740992d)]
        [TestCase("9007199254740993.0000000000000000000000000000001", 9007199254740994d)]
        [TestCase("9007199254740992.9999999999999999999999999999999", 9007199254740992d)]
        [TestCase("9007199254740995", 9007199254740996d)]
        [TestCase("2.4703282292062327e-324", 0d)]
        [TestCase("2.4703282292062328e-324", double.Epsilon)]
        [TestCase("1.7976931348623158e308", double.MaxValue)]
        [TestCase("1E+2", 100d)]
        [TestCase("0.1e1", 1d)]
        [TestCase("1e-999", 0d)]
        public void ReadingTakesTheNearestNumber(string text, double value) =>
            Assert.That(BitConverter.DoubleToInt64Bits(SaveNumber.Read(text)), Is.EqualTo(BitConverter.DoubleToInt64Bits(value)));

        [TestCase("")] [TestCase(null)] [TestCase("-")] [TestCase(".5")] [TestCase("5.")] [TestCase("01")] [TestCase("1e")] [TestCase("1e+")]
        [TestCase("+1")] [TestCase("1,5")] [TestCase(" 1")] [TestCase("NaN")] [TestCase("Infinity")] [TestCase("1e309")] [TestCase("1.7976931348623159e308")]
        [TestCase("1e99999999999")] [TestCase("0x10")] [TestCase("\u0661")]
        public void AnythingElseIsRefused(string text) => Assert.That(SaveNumber.TryRead(text, out _), Is.False);

        [Test]
        public void WholeNumbersStayAsTheyAreAndEveryOtherFormIsReplaced()
        {
            foreach (string whole in new[] { "0", "-5", "9007199254740993", "9223372036854775807", "-9223372036854775808", "18446744073709551615" })
                Assert.That((SaveNumber.Canonical(whole), SaveNumber.IsCanonical(whole)), Is.EqualTo((whole, true)));
            foreach (var (text, form) in new[] { ("40.0", "40"), ("1E+2", "100"), ("1e2", "100"), ("0.50", "0.5"), ("1000000000000000.0", "1e15"), ("-0.0", "-0") })
                Assert.That((SaveNumber.Canonical(text), SaveNumber.IsCanonical(text)), Is.EqualTo((form, false)));
        }

        // Neither the language of the PC nor its number signs matter.
        [Test]
        public void TheLanguageOfThePcChangesNothing()
        {
            var before = Thread.CurrentThread.CurrentCulture;
            try
            {
                foreach (string name in new[] { "de-DE", "fr-FR", "ar-SA", "tr-TR", "en-US" })
                {
                    var culture = (CultureInfo)CultureInfo.GetCultureInfo(name).Clone();
                    culture.NumberFormat.NegativeSign = "~"; culture.NumberFormat.NumberDecimalSeparator = ",";
                    Thread.CurrentThread.CurrentCulture = culture;
                    Assert.That(SaveNumber.Write(-457.63424281433095), Is.EqualTo("-457.63424281433095"), name);
                    Assert.That(SaveNumber.Write(-1.5e-9), Is.EqualTo("-1.5e-9"), name);
                    Assert.That(SaveNumber.Write(-12), Is.EqualTo("-12"), name);
                    Assert.That(SaveNumber.Read("-1.5e-9"), Is.EqualTo(-1.5e-9), name);
                    Assert.That(SaveNumber.IsCanonical("-12"), Is.True, name);
                }
            }
            finally { Thread.CurrentThread.CurrentCulture = before; }
        }

        [Serializable] private struct Pair { public double A; public float B; }
        [Serializable] private sealed class Holder
        {
            public double Value; public float Single; public double[] Many; public List<Pair> Pairs; public Pair Inside; public Holder[] Children;
            public string Text; public long Whole;
        }

        // Unity supplies the names and the order. The numbers come from the object.
        [Test]
        public void AnObjectIsWrittenAndReadWithItsOwnNumbers()
        {
            var numbers = Numbers(4000).Select(n => n.Value).Where(v => !double.IsNaN(v) && !double.IsInfinity(v)).ToArray();
            var value = new Holder { Value = 457.63424281433095, Single = 0.1f, Many = numbers, Text = "1.50 \"x\" \u00e4", Whole = long.MaxValue,
                Pairs = numbers.Select(n => new Pair { A = n, B = 1.1f }).ToList(), Inside = new Pair { A = 1d / 3 },
                Children = new[] { new Holder { Value = 1e-7, Children = Array.Empty<Holder>(), Many = new double[1], Pairs = new List<Pair>() } } };
            string text = SaveJson.Write(value);
            StringAssert.StartsWith("{\"Value\":457.63424281433095,\"Single\":0.10000000149011612,\"Many\":[", text);
            var again = SaveJson.Read<Holder>(text);
            CollectionAssert.AreEqual(numbers.Select(BitConverter.DoubleToInt64Bits), again.Many.Select(BitConverter.DoubleToInt64Bits));
            CollectionAssert.AreEqual(numbers.Select(BitConverter.DoubleToInt64Bits), again.Pairs.Select(p => BitConverter.DoubleToInt64Bits(p.A)));
            Assert.That((again.Inside.A, again.Children[0].Value, again.Single, again.Pairs[1].B, again.Text, again.Whole),
                Is.EqualTo((1d / 3, 1e-7, 0.1f, 1.1f, value.Text, long.MaxValue)));
            Assert.That(SaveJson.Write(again), Is.EqualTo(text));

            // How often Unity's own text differs, and whether Unity reads its own text back exactly.
            var unity = JsonUtility.FromJson<Holder>(JsonUtility.ToJson(value));
            TestContext.WriteLine($"UNITY own text reads back changed: {numbers.Where((n, i) => BitConverter.DoubleToInt64Bits(unity.Many[i]) != BitConverter.DoubleToInt64Bits(n)).Count()} of {numbers.Length}");
            int digits = 0, r = 0, total = 0;
            foreach (double n in numbers.Where(n => Math.Abs(n) >= 1e-4 && Math.Abs(n) < 1e15))
            {
                total++;
                string own = SaveNumber.Write(n), theirs = JsonUtility.ToJson(new Pair { A = n }).Split(':')[1].Split(',')[0];
                if (theirs != own && theirs != own + ".0") digits++;
                if (n.ToString("R", CultureInfo.InvariantCulture) != own) r++;
            }
            TestContext.WriteLine($"UNITY other digits: {digits}, .NET R other digits: {r}, of {total}");
        }

        // The two calculations that both games share read decimal amounts through the own text since 2026-12-25. This is
        // how they read them before.
        private static bool AmountBefore(double value, out decimal amount) =>
            decimal.TryParse(value.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out amount) &&
            amount >= 0 && (double)amount == value && (value != 0 || BitConverter.DoubleToInt64Bits(value) == 0);

        private static decimal? CombatBefore(double value, decimal min, decimal max)
        {
            if (!double.IsFinite(value) || value < (double)min || value > (double)max) return null;
            decimal result = decimal.Parse(value.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
            return decimal.Round(result, 6) != result ? (decimal?)null : result;
        }

        [Test]
        public void TheCurrentGameCalculatesAsBefore()
        {
            string Compare(double value)
            {
                bool before = AmountBefore(value, out decimal old), now = MonsterInvestment.TryAmount(value, out decimal amount);
                return before != now ? before ? "refused now" : "accepted now" : before && (old != amount || (double)old != (double)amount) ? "other amount" : null;
            }
            // Every number of the settings, whole or not.
            var numbers = Regex.Matches(string.Join("\n", Directory.GetFiles("Assets/_Project/Resources", "*.json", SearchOption.AllDirectories)
                .Concat(Directory.GetFiles("Assets/_Project/Data", "*.json", SearchOption.AllDirectories)).Select(File.ReadAllText)), @"(?<=[\[,:]\s*)-?\d+(\.\d+)?([eE][-+]?\d+)?(?=\s*[,\]}])")
                .Cast<Match>().Select(m => double.Parse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture)).Distinct().ToArray();
            var other = numbers.Where(n => Compare(n) != null).ToArray();
            TestContext.WriteLine($"SHARED settings {numbers.Length} different numbers, {numbers.Count(n => n != Math.Floor(n))} not whole, other result {other.Length}: {string.Join(" ", other.Take(20).Select(SaveNumber.Write))}");
            Assert.That(numbers.Length, Is.GreaterThan(200));
            Assert.That(other, Is.Empty);
            // Every price of the current game is a whole number, so every payment and refund before its last division is one too.
            for (int i = 0; i <= 1000000; i++) if (Compare(i) != null) Assert.Fail(i.ToString(CultureInfo.InvariantCulture));
            var random = new System.Random(20261225);
            var examples = new List<string>();
            foreach (int decimals in new[] { 1, 2, 3, 4, 5, 6 })
                foreach (double most in new[] { 1000d, 1000000d })
                {
                    var kinds = new Dictionary<string, int>();
                    double unit = Math.Pow(10, decimals);
                    for (int i = 0; i < 100000; i++)
                    {
                        double value = Math.Floor(random.NextDouble() * most * unit) / unit;
                        string kind = Compare(value);
                        if (kind == null) continue;
                        kinds[kind] = kinds.TryGetValue(kind, out int n) ? n + 1 : 1;
                        if (examples.Count < 8) { AmountBefore(value, out decimal old); examples.Add(SaveNumber.Write(value) + " was " + old + " " + kind); }
                    }
                    // From four decimals on, the text of .NET sometimes missed the last digit. No amount is refused that was accepted.
                    if (decimals <= 3) Assert.That(kinds, Is.Empty, decimals.ToString(CultureInfo.InvariantCulture));
                    Assert.That(kinds.ContainsKey("refused now"), Is.False);
                    TestContext.WriteLine($"SHARED {decimals} decimals up to {most}: {string.Join(", ", kinds.Select(k => k.Value + " " + k.Key))}");
                }
            var free = new Dictionary<string, int>();
            for (int i = 0; i < 100000; i++) { string kind = Compare(random.NextDouble() * 1000); if (kind != null) free[kind] = free.TryGetValue(kind, out int n) ? n + 1 : 1; }
            Assert.That(free.ContainsKey("refused now"), Is.False);
            TestContext.WriteLine($"SHARED any amount up to 1000: {string.Join(", ", free.Select(k => k.Value + " " + k.Key))}");
            TestContext.WriteLine("SHARED " + string.Join(" | ", examples));

            // The fight values: the private reader itself, with every number of its file and with random ones.
            var reader = typeof(DungeonBuilder.M0.Gameplay.RunSimulation.ActualLevelCombatRules).GetMethod("Number", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            decimal? Combat(double value, decimal min, decimal max)
            { try { return (decimal)reader.Invoke(null, new object[] { value, min, max }); } catch (System.Reflection.TargetInvocationException) { return null; } }
            var fight = Regex.Matches(File.ReadAllText("Assets/_Project/Resources/actual_level_combat.json"), @"(?<=[\[,:]\s*)-?\d+(\.\d+)?(?=\s*[,\]}])")
                .Cast<Match>().Select(m => double.Parse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture)).Distinct().ToArray();
            Assert.That(fight.Length, Is.GreaterThan(100));
            foreach (double value in fight) Assert.That(Combat(value, -1, 500), Is.EqualTo(CombatBefore(value, -1, 500)), SaveNumber.Write(value));
            int combat = 0;
            for (int i = 0; i < 100000; i++) { double value = Math.Floor(random.NextDouble() * 5e8) / 1e6; if (Combat(value, 0, 500) != CombatBefore(value, 0, 500)) combat++; }
            TestContext.WriteLine($"SHARED random fight values with six decimals: other result {combat} of 100000");
        }

        // Prices and combat values become exact decimal amounts through the own text, in both games. Every value that
        // was accepted as a payment still is, and an amount with up to six decimals is exactly that amount. The text of .NET missed that for
        // some amounts, because Mono does not read every number back exactly: 91092.728744 became 91092.728743999993.
        [Test]
        public void AmountsAreExact()
        {
            bool Before(double value) => decimal.TryParse(value.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float,
                CultureInfo.InvariantCulture, out decimal amount) && amount >= 0 && (double)amount == value &&
                (value != 0 || BitConverter.DoubleToInt64Bits(value) == 0);
            int more = 0, texts = 0, reads = 0, unity = 0, count = 0;
            foreach (var (any, _) in Numbers(100000))
            {
                bool now = MonsterInvestment.TryAmount(any, out _);
                if (any >= 1e-9 && any < 1e15) Assert.That(now, Is.True, SaveNumber.Write(any));
                if (any < 0) Assert.That(now, Is.False);
                if (Before(any) && !now && any >= 1e-9) Assert.Fail(SaveNumber.Write(any));
                if (now && !Before(any)) more++;
                long units = (BitConverter.DoubleToInt64Bits(any) & long.MaxValue) % 100000000000L;
                double value = (double)units / 1000000;
                Assert.That(MonsterInvestment.TryAmount(value, out decimal amount), Is.True);
                if (amount != units / 1000000m) Assert.Fail(SaveNumber.Write(value));
                string text = SaveNumber.Write(value);
                count++;
                if (value.ToString("R", CultureInfo.InvariantCulture) != text) texts++;
                if (double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture) != value) reads++;
                if (JsonUtility.FromJson<Pair>("{\"A\":" + text + "}").A != value) unity++;
            }
            TestContext.WriteLine($"accepted now but not before {more}; six decimals, of {count}: .NET other text {texts}, .NET reads another number {reads}, Unity reads another number {unity}");
        }

        // Nothing that a draft or a receipt stores can hold a decimal number.
        [Test]
        public void DraftsHoldNoDecimalNumbers()
        {
            foreach (var type in new[] { typeof(DungeonDraftCandidate), typeof(DungeonDraftCommitRecord), typeof(DungeonDraftJournal), typeof(DungeonDraftCommand),
                typeof(FineRoomContentIntent), typeof(FineRoomCustodyIntent), typeof(FineRoomRosterIntent), typeof(FineBuildingIntent),
                typeof(FineStarterIntent), typeof(FineFloorLayoutIntent) })
                Assert.That(SaveJson.HasDecimals(type), Is.False, type.Name);
            Assert.That(SaveJson.HasDecimals(typeof(SaveData)), Is.True);
        }

        // Every place in the game's code that turns a decimal number into text, or an object into Unity's text, is known.
        // A new one fails here: a native save must use SaveNumber or SaveJson. Change a count only after checking that.
        [Test]
        public void EveryOtherWayToWriteANumberIsKnown()
        {
            var formats = new Regex("ToString\\(\"[EFGNPRefgnpr][0-9]*\"|JsonUtility\\.ToJson\\(|EditorJsonUtility|JsonConvert");
            var found = new SortedDictionary<string, int>(StringComparer.Ordinal);
            string root = Path.Combine(Application.dataPath, "_Project/Scripts");
            foreach (string file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                int count = formats.Matches(File.ReadAllText(file)).Cast<Match>().Count(m => m.Value != "ToString(\"N\"");
                if (count > 0) found[file.Substring(root.Length + 1).Replace('\\', '/')] = count;
            }
            string actual = string.Join("\n", found.Select(pair => pair.Key + " " + pair.Value));
            TestContext.WriteLine(actual);
            Assert.That(actual, Is.EqualTo(KnownPlaces.Replace("\r\n", "\n").Trim()));
            // The files that only native play uses, and the shared ones that write its saves.
            foreach (string file in new[] { "SaveNumber.cs", "FineRecordStore.cs", "FineRootRecords.cs", "FineRuntimeCodec.cs", "FineNativeBootstrap.cs",
                "FineNativeBootstrap.Timed.cs", "FineDetachedForeground.cs", "FineDetachedForeground.OccupiedRoot.cs", "FineDetachedForeground.Running.cs",
                "FineNativeRoomContent.cs", "FineForegroundReference.cs", "FineAcceptedInputReceipt.cs", "MonsterContinuity.cs", "TrapApparatusState.cs",
                "PhaseFiveSaveContracts.cs", "PhaseSixFloorKnowledge.cs", "StructuralInvestment.cs", "CanonicalSpatialSaveSerializer.cs" })
            {
                Assert.That(File.Exists(Path.Combine(root, "Gameplay/DungeonSpatial", file)), Is.True, file);
                Assert.That(found.ContainsKey("Gameplay/DungeonSpatial/" + file), Is.False, file);
            }
        }

        private const string KnownPlaces = @"
Core/GameRoot.ForegroundSmoke.cs 5
Core/GameRoot.Native.cs 1
Core/H2PlayerQualification.cs 3
Core/NativePreviewCrashCheck.cs 1
Core/NativePreviewSpeedCheck.cs 1
Economy/CanonicalOfflinePassiveManaService.cs 1
Gameplay/DungeonSpatial/DetachedCanonicalSaveSession.cs 2
Gameplay/DungeonSpatial/DetachedCanonicalWriteAuthority.cs 1
Gameplay/DungeonSpatial/DetachedCompleteSaveContract.cs 2
Gameplay/DungeonSpatial/DetachedSpatialMigrationPreparation.cs 3
Gameplay/DungeonSpatial/DungeonDraftFormat.cs 2
Gameplay/DungeonSpatial/DurableSettlementHistory.cs 3
Gameplay/DungeonSpatial/FileDungeonDraftStore.cs 1
Gameplay/DungeonSpatial/FineDungeonDraftFormat.cs 10
Gameplay/DungeonSpatial/FloorLifecycleAuthority.cs 9
Gameplay/DungeonSpatial/LivingDungeonForeground.cs 1
Gameplay/DungeonSpatial/LivingDungeonOutcomeConsequences.cs 4
Gameplay/DungeonSpatial/LivingDungeonScheduling.cs 4
Gameplay/DungeonSpatial/NativeCanonicalSaveCreator.cs 2
Gameplay/DungeonSpatial/ProductionSpatialGeneratedSet.cs 1
Gameplay/DungeonSpatial/RecoveryRuntimeInputs.cs 11
Gameplay/DungeonSpatial/RoomContentPositionMigrationProfiles.cs 5
Gameplay/DungeonSpatial/RoomContentSpatialOccupancyAuthority.cs 1
Gameplay/DungeonSpatial/SaveJson.cs 1
Gameplay/DungeonSpatial/SpatialContentValidation.cs 1
Gameplay/DungeonSpatial/SpatialLayoutCompatibilityProfiles.cs 5
Gameplay/DungeonSpatial/SpatialMigrationContractPrimitives.cs 1
Gameplay/DungeonSpatial/StructuralContentRemovalPolicyAuthority.cs 1
Gameplay/DungeonSpatial/TransactionalDungeonDraft.cs 5
Gameplay/DungeonSpatial/TransactionalDungeonDraftContent.cs 3
Gameplay/RunSimulation/ActiveFloorRunSnapshot.cs 1
Gameplay/RunSimulation/RunSimulationService.Execution.cs 4
Gameplay/RunSimulation/RunSimulationService.cs 3
Gameplay/RunSimulation/RunStartCapture.cs 4
Services/SaveService.cs 4
UI/ProductionDungeonController.cs 2
UI/ProductionDungeonNative.cs 1
UI/ProductionDungeonNativePlacing.cs 2
UI/ProductionDungeonNativeTrouble.cs 1
";

        internal static IEnumerable<(double Value, int Index)> Numbers(int count)
        {
            ulong x = 20261225;
            for (int i = 0; i < count; i++)
            {
                x += 0x9E3779B97F4A7C15UL;
                ulong z = x;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                z ^= z >> 31;
                if (i % 2 == 1) z = z & ~(0x7ffUL << 52) | (1003 + (z >> 52 & 63)) << 52;
                yield return (BitConverter.Int64BitsToDouble(unchecked((long)z)), i);
            }
        }
    }
}
#endif
