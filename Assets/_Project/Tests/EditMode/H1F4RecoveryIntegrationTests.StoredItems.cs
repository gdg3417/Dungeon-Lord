#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Step 10 (owner decision 2026-12-21, option A). Native play has no cap on stored items below the save's total
    // spatial record cap, so every state up to that cap must be storable as a root. These saves fill the fullest
    // two-floor layout today's native commands can build, then fill storage to the cap through real purchases and
    // withdrawals, and measure every record kind, the manifest, the closure and the document.
    public partial class H1F4RecoveryIntegrationTests
    {
        // Where a root publication's time goes, from the operations the production code performs on the file system.
        // The phases follow revision 3, section 3.1. Measurement only: nothing here is a threshold.
        sealed class BoundaryTrace : IDisposable
        {
            readonly RecordingFileSystem files;
            readonly string save;
            readonly Stopwatch watch = Stopwatch.StartNew();
            readonly List<(string Operation, string Path, double Begin, double End)> events = new List<(string, string, double, double)>();
            double started;
            internal double TotalMs;

            internal BoundaryTrace(RecordingFileSystem value, string path)
            {
                files = value; save = path;
                files.Timed = (operation, at, starting) =>
                {
                    double now = watch.Elapsed.TotalMilliseconds;
                    if (starting) started = now; else events.Add((operation, at, started, now));
                };
            }

            public void Dispose() { files.Timed = null; TotalMs = watch.Elapsed.TotalMilliseconds; }

            internal (string Phase, double Ms)[] Phases(int closureRecords)
            {
                bool Store(string path) => path.IndexOf(FineStorePaths.DirectorySuffix, StringComparison.Ordinal) >= 0;
                bool Mutation(string operation) => operation != "read";
                int commit = events.FindIndex(e => e.Operation == "atomic replacement" && e.Path == save);
                int probe = events.FindIndex(e => e.Operation == "directory flush");
                int firstWrite = events.FindIndex(e => e.Operation == "durable write" && Store(e.Path));
                Assert.That(probe >= 0 && firstWrite > probe && commit > firstWrite, Is.True, "Probe, record writes, then the document commit.");
                int lastWrite = events.FindLastIndex(commit, e => Mutation(e.Operation) && Store(e.Path));
                int stage = events.FindIndex(lastWrite + 1, e => Mutation(e.Operation));
                var reads = events.Skip(lastWrite + 1).Take(stage - lastWrite - 1).Where(e => e.Operation == "read" && Store(e.Path)).ToArray();
                Assert.That(reads.Length, Is.GreaterThanOrEqualTo(closureRecords), "Every record of the closure is read back from disk before the commit.");
                double reread = reads[closureRecords - 1].End;
                int retire = events.FindIndex(commit + 1, e => Mutation(e.Operation) && e.Operation != "directory flush");
                int lastRetire = events.FindLastIndex(e => Mutation(e.Operation) && !Store(e.Path));
                double retireBegin = retire < 0 ? events[commit].End : events[retire].Begin, retireEnd = Math.Max(retireBegin, events[lastRetire].End);
                return new[] {
                    ("candidate closure and probe", events[probe].End),
                    ("head check and sweep", events[firstWrite].Begin - events[probe].End),
                    ("record writes", events[lastWrite].End - events[firstWrite].Begin),
                    ("re-read and hash", reread - events[lastWrite].End),
                    ("candidate validation before staging", events[stage].Begin - reread),
                    ("stage and replace", events[commit].End - events[stage].Begin),
                    ("validated readback", retireBegin - events[commit].End),
                    ("retirement", retireEnd - retireBegin),
                    ("cleanup and new lease", TotalMs - retireEnd)
                };
            }
        }

        static string Describe(OccupiedRootBench.TransitionReport report) => $"verificationMs={report.ValidationMs:F0} publishMs={report.PublishMs:F0} " +
            string.Join(" ", report.Boundary.Phases(report.Store.Records.Count).Select(p => $"[{p.Phase}]={p.Ms:F1}"));

        sealed class StorageFill
        {
            internal readonly OccupiedRootBench Bench;
            internal int Edits;
            internal string RefusedReason;
            internal int Cap => Bench.Profile.Canonical.Spatial.MaximumRecords;
            internal StorageFill(OccupiedRootBench bench) { Bench = bench; }

            DetachedCanonicalSpatialSaveState Spatial => Bench.Live.Validation.State;
            internal FineNativeRoomContent.Placement[] Placements =>
                Bench.Live.Validation.FinePublication.RoomPlacements?.ToArray() ?? Array.Empty<FineNativeRoomContent.Placement>();
            internal int Stored => Spatial.LifecycleAndOwnership.ReturnedContents.Length;
            internal int Active => Placements.Count(p => !p.InCustody);

            // Every purchase site of a floor: the room's full budget, three traps in each long corridor. Corridor loot
            // needs a dead-end branch, which no native command can build yet.
            internal FineRoomPurchase[] Sites(string floorId, bool rooms = true, bool corridors = true, string category = null)
            {
                var floor = Spatial.Floors.Single(f => f.FloorInstanceId == floorId);
                var room = floor.Layout.Rooms.Single();
                bool large = room.RoomDefinitionId == "spatial.room.large_chamber";
                int right = large ? 23 : 18, top = large ? 28 : 18;
                var sites = new List<FineRoomPurchase>();
                void Room(string kind, string option, int x, int y) => sites.Add(new FineRoomPurchase { CategoryId = kind, OptionId = option,
                    Location = new FineDraftLocation { RoomInstanceId = room.RoomInstanceId, Segment = -1, X = x, Y = y } });
                const string monster = MvpDungeonPlacementIds.MonsterCategoryId, trap = MvpDungeonPlacementIds.TrapCategoryId, loot = MvpDungeonPlacementIds.LootNodeCategoryId;
                if (rooms)
                {
                    foreach (var (x, y) in large ? new[] { (0, 0), (right, 0), (0, top), (right, top) } : new[] { (0, 0), (right, top) })
                        Room(monster, MvpDungeonPlacementIds.GoblinOptionId, x, y);
                    foreach (var (x, y) in large ? new[] { (0, 7), (right, 7), (0, 21), (right, 21) } : new[] { (right, 0), (0, top) })
                        Room(trap, MvpDungeonPlacementIds.ChillingSigilOptionId, x, y);
                    foreach (var (x, y) in large ? new[] { (0, 12), (right, 12), (0, 16), (right, 16) } : new[] { (0, 9), (right, 9) })
                        Room(loot, MvpDungeonPlacementIds.HiddenCacheOptionId, x, y);
                }
                if (corridors)
                {
                    var projection = new FineFloorProjection(floor, Bench.Fixture.Production.Catalog,
                        new SpatialValidationWorkloadLimits(Bench.Profile.Canonical.Spatial.MaximumMaterializedTiles), Array.Empty<FineCell>());
                    foreach (var edge in floor.Layout.Edges)
                        foreach (int segment in new[] { 0, 2, 4 })
                            sites.Add(new FineRoomPurchase { CategoryId = trap, OptionId = MvpDungeonPlacementIds.ChillingSigilOptionId,
                                Location = new FineDraftLocation { EdgeId = edge.EdgeId, Segment = segment, X = 0, Y = 0,
                                    EdgeLineage = projection.AtPassage(edge.EdgeId, segment, new FineCell(0, 0)).Lineage } });
                }
                return sites.Where(s => category == null || s.CategoryId == category).ToArray();
            }

            internal NativeCanonicalSaveResult Commit(FineRoomContentIntent intent)
            {
                var b = Bench;
                var store = DetachedCanonicalWriteAuthority.OpenFineRoomContentDraft(b.Path, b.Files, b.Live.Session, b.Context, b.Profile);
                var journal = new DungeonDraftJournal { FormatVersion = FineSuccessorRegistry.DraftJournal, DraftId = Guid.NewGuid().ToString("N"),
                    BaselineFingerprint = SpatialContractSha256.Compute(b.Live.Session.GetCurrentBytes()), RuleIdentity = b.Context.FineRecoveryDigest,
                    Commands = Array.Empty<DungeonDraftCommand>() };
                byte[] empty = DungeonDraftFormat.Encode(journal);
                Assert.That(store.Write(null, empty), Is.True);
                journal.PrefixSequence = 1;
                journal.Commands = new[] { intent.Command(1) };
                byte[] acknowledged = DungeonDraftFormat.Encode(journal);
                Assert.That(store.Write(empty, acknowledged), Is.True);
                var result = DetachedCanonicalWriteAuthority.CommitFineRoomContentDraft(b.Path, b.Files, b.Live.Session, b.Context, b.Profile,
                    acknowledged, new GateEvaluationInput(RestrictedActionType.Purchase, true, false));
                if (!result.IsSuccess) { Assert.That(store.Delete(acknowledged), Is.True); return result; }
                b.Live = result; b.Time.AdoptFineForeground(result);
                Edits++;
                return result;
            }

            static bool At(FineNativeRoomContent.Placement p, FineDraftLocation l) => !p.InCustody && p.RoomInstanceId == (l.RoomInstanceId ?? "") &&
                p.EdgeId == (l.EdgeId ?? "") && (p.Segment ?? -1) == l.Segment && p.Local.X == l.X && p.Local.Y == l.Y;

            // Withdraw whatever stands on these sites into storage and buy the same items again.
            internal FineRoomContentIntent Replace(string floor, FineRoomPurchase[] sites)
            {
                var standing = sites.Select(s => Placements.SingleOrDefault(p => p.FloorInstanceId == floor && At(p, s.Location)))
                    .Where(p => p != null).Select(p => p.AssignmentId).ToArray();
                if (standing.Length == 0)
                    return new FineRoomContentIntent { FloorInstanceId = floor, PriceIdentity = Bench.Acquisition.Identity, Purchases = sites };
                return new FineRoomCustodyIntent { FloorInstanceId = floor, PriceIdentity = Bench.Acquisition.Identity, Purchases = sites,
                    RemovalIdentity = FineNativeRoomContent.RemovalIdentity(Bench.Fixture.RemovalPolicy), Returns = standing };
            }

            internal void Withdraw(string floor)
            {
                var standing = Placements.Where(p => !p.InCustody && p.FloorInstanceId == floor).Select(p => p.AssignmentId).ToArray();
                if (standing.Length == 0) return;
                var result = Commit(new FineRoomCustodyIntent { FloorInstanceId = floor, PriceIdentity = Bench.Acquisition.Identity,
                    RemovalIdentity = FineNativeRoomContent.RemovalIdentity(Bench.Fixture.RemovalPolicy), Returns = standing });
                Assert.That(result.IsSuccess, Is.True, result.Reason);
            }

            // The production record count, cross-checked against the production limit check itself.
            internal int Records()
            {
                var v = Bench.Live.Validation;
                int count = v.CorridorContent.Assignments.Length + v.BranchKnowledge.Records.Length + Spatial.LifecycleAndOwnership.Floors.Length + Stored +
                    Spatial.Floors.Sum(f => 1 + f.Layout.Rooms.Length + f.Layout.Nodes.Length + f.Layout.Edges.Length + f.FixedStructures.Length +
                        f.RoomContents.Assignments.Length + f.RoomContents.RoomSemantics.Length);
                var check = typeof(PhaseFiveSaveContracts).GetMethod("TryCountRecords", BindingFlags.Static | BindingFlags.NonPublic);
                bool Within(int maximum) => (bool)check.Invoke(null, new object[] { Spatial, v.CorridorContent, v.BranchKnowledge, maximum });
                Assert.That(Within(count) && !Within(count - 1), Is.True, "The production check counts the same records.");
                return count;
            }

            void KeepShort() { if (DetachedCanonicalWriteAuthority.FineRetentionDue(Bench.Live.Session, Bench.Context, Bench.Profile)) Bench.Transition(); }

            // Buy the sites on both floors, then replace them until the save holds exactly the record cap. One more
            // purchase must then be refused with nothing on disk changed.
            internal void ToTheCap(Func<string, FineRoomPurchase[]> sites)
            {
                foreach (string floor in new[] { Bench.First, Bench.Second })
                {
                    var bought = Commit(Replace(floor, sites(floor)));
                    Assert.That(bought.IsSuccess, Is.True, floor + ": " + bought.Reason);
                }
                for (int round = 0, room; (room = Cap - Records()) > 0; round++)
                {
                    Assert.That(round, Is.LessThan(200));
                    string floor = round % 2 == 0 ? Bench.Second : Bench.First;
                    var swap = sites(floor);
                    var result = Commit(Replace(floor, swap.Take(Math.Min(room, swap.Length)).ToArray()));
                    Assert.That(result.IsSuccess, Is.True, $"round {round}, {room} records left, mana {Bench.Live.RuntimeProjection.structureRuntime.ManaReserve}: {result.Reason}");
                    KeepShort();
                }
                Assert.That(Records(), Is.EqualTo(Cap));
                string directory = System.IO.Path.GetDirectoryName(Bench.Path);
                var before = DirectoryState(directory);
                var refused = Commit(Replace(Bench.Second, sites(Bench.Second).Take(1).ToArray()));
                Assert.That(refused.IsSuccess, Is.False, "One item over the record cap is refused.");
                RefusedReason = refused.Reason;
                AssertSameState(before, DirectoryState(directory));
            }

            internal string Summary()
            {
                var stored = Spatial.LifecycleAndOwnership.ReturnedContents;
                var placements = Placements.Where(p => p.InCustody).ToArray();
                string Kind(string category) => stored.Count(s => s.CategoryId == category).ToString();
                return $"records={Records()}/{Cap} edits={Edits} active={Active} stored={Stored} fromRooms={placements.Count(p => !p.Segment.HasValue)} " +
                    $"fromCorridors={placements.Count(p => p.Segment.HasValue)} monsters={Kind(MvpDungeonPlacementIds.MonsterCategoryId)} " +
                    $"traps={Kind(MvpDungeonPlacementIds.TrapCategoryId)} loot={Kind(MvpDungeonPlacementIds.LootNodeCategoryId)} " +
                    $"mana={Bench.Live.RuntimeProjection.structureRuntime.ManaReserve} refusedReason={RefusedReason}";
            }
        }

        // The limits before 2026-12-21, which did not count stored items.
        static FineRootLimits FormerLimits()
        {
            string json = File.ReadAllText(FineStoreLimitsLoader.ProductionPath);
            foreach (var (name, value) in new[] { ("MaximumPrimaryBytes", 24576), ("MaximumPrimaryFloorBytes", 32768), ("MaximumContinuityBytes", 65536), ("MaximumListEntries", 128) })
                json = Regex.Replace(json, "\"" + name + "\":[0-9]+", "\"" + name + "\":" + value);
            var loaded = FineStoreLimitsLoader.Load(json);
            Assert.That(loaded.IsSuccess, Is.True, loaded.Reason);
            return new FineRootLimits(loaded.Limits, new FineCodecBounds(loaded.Limits.ListEntries, FineRootTestLimits.Bounds.StringBytes));
        }

        // Every record kind, the manifest, the closure, the file count and the document against the production limits.
        // Returns the ones above half, so that a caller can state which it expects.
        static string[] MeasureAgainstLimits(string label, OccupiedRootBench bench, OccupiedRootBench.TransitionReport report)
        {
            var limits = FineRootTestLimits.Production.Store;
            var rows = report.Store.Records.Values.GroupBy(r => r.Kind).OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => (Name: g.Key, Count: g.Count(), Size: (long)g.Max(r => r.Bytes), Limit: (long)FineRecordKind.MaximumBytes(g.Key, limits))).ToList();
            rows.Add(("manifest", 1, ManifestBytes(bench), limits.ManifestBytes));
            rows.Add(("closure", report.Store.Records.Count, report.Store.Bytes, limits.ClosureBytes));
            rows.Add(("files", report.Store.Records.Count, report.Store.Records.Count, limits.StoreFiles));
            rows.Add(("document", 1, report.AfterBytes, bench.Limits.MaximumInputBytes));
            foreach (var row in rows)
                TestContext.WriteLine($"SIZE {label} {row.Name} count={row.Count} largest={row.Size} limit={row.Limit} percent={100.0 * row.Size / row.Limit:F1}");
            return rows.Where(r => r.Size * 2 > r.Limit).Select(r => r.Name).ToArray();
        }

        // The manifest inside the committed document.
        static int ManifestBytes(OccupiedRootBench bench)
        {
            var root = (ContractJsonNode)typeof(FineNativeBootstrap).GetMethod("ReadRoot", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { bench.Live.Session.GetCurrentBytes(), bench.Limits, true });
            var record = root.Fields[3].Value.Fields[3].Value;
            Assert.That(ContractJson.String(record.Fields.Single(f => f.Key == "Manifest").Value, out string encoded), Is.True);
            return Convert.FromBase64String(encoded).Length;
        }

        // Approved 2026-12-21 at 96 KiB, measured above half of it: the primary also holds the stored monsters' and traps'
        // own records. The owner decides the new value; the entry goes away with that decision.
        internal static readonly string[] AwaitingOwnerDecision = { FineRecordKind.Primary };

        static int LiveParties(OccupiedRootBench bench) =>
            OccupiedRootBench.ConfirmedExpeditions(bench.Coordinator()).Values.Cast<object>().Count(p => !TimeInitialized(p, "RetiredAt"));

        // Root the save, reopen it cold, and continue beside a twin that never takes the root.
        static string[] RootReopenAndContinue(string label, OccupiedRootBench bench, StorageFill fill, int steps)
        {
            // The first visit fixes the hash of the document it opened from, which later identities carry. Have it before
            // the root, so that the save and its twin share it.
            if (!bench.Coordinator().HasNativeLayout) { Assert.That(bench.Admit(), Is.True); bench.Observe(1); }
            bench.Roots = 0; bench.LastSequenceBeforeRoot = null;
            var twin = bench.Twin();
            // The former limits refuse to capture this state, although the game accepted it.
            var former = FormerLimits();
            var held = OccupiedRootBench.RuntimeOf(bench.Coordinator());
            var counters = FineRuntimeCodec.Floors(held).ToDictionary(f => f.Id, f => new FineRootRecords.Counters(0, 0, (0, 0, 0)), StringComparer.Ordinal);
            Exception refusal = null;
            try { FineRootRecords.Main(new CandidateRecordResolver(former.Store), System.Text.Encoding.UTF8.GetBytes(bench.PrimaryText()), held, counters, former, bench.Limits); }
            catch (Exception error) when (error is FineStoreException || error is FineCodecException) { refusal = error; }
            Assert.That(refusal, Is.Not.Null, "The former limits refuse this state.");
            string reason = (refusal as FineStoreException)?.Reason ?? ((FineCodecException)refusal).Reason;

            var report = bench.Transition();
            TestContext.WriteLine($"ROOT {label} formerLimitsReason={reason} {fill.Summary()} live={LiveParties(bench)} " +
                $"history={bench.Live.RuntimeProjection.runHistory.RecentOutcomes.Length} document={report.BeforeBytes}->{report.AfterBytes} " +
                $"written={report.NewRecords}/{report.NewRecordBytes}B {Describe(report)}");
            var over = MeasureAgainstLimits(label, bench, report);
            bench.AssertSameExecution(twin);
            var reopened = bench.ColdOpen(out double coldMs, out _);
            CollectionAssert.AreEqual(bench.Live.Session.GetCurrentBytes(), reopened.Session.GetCurrentBytes());
            var watch = new Stopwatch();
            int cuts = 0;
            for (int step = 0; step < steps; step++)
            {
                Assert.That(twin.Admit(), Is.EqualTo(bench.Admit()), "Admission decisions agree");
                watch.Start(); cuts += bench.Observe(1); watch.Stop();
                twin.Observe(1);
            }
            bench.AssertSameExecution(twin);
            var second = bench.Transition();
            bench.AssertSameExecution(twin);
            reopened = bench.ColdOpen(out _, out _);
            CollectionAssert.AreEqual(bench.Live.Session.GetCurrentBytes(), reopened.Session.GetCurrentBytes());
            TestContext.WriteLine($"CONTINUED {label} steps={steps} msPerPlayedSecond={watch.Elapsed.TotalMilliseconds / Math.Max(1, steps):F0} cutsPerPlayedSecond={(double)cuts / Math.Max(1, steps):F1} coldOpenMs={coldMs:F0} " +
                $"second root written={second.NewRecords}/{second.NewRecordBytes}B {Describe(second)}");
            return over;
        }

        // The full layout with storage filled to the record cap from rooms and corridors, a finished run and two parties inside.
        [Test, Timeout(840000)]
        public void H1FineFullLayoutWithStorageFilledToTheRecordCapRootsReopensAndContinuesExactly() => FullLayoutAtTheRecordCap(1, 6);

        // The same with full run history first. The history takes about 13 minutes to play in the Editor, so this one is Soak.
        [Test, Category("RetentionMeasurement"), Category(TestTiers.Soak), Timeout(3600000)]
        public void H1FineFullLayoutStorageAndRunHistoryAtTheirCapsRootReopenAndContinueExactly()
        {
            TestTiers.RequireEditModeRunner();
            FullLayoutAtTheRecordCap(int.MaxValue, 12);
        }

        static void FullLayoutAtTheRecordCap(int history, int steps)
        {
            var bench = OccupiedRootBench.Build(adverse: true);
            var fill = new StorageFill(bench);
            int window = Math.Min(history, bench.Inputs.Configuration.MaxRunHistoryEntries), observed = 0;
            var watch = Stopwatch.StartNew();
            void Step(bool admit)
            {
                Assert.That(++observed, Is.LessThan(1500));
                if (admit) bench.Admit();
                bench.Observe(1);
                if (DetachedCanonicalWriteAuthority.FineRetentionDue(bench.Live.Session, bench.Context, bench.Profile)) bench.Transition();
                if (observed % 40 == 0)
                    TestContext.WriteLine($"PROGRESS observations={observed} seconds={watch.Elapsed.TotalSeconds:F0} admissions={bench.Admissions} live={LiveParties(bench)} " +
                        $"history={bench.Live.RuntimeProjection.runHistory.RecentOutcomes.Length} terminals={bench.Execution?.TerminalCount} roots={bench.Roots}");
            }

            // Most of the history comes from light content, which runs faster; the last run crosses the full layout.
            if (window > 1)
            {
                var light = fill.Sites(bench.Second, corridors: false).GroupBy(s => s.CategoryId).Select(g => g.First()).ToArray();
                var first = fill.Commit(fill.Replace(bench.Second, light));
                Assert.That(first.IsSuccess, Is.True, first.Reason);
                while (bench.Live.RuntimeProjection.runHistory.RecentOutcomes.Length < window) Step(admit: true);
                while (LiveParties(bench) > 0) Step(admit: false);
                TestContext.WriteLine($"HISTORY observations={observed} seconds={watch.Elapsed.TotalSeconds:F0} roots={bench.Roots}");
            }
            fill.ToTheCap(floor => fill.Sites(floor));
            TestContext.WriteLine($"FILL seconds={watch.Elapsed.TotalSeconds:F0} {fill.Summary()}");
            var stored = fill.Placements.Where(p => p.InCustody).ToArray();
            Assert.That(stored.Any(p => p.Segment.HasValue) && stored.Any(p => !p.Segment.HasValue), Is.True, "Stored from rooms and corridors");
            Assert.That(fill.Stored, Is.GreaterThan(64));

            int finished = bench.Execution?.TerminalCount ?? 0;
            while ((bench.Execution?.TerminalCount ?? 0) == finished || LiveParties(bench) < bench.Inputs.TwoFloor.Capacity) Step(admit: true);
            Assert.That(bench.Live.RuntimeProjection.runHistory.RecentOutcomes.Length, Is.GreaterThanOrEqualTo(window), "Run history");
            TestContext.WriteLine($"READY observations={observed} seconds={watch.Elapsed.TotalSeconds:F0} roots={bench.Roots}");
            if (bench.Reference.Inputs.Count == 0) bench.Observe(1);
            Assert.That(RootReopenAndContinue("mixed", bench, fill, steps).Except(AwaitingOwnerDecision), Is.Empty, "Above half its limit");
        }

        // Every item withdrawn: storage alone holds everything the record cap allows.
        [Test, Timeout(600000)]
        public void H1FineStorageHoldingOnlyMonstersAtTheRecordCapRootsReopensAndContinuesExactly()
        {
            var bench = OccupiedRootBench.Build(adverse: true);
            var fill = new StorageFill(bench);
            fill.ToTheCap(floor => fill.Sites(floor, corridors: false, category: MvpDungeonPlacementIds.MonsterCategoryId));
            fill.Withdraw(bench.First); fill.Withdraw(bench.Second);
            Assert.That(fill.Active, Is.Zero);
            Assert.That(fill.Stored, Is.GreaterThan(128));
            Assert.That(RootReopenAndContinue("stored monsters", bench, fill, 6).Except(AwaitingOwnerDecision), Is.Empty, "Above half its limit");
        }

        [Test, Timeout(600000)]
        public void H1FineStorageHoldingOnlyCorridorTrapsAtTheRecordCapRootsReopensAndContinuesExactly()
        {
            var bench = OccupiedRootBench.Build(adverse: true);
            var fill = new StorageFill(bench);
            fill.ToTheCap(floor => fill.Sites(floor, rooms: false));
            fill.Withdraw(bench.First); fill.Withdraw(bench.Second);
            Assert.That(fill.Active, Is.Zero);
            Assert.That(fill.Stored, Is.GreaterThan(128));
            Assert.That(RootReopenAndContinue("stored corridor traps", bench, fill, 6).Except(AwaitingOwnerDecision), Is.Empty, "Above half its limit");
        }

        // Defect found by the full layout (2026-12-21): a root retires the input that started the automatic visitor
        // schedule but keeps the schedule. The next observation tried to start it again and was refused, so time could
        // never advance in that save. The rooted save must keep accepting time exactly like a save without the root.
        [Test, Timeout(600000)]
        public void H1FineARootWithARunningVisitorScheduleKeepsAcceptingTime()
        {
            var bench = OccupiedRootBench.Build(adverse: true);
            var fill = new StorageFill(bench);
            foreach (string floor in new[] { bench.First, bench.Second })
            {
                var bought = fill.Commit(fill.Replace(floor, fill.Sites(floor)));
                Assert.That(bought.IsSuccess, Is.True, bought.Reason);
            }
            bench.Observe(1);
            Assert.That(bench.Coordinator().HasNativeSchedule, Is.True, "Full floors attract automatic visitors.");
            var twin = bench.Twin();
            bench.Transition();
            Assert.That(bench.Reference.Inputs, Is.Empty);
            for (int step = 0; step < 4; step++) { bench.Observe(1); twin.Observe(1); }
            bench.AssertSameExecution(twin);
            var reopened = bench.ColdOpen(out _, out _);
            CollectionAssert.AreEqual(bench.Live.Session.GetCurrentBytes(), reopened.Session.GetCurrentBytes());

            // A content edit while the schedule runs: the live save and a cold replay of it must agree on the exact runtime.
            Assert.That(LiveParties(bench), Is.Zero);
            fill.Withdraw(bench.First);
            for (int step = 0; step < 2; step++)
            {
                reopened = bench.ColdOpen(out _, out _);
                CollectionAssert.AreEqual(bench.Live.Session.GetCurrentBytes(), reopened.Session.GetCurrentBytes());
                bench.Observe(1);
            }
        }

        // Normal content: how long a root publication holds the save, by phase, how long an admission waits, and what a
        // coordinator fork costs against a plain JsonUtility copy (decision D8). Measurement only, no thresholds.
        [Test, Timeout(600000)]
        public void H1FineRootPublicationTimeIsRecordedByPhase()
        {
            var bench = OccupiedRootBench.Build();
            var admissions = new List<double>();
            var watch = new Stopwatch();
            for (int root = 0; root < 8; root++)
            {
                for (int step = 0; step < 6; step++)
                {
                    watch.Restart();
                    if (bench.Admit()) admissions.Add(watch.Elapsed.TotalMilliseconds);
                    bench.Observe(1);
                }
                var report = bench.Transition();
                TestContext.WriteLine($"BOUNDARY normal root={root} records={report.Store.Records.Count} bytes={report.Store.Bytes} written={report.NewRecords}/{report.NewRecordBytes}B {Describe(report)}");
            }
            admissions.Sort();
            TestContext.WriteLine($"ADMISSION count={admissions.Count} medianMs={admissions[admissions.Count / 2]:F1} maxMs={admissions.Last():F1}");
            MeasureForks("normal", bench);
        }

        static void MeasureForks(string label, OccupiedRootBench bench)
        {
            var runtime = OccupiedRootBench.RuntimeOf(bench.Coordinator());
            var copy = (Func<SaveData, SaveData>)typeof(FineDetachedForeground).GetMethod("CopyRuntime", BindingFlags.Static | BindingFlags.NonPublic)
                .CreateDelegate(typeof(Func<SaveData, SaveData>));
            double Median(Action action)
            {
                var times = new List<double>();
                for (int i = 0; i < 60; i++) { var one = Stopwatch.StartNew(); action(); if (i >= 10) times.Add(one.Elapsed.TotalMilliseconds); }
                times.Sort(); return times[times.Count / 2];
            }
            double codec = Median(() => copy(runtime));
            double json = Median(() => UnityEngine.JsonUtility.FromJson<SaveData>(UnityEngine.JsonUtility.ToJson(runtime)));
            Assert.That(FineExactRuntime.Difference(runtime, copy(runtime)), Is.Null);
            TestContext.WriteLine($"FORK {label} codecMs={codec:F3} jsonUtilityMs={json:F3} codecBytes={FineRootRecords.Full(runtime, FineCodecBounds.InProcess).Length} " +
                $"jsonBytes={UnityEngine.JsonUtility.ToJson(runtime).Length}");
        }
    }
}
#endif
