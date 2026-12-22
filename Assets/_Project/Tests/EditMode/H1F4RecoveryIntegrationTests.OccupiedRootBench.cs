#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;
using UnityEngine;
using Fixture = DungeonBuilder.M0.Tests.EditMode.DetachedCanonicalWriteAuthorityTests.Fixture;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Native retention (2026-12-16): a reusable two-floor workbench on the production limits
    // profile. It drives the real H1 publication path and records what each publication costs,
    // so root growth, the retention threshold and sustained operation are measured, not assumed.
    public partial class H1F4RecoveryIntegrationTests
    {
        sealed class OccupiedRootBench
        {
            internal Fixture Fixture;
            internal RecoveryRuntimeInputs Inputs;
            internal byte[] Manifest;
            internal FineFloorConstructionRules Floors;
            internal ContentAcquisitionEconomySnapshot Acquisition;
            internal string Path;
            internal RecordingFileSystem Files;
            internal Clock Wall = new Clock();
            internal TimeService Time;
            internal DetachedCurrentTargetValidationContext Context;
            internal NativeCanonicalSaveResult Live;
            internal string First = "compat.floor.00", Second = "canonical.floor.01";
            internal SaveSpatialMigrationLimitsProfile Profile => Fixture.Profile;
            internal SpatialSerializedInputLimits Limits => Fixture.Profile.Canonical.Serialized;
            internal int Roots, Admissions;
            // The last admission sequence before the first root: every later manual admission binds the
            // rooted lineage's own committed predecessor, so its identity differs from a no-root twin's.
            internal int? LastSequenceBeforeRoot;
            // Runs admitted by hand. Automatic visitors bind the opening document, which a root carries unchanged.
            internal readonly HashSet<int> ManualRuns = new HashSet<int>();

            internal FineDetachedForeground.NativeExecution Execution => Live.Validation.FinePublication.Execution;
            internal FineForegroundReference Reference => Live.Validation.FinePublication.Reference;

            internal DetachedCurrentTargetValidationContext NewContext(TimeService time, FineRootLimits rootLimits = null)
            {
                var target = new DetachedCurrentTargetValidationContext(Inputs.Compatibility, Fixture.Production,
                    LegacyGameplayConfigurationContract.SerializeCanonical(Inputs.Configuration), Fixture.Profile.Canonical,
                    Inputs.Occupancy, monsterRecovery: Inputs.Monsters);
                target.BindRecoveryInputs(Inputs);
                target.BindFineNative(Manifest, time, contentPricing: Acquisition, removalPolicy: Fixture.RemovalPolicy, floors: Floors, rootLimits: rootLimits ?? FineRootTestLimits.Production);
                if (Path != null) target.BindFineStore(Path, Files);
                return target;
            }

            // The adverse build is the fullest two-floor layout today's native commands can make: one basic room on the
            // first floor, the large chamber on the second, and long corridors with every trap slot researched. It has no
            // content yet, and test prices of one mana so that storage can be filled to the record cap.
            // `single` stops after the first floor and its bare room, with the mana to build the second floor in play.
            internal static OccupiedRootBench Build(bool adverse = false, bool single = false)
            {
                if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("gd66.test.windows_only");
                var b = new OccupiedRootBench();
                var profile = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile;
                b.Fixture = Fixture.Create("\"lastSavedUtcUnix\":100", productionTrapRules: true, workloadProfile: profile);
                b.Inputs = WithActiveMana(b.Fixture, traps: true, monsterology: true, revival: RevivalConfiguration(false));
                const string research = "Assets/_Project/Data/Production/Research/Dungeon_Builder_Research_Export_Bundle/architecture/";
                b.Floors = new FineFloorConstructionRules(File.ReadAllBytes("Assets/_Project/Resources/floor_construction_profiles.json"),
                    File.ReadAllBytes(research + "research_nodes.json"), File.ReadAllBytes(research + "tables.json"),
                    b.Fixture.Production, b.Fixture.Profile.Canonical);
                b.Manifest = File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
                var balance = JsonUtility.FromJson<ContentAcquisitionEconomyConfiguration>(
                    File.ReadAllText("Assets/_Project/Resources/content_acquisition_economy.json"));
                balance.StartingMana = adverse || single ? 1000 : 750;
                if (adverse) foreach (var price in balance.Prices) price.Mana = 1;
                Assert.That(ContentAcquisitionEconomySnapshot.TryCreate(balance, b.Inputs.Economy, b.Fixture.Profile.Canonical,
                    out b.Acquisition), Is.True);
                var initial = new SaveData { completedResearch = new CompletedResearchState { ProjectIds = adverse
                    ? new[] { "ac_100", "research.project.corridor_trap_capacity_i", "research.project.corridor_trap_capacity_ii", "research.project.m7_a2_scaffold" }
                    : new[] { "ac_100" } } };
                string directory = System.IO.Path.Combine(Application.persistentDataPath, "fine-bench-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(directory);
                b.Path = System.IO.Path.GetFullPath(System.IO.Path.Combine(directory, "save.json"));
                var preflight = SpatialMigrationFileSystemSelector.Evaluate(b.Path);
                Assert.That(preflight.IsSupported, Is.True, preflight.Reason);
                b.Files = new RecordingFileSystem(preflight.FileSystem);
                var started = CreateHeld(b.Path, b.Files, initial, b.Fixture.Production,
                    b.Fixture.Profile, b.Acquisition, b.Inputs, new UnixTimePoint(100, 0), b.Manifest, b.Floors);
                Assert.That(started.IsSuccess, Is.True, started.Reason);

                var context = b.NewContext(null);
                var baseline = OpenHeld(b.Path, b.Files, context, b.Profile);
                Assert.That(baseline.IsSuccess, Is.True, baseline.Reason);
                var draft = DetachedCanonicalWriteAuthority.OpenFineStarterDraft(b.Path, b.Files, baseline.Session, context, b.Profile);
                var journal = new DungeonDraftJournal { FormatVersion = FineSuccessorRegistry.DraftJournal,
                    DraftId = Guid.NewGuid().ToString("N"), BaselineFingerprint = FineNativeBootstrap.LayoutIdentity(baseline.Session.GetCurrentBytes(), context),
                    RuleIdentity = context.FineRecoveryDigest, Commands = Array.Empty<DungeonDraftCommand>() };
                var empty = DungeonDraftFormat.Encode(journal);
                Assert.That(draft.Write(null, empty), Is.True);
                TileCoordinate[] Tiles(params int[] xy) => Enumerable.Range(0, xy.Length / 2).Select(i => new TileCoordinate(xy[2 * i], xy[2 * i + 1])).ToArray();
                var intent = adverse ? new FineStarterIntent { Route = new[] {
                    new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Reset, FloorInstanceId = b.First },
                    b.Move(b.First, "fixed.entrance", 1, 0), b.Move(b.First, "legacy-room.00", 5, 3), b.Move(b.First, "fixed.completion", 10, 8),
                    b.Link(b.First, b.First + ".node.entrance", b.First + ".node.legacy-room.00", "route", "south", Tiles(2, 2, 3, 2, 4, 2, 5, 2, 6, 2)),
                    b.Link(b.First, b.First + ".node.legacy-room.00", b.First + ".node.completion", "north", "route", Tiles(6, 7, 7, 7, 8, 7, 9, 7, 10, 7))
                } } : new FineStarterIntent { Route = new[] {
                    new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Reset, FloorInstanceId = b.First },
                    b.Move(b.First, "fixed.entrance", 4, 3), b.Move(b.First, "legacy-room.00", 4, 6), b.Move(b.First, "fixed.completion", 5, 10),
                    b.Link(b.First, b.First + ".node.entrance", b.First + ".node.legacy-room.00", "route", "south", new TileCoordinate(5, 5)),
                    b.Link(b.First, b.First + ".node.legacy-room.00", b.First + ".node.completion", "north", "route")
                } };
                journal.PrefixSequence = 1;
                journal.Commands = new[] { FineStarterDraftJournal.Command(intent, 1) };
                var acknowledged = DungeonDraftFormat.Encode(journal);
                Assert.That(draft.Write(empty, acknowledged), Is.True);
                var built = DetachedCanonicalWriteAuthority.CommitFineStarterDraft(b.Path, b.Files, baseline.Session, context, b.Profile, acknowledged);
                Assert.That(built.IsSuccess, Is.True, built.Reason);
                if (single)
                {
                    b.Time = new TimeService(new SimpleLogger(false), b.Inputs.Bootstrap.tickSeconds,
                        b.Inputs.Bootstrap.timeRules.detectClockSkewSeconds, b.Wall, () => b.Wall.Seconds - 100d + b.Wall.Fraction / 10000000d);
                    b.Context = b.NewContext(b.Time);
                    b.Live = OpenHeld(b.Path, b.Files, b.Context, b.Profile);
                    Assert.That(b.Live.IsSuccess, Is.True, b.Live.Reason);
                    b.Time.AdoptFineForeground(b.Live);
                    return b;
                }
                var purchased = DetachedCanonicalWriteAuthority.ConstructFineFloorShell(b.Path, b.Files, built.Session, context, b.Profile,
                    new GateEvaluationInput(RestrictedActionType.Purchase, true, false));
                Assert.That(purchased.IsSuccess, Is.True, purchased.Reason);

                var layoutContext = b.NewContext(null);
                var layoutBase = OpenHeld(b.Path, b.Files, layoutContext, b.Profile);
                Assert.That(layoutBase.IsSuccess, Is.True, layoutBase.Reason);
                var layoutJournal = new DungeonDraftJournal { FormatVersion = FineSuccessorRegistry.DraftJournal,
                    DraftId = Guid.NewGuid().ToString("N"), BaselineFingerprint = FineNativeBootstrap.LayoutIdentity(layoutBase.Session.GetCurrentBytes(), layoutContext),
                    RuleIdentity = layoutContext.FineRecoveryDigest, Commands = Array.Empty<DungeonDraftCommand>() };
                var layoutStore = DetachedCanonicalWriteAuthority.OpenFineFloorLayoutDraft(b.Path, b.Files, layoutBase.Session, layoutContext, b.Profile);
                var prefix = DungeonDraftFormat.Encode(layoutJournal);
                Assert.That(layoutStore.Write(null, prefix), Is.True);
                string newRoom = b.Second + ".room.player.0000";
                var layout = new FineFloorLayoutIntent {
                    Room = new IndependentRoomPlacementRequest { FloorInstanceId = b.Second, RoomDefinitionId = "spatial.room.basic",
                        Anchor = new TileCoordinate(4, 6), Orientation = CardinalOrientation.Zero },
                    ExpectedRoomId = newRoom,
                    Route = new[] {
                        new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.MoveStructure, FloorInstanceId = b.Second,
                            TargetId = b.Second + ".fixed.entrance", Anchor = new TileCoordinate(4, 3) },
                        new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.MoveStructure, FloorInstanceId = b.Second,
                            TargetId = b.Second + ".fixed.completion", Anchor = new TileCoordinate(5, 10) },
                        b.Link(b.Second, b.Second + ".node.entrance", newRoom + ".node", "route", "south", new TileCoordinate(5, 5)),
                        b.Link(b.Second, newRoom + ".node", b.Second + ".node.completion", "north", "route")
                    }
                };
                if (adverse) layout = new FineFloorLayoutIntent {
                    Room = new IndependentRoomPlacementRequest { FloorInstanceId = b.Second, RoomDefinitionId = "spatial.room.large_chamber",
                        Anchor = new TileCoordinate(4, 3), Orientation = CardinalOrientation.Zero },
                    ExpectedRoomId = newRoom,
                    Route = new[] {
                        b.Move(b.Second, "fixed.entrance", 0, 0), b.Move(b.Second, "fixed.completion", 10, 10),
                        b.Link(b.Second, b.Second + ".node.entrance", newRoom + ".node", "route", "south", Tiles(1, 2, 2, 2, 3, 2, 4, 2, 5, 2, 6, 2)),
                        b.Link(b.Second, newRoom + ".node", b.Second + ".node.completion", "north", "route", Tiles(6, 9, 7, 9, 8, 9, 9, 9, 10, 9))
                    }
                };
                layoutJournal.PrefixSequence = 1;
                layoutJournal.Commands = new[] { layout.Command(1) };
                var ready = DungeonDraftFormat.Encode(layoutJournal);
                Assert.That(layoutStore.Write(prefix, ready), Is.True);
                var placed = DetachedCanonicalWriteAuthority.CommitFineFloorLayoutDraft(b.Path, b.Files, layoutBase.Session, layoutContext,
                    b.Profile, ready, new GateEvaluationInput(RestrictedActionType.Purchase, true, false));
                Assert.That(placed.IsSuccess, Is.True, placed.Reason);
                var active = DetachedCanonicalWriteAuthority.ActivateFineFloorTwo(b.Path, b.Files, placed.Session, layoutContext, b.Profile);
                Assert.That(active.IsSuccess, Is.True, active.Reason);

                b.Time = new TimeService(new SimpleLogger(false), b.Inputs.Bootstrap.tickSeconds,
                    b.Inputs.Bootstrap.timeRules.detectClockSkewSeconds, b.Wall, () => b.Wall.Seconds - 100d + b.Wall.Fraction / 10000000d);
                b.Context = b.NewContext(b.Time);
                var live = OpenHeld(b.Path, b.Files, b.Context, b.Profile);
                Assert.That(live.IsSuccess, Is.True, live.Reason);
                if (adverse) { b.Live = live; b.Time.AdoptFineForeground(live); return b; }
                var roomContent = new FineRoomContentIntent { FloorInstanceId = b.Second, PriceIdentity = b.Acquisition.Identity,
                    Purchases = new[] {
                        b.Buy(newRoom, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId, 0, 0),
                        b.Buy(newRoom, MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId, 2, 0),
                        b.Buy(newRoom, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.BasicLootNodeOptionId, 6, 6)
                    } };
                var store = DetachedCanonicalWriteAuthority.OpenFineRoomContentDraft(b.Path, b.Files, live.Session, b.Context, b.Profile);
                var contents = new DungeonDraftJournal { FormatVersion = FineSuccessorRegistry.DraftJournal,
                    DraftId = Guid.NewGuid().ToString("N"), BaselineFingerprint = FineNativeBootstrap.LayoutIdentity(live.Session.GetCurrentBytes(), b.Context),
                    RuleIdentity = b.Context.FineRecoveryDigest, Commands = Array.Empty<DungeonDraftCommand>() };
                var initialJournal = DungeonDraftFormat.Encode(contents);
                Assert.That(store.Write(null, initialJournal), Is.True);
                contents.PrefixSequence = 1;
                contents.Commands = new[] { roomContent.Command(1) };
                var committedJournal = DungeonDraftFormat.Encode(contents);
                Assert.That(store.Write(initialJournal, committedJournal), Is.True);
                b.Live = DetachedCanonicalWriteAuthority.CommitFineRoomContentDraft(b.Path, b.Files, live.Session, b.Context,
                    b.Profile, committedJournal, new GateEvaluationInput(RestrictedActionType.Purchase, true, false));
                Assert.That(b.Live.IsSuccess, Is.True, b.Live.Reason);
                b.Time.AdoptFineForeground(b.Live);
                return b;
            }

            StructuralRouteRenovation Move(string floor, string id, int x, int y) => new StructuralRouteRenovation {
                Kind = StructuralRouteRenovationKind.MoveStructure, FloorInstanceId = floor, TargetId = floor + "." + id, Anchor = new TileCoordinate(x, y) };
            StructuralRouteRenovation Link(string floor, string source, string destination, string from, string to, params TileCoordinate[] passage) =>
                new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Connect, FloorInstanceId = floor,
                    SourceNodeId = source, DestinationNodeId = destination,
                    Connections = new[] { new AuthoredRouteGeometry { SourcePointId = from, DestinationPointId = to, Passage = passage } } };
            FineRoomPurchase Buy(string room, string category, string option, int x, int y) => new FineRoomPurchase {
                CategoryId = category, OptionId = option, Location = new FineDraftLocation { RoomInstanceId = room, Segment = -1, X = x, Y = y } };

            // A manual admission when the first floor is vacant. Failure is a normal refusal.
            internal bool Admit()
            {
                if (Execution?.OccupiedFloors.ContainsKey(First) == true) return false;
                var result = DetachedCanonicalWriteAuthority.AdmitFineNativeManual(Path, Files, Live.Session, Context, Profile);
                if (!result.IsSuccess) return false;
                Live = result;
                Time.AdoptFineForeground(Live);
                Admissions++;
                ManualRuns.Add(ConfirmedExpeditions(Coordinator()).Keys.Cast<int>().Max());
                return true;
            }

            // One observation of elapsed wall time followed by every owed cut.
            internal int Observe(int seconds = 1)
            {
                Wall.Seconds += seconds;
                var observation = Time.CaptureForegroundObservation(Live.Session);
                var accepted = DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(Path, Files, Live.Session, Context,
                    Profile, observation);
                // A refusal changes nothing, so repeating the lease's own call shows the exception behind the reason.
                if (!accepted.IsSuccess)
                {
                    string cause = "the repeated call was accepted or refused without an exception";
                    try { cause = "repeated call: " + (Live.Session.NativeFineContinuation?.AcceptObservation(observation).Reason ?? "accepted"); }
                    catch (Exception error) { cause = error.ToString(); }
                    Assert.Fail(accepted.Reason + ": " + cause);
                }
                Live = accepted;
                Time.AdoptFineForeground(Live);
                return Drain();
            }

            internal int Drain()
            {
                int cuts = 0;
                while (Reference.ClosedThrough < Reference.AcceptedThrough)
                {
                    Assert.That(++cuts, Is.LessThan(5000));
                    var next = DetachedCanonicalWriteAuthority.ProcessFineNativeCut(Path, Files, Live.Session, Context, Profile);
                    Assert.That(next.IsSuccess, Is.True, next.Reason);
                    Live = next;
                    Time.AdoptFineForeground(Live);
                }
                return cuts;
            }

            internal sealed class TransitionReport
            {
                internal NativeCanonicalSaveResult Result;
                internal int Grants;
                internal double ValidationMs, PublishMs;
                internal long BeforeBytes, AfterBytes;
                internal long BeforeInputs;
                // Root format v2: the root's records live beside the document.
                internal StoreCost Store;
                internal int NewRecords;
                internal long NewRecordBytes;
                internal BoundaryTrace Boundary;
            }

            // The records a document references, resolved from the store on disk and walked by the production closure.
            internal sealed class StoreCost
            {
                internal readonly Dictionary<string, (string Kind, int Bytes)> Records = new Dictionary<string, (string, int)>(StringComparer.Ordinal);
                internal long Bytes;

                internal StoreCost(byte[] document, DetachedCurrentTargetValidationContext context, IFineRecordSource records)
                {
                    var closure = FineRecordClosure.Compute(FineNativeBootstrap.RootReferences(document, context), records, context.FineRootLimits.Store);
                    Bytes = closure.Bytes;
                    foreach (var record in closure.Records) Records.Add(record.Reference.Name, (record.Reference.Kind, record.Bytes.Length));
                }

                public override string ToString() => $"records={Records.Count} recordBytes={Bytes} largest=[" + string.Join(" ", Records.Values
                    .GroupBy(r => r.Kind).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}:{g.Count()}/{g.Max(r => r.Bytes)}B")) + "]";
            }

            internal StoreCost Store() => new StoreCost(Live.Session.GetCurrentBytes(), Context, Context.FineStoreRecords);

            // Verify and publish one occupied root at the current confirmed head.
            internal TransitionReport Transition(FineNativeBootstrap.OccupiedRootTransition prepared = null)
            {
                var report = new TransitionReport { BeforeBytes = Live.Session.GetCurrentBytes().Length, BeforeInputs = Reference.Inputs.Count };
                var transition = prepared ?? new FineNativeBootstrap.OccupiedRootTransition(Live.Session.GetCurrentBytes(), Context);
                var watch = Stopwatch.StartNew();
                while (!transition.Continue(16)) { report.Grants++; Assert.That(report.Grants, Is.LessThan(200000)); }
                report.ValidationMs = watch.Elapsed.TotalMilliseconds;
                var before = Store();
                watch.Restart();
                LastSequenceBeforeRoot ??= ConfirmedExpeditions(Coordinator()).Keys.Cast<int>().DefaultIfEmpty(0).Max();
                NativeCanonicalSaveResult published;
                using (report.Boundary = new BoundaryTrace(Files, Path))
                    published = DetachedCanonicalWriteAuthority.TransitionOccupiedFineRoot(Path, Files, Live.Session, Context, Profile, transition);
                report.PublishMs = watch.Elapsed.TotalMilliseconds;
                Assert.That(published.IsSuccess, Is.True, published.Reason);
                Live = published;
                Time.AdoptFineForeground(Live);
                Roots++;
                report.Result = published;
                report.AfterBytes = published.Session.GetCurrentBytes().Length;
                report.Store = Store();
                foreach (var record in report.Store.Records.Where(r => !before.Records.ContainsKey(r.Key)))
                { report.NewRecords++; report.NewRecordBytes += record.Value.Bytes; }
                return report;
            }

            internal NativeCanonicalSaveResult ColdOpen(out double milliseconds, out int grants)
            {
                var context = NewContext(Time);
                var watch = Stopwatch.StartNew();
                var open = new DetachedCanonicalWriteAuthority.FineColdOpen(Path, Files, context, Profile, Held(Path, Files));
                grants = 1;
                while (!open.Continue(11)) Assert.That(++grants, Is.LessThan(2000000));
                milliseconds = watch.Elapsed.TotalMilliseconds;
                Assert.That(open.Result.IsSuccess, Is.True, open.Result.Reason);
                return open.Result;
            }

            // Where the bytes of the current save go. Sizes only; nothing here changes state.
            // The canonical primary text of the committed head (test diagnostics only).
            internal string PrimaryText()
            {
                const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
                var root = (ContractJsonNode)typeof(FineNativeBootstrap).GetMethod("ReadRoot", any).Invoke(null, new object[] { Live.Session.GetCurrentBytes(), Limits, true });
                var writer = new ContractJsonWriter(new SpatialSerializedInputLimits(int.MaxValue / 4, 1000000, 1000000, int.MaxValue / 4, 8));
                DetachedCompleteSaveContract.WriteCanonicalNode(writer, root.Fields[2].Value);
                return Encoding.UTF8.GetString(writer.Finish());
            }

            internal static string FirstDifference(string x, string y)
            {
                if (x == y) return null;
                int at = 0, n = Math.Min(x.Length, y.Length);
                while (at < n && x[at] == y[at]) at++;
                string Cut(string v) => v.Substring(Math.Max(0, at - 200), Math.Min(v.Length - Math.Max(0, at - 200), 400));
                return $"length {x.Length}/{y.Length} at {at}: twin[{Cut(x)}] rooted[{Cut(y)}]";
            }

            internal string Breakdown()
            {
                const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
                byte[] bytes = Live.Session.GetCurrentBytes();
                var limits = Limits;
                var root = (ContractJsonNode)typeof(FineNativeBootstrap).GetMethod("ReadRoot", any).Invoke(null, new object[] { bytes, limits, true });
                int Size(ContractJsonNode node)
                {
                    var writer = new ContractJsonWriter(new SpatialSerializedInputLimits(int.MaxValue / 4, 1000000, 1000000, int.MaxValue / 4, 8));
                    DetachedCompleteSaveContract.WriteCanonicalNode(writer, node);
                    return writer.Finish().Length;
                }
                var text = new StringBuilder($"save={bytes.Length} primary={Size(root.Fields[2].Value)}");
                var owner = root.Fields[3].Value;
                var record = owner.Fields[3].Value;
                text.Append($" rootRecord={Size(record)}");
                if (record.Fields.Any(field => field.Key == "Kind"))
                    foreach (var field in record.Fields.Where(f => f.Key == "Manifest"))
                        text.Append($" {field.Key}={Size(field.Value)}");
                text.Append($" reference={Reference.Encode(limits).Length} inputs={Reference.Inputs.Count} runHistory={Live.RuntimeProjection.runHistory.RecentOutcomes.Length}");
                return text.ToString();
            }

            // Section sizes of the coordinator envelope, from the restored coordinator of the
            // latest root. Reflection is test-only measurement; the format is unchanged.
            internal string EnvelopeBreakdown(ColdValidationHandle handle)
            {
                const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
                var coordinator = handle.Coordinator;
                var type = typeof(FineDetachedForeground);
                object state = type.GetField("confirmed", any).GetValue(coordinator);
                object Member(object owner, string name) => owner.GetType().GetField(name, any)?.GetValue(owner) ??
                    owner.GetType().GetProperty(name, any)?.GetValue(owner);
                var runtime = (SaveData)Member(state, "Runtime");
                int record = ((byte[])type.GetMethod("RecordRuntime", any).Invoke(null, new object[] { runtime })).Length;
                int apparatus = ((byte[])type.GetMethod("ApparatusBytes", any).Invoke(coordinator, new object[] { Member(state, "Apparatus") })).Length;
                int continuity = ((byte[])type.GetMethod("ContinuityBytes", any).Invoke(coordinator, new object[] { Member(state, "Continuity") })).Length;
                var write = type.GetMethod("WriteRootExpedition", any);
                int live = 0, retired = 0, liveBytes = 0, retiredBytes = 0, basis = 0, receipts = 0;
                foreach (object party in (System.Collections.IEnumerable)Member(Member(state, "Expeditions"), "Values"))
                {
                    int size = RunCheckpointCodec.Bytes(writer => write.Invoke(coordinator, new[] { writer, party })).Length;
                    var retiredAt = (FineOuterTime)Member(party, "RetiredAt");
                    if (retiredAt.IsInitialized) { retired++; retiredBytes += size; }
                    else { live++; liveBytes += size; }
                    basis += ((byte[])Member(party, "AdmissionRuntime"))?.Length ?? 0;
                    basis += ((byte[])Member(party, "AdmissionContinuity"))?.Length ?? 0;
                    if (Member(party, "CompletedRun") != null) receipts++;
                }
                return $"manifest={handle.Envelope.Length} runtimeRecord={record} apparatus={apparatus} continuity={continuity} " +
                    $"live={live}/{liveBytes}B retired={retired}/{retiredBytes}B admissionBasis={basis}B receipts={receipts} " +
                    $"terminals={Execution?.TerminalCount}";
            }

            internal readonly struct ColdValidationHandle
            {
                internal readonly FineDetachedForeground Coordinator;
                internal readonly byte[] Envelope;
                internal ColdValidationHandle(FineDetachedForeground coordinator, byte[] envelope) { Coordinator = coordinator; Envelope = envelope; }
            }

            // Each comparison of the independent proof, evaluated separately for two coordinators.
            // A capture of a coordinator under one fixed manifest input built from this bench's confirmed primary,
            // so two coordinators' manifests (and records) can be compared byte for byte.
            internal byte[] CaptureRoot(FineDetachedForeground coordinator)
            {
                const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
                var root = (ContractJsonNode)typeof(FineNativeBootstrap).GetMethod("ReadRoot", any)
                    .Invoke(null, new object[] { Live.Session.GetCurrentBytes(), Limits, true });
                var writer = new ContractJsonWriter(Limits);
                DetachedCompleteSaveContract.WriteCanonicalNode(writer, root.Fields[2].Value);
                byte[] primary = writer.Finish();
                var input = new FineDetachedForeground.RootManifestInput {
                    // Opaque here: both coordinators get the same bytes, and a full primary can exceed the template's own limit.
                    Template = Encoding.UTF8.GetBytes("{}"), Primary = primary, PriorRoot = new string('0', 64), PriorTranscript = new string('0', 64),
                    ReplayableFrom = 1, Closed = 0
                };
                return coordinator.CaptureOccupiedRoot(input, new CandidateRecordResolver(FineRootTestLimits.Production.Store));
            }

            internal static string Components(FineDetachedForeground a, FineDetachedForeground b, Func<FineDetachedForeground, byte[]> capture)
            {
                const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
                object Get(object target, string name) => target.GetType().GetField(name, any)?.GetValue(target) ??
                    target.GetType().GetProperty(name, any)?.GetValue(target);
                object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, any).Invoke(target, args);
                var report = new StringBuilder();
                report.Append($"currentIdle={Get(a, "current") == null}/{Get(b, "current") == null} ");
                report.Append($"boundary={Get(Get(Get(a, "confirmed"), "Clock"), "IsConfirmedBoundary")}/{Get(Get(Get(b, "confirmed"), "Clock"), "IsConfirmedBoundary")} ");
                var fd = typeof(FineDetachedForeground);
                foreach (string field in new[] { "sequence", "opportunityPredecessor", "nativeScheduleSeeded", "scheduleProfile", "admitImmediately", "automaticMovement", "reversePartyEnumeration" })
                    report.Append($"{field}={Equals(Get(a, field), Get(b, field))} ");
                object ca = Get(a, "confirmed"), cb = Get(b, "confirmed");
                report.Append($"Matches={fd.GetMethod("Matches", any, null, new[] { ca.GetType(), cb.GetType() }, null)?.Invoke(a, new[] { ca, cb })} ");
                report.Append($"nativeIdentity={(string)Call(a, "NativeExecutionIdentity", ca) == (string)Call(b, "NativeExecutionIdentity", cb)} ");
                report.Append($"visits={((byte[])Call(a, "VisitIdentity")).AsSpan().SequenceEqual((byte[])Call(b, "VisitIdentity"))} ");
                var ra = (SaveData)Get(ca, "Runtime"); var rb = (SaveData)Get(cb, "Runtime");
                var record = fd.GetMethod("RecordRuntime", any);
                report.Append($"runtimeRecord={((byte[])record.Invoke(null, new object[] { ra })).AsSpan().SequenceEqual((byte[])record.Invoke(null, new object[] { rb }))} ");
                string Diff(string label, string x, string y)
                {
                    if (x == y) return label + "=same ";
                    int at = 0, n = Math.Min(x?.Length ?? 0, y?.Length ?? 0);
                    while (at < n && x[at] == y[at]) at++;
                    string Cut(string v) => v == null ? "<null>" : v.Substring(Math.Max(0, at - 90), Math.Min(v.Length - Math.Max(0, at - 90), 240));
                    return $"{label}=DIFF len {x?.Length}/{y?.Length} at {at} causal[{Cut(x)}] restored[{Cut(y)}] ";
                }
                report.Append(Diff("mainJson", JsonUtility.ToJson(ra), JsonUtility.ToJson(rb)));
                report.Append(Diff("spatialJson", JsonUtility.ToJson(ra.validatedCanonicalSpatialState), JsonUtility.ToJson(rb.validatedCanonicalSpatialState)));
                report.Append(Diff("corridor", ra.corridorContent == null ? null : JsonUtility.ToJson(ra.corridorContent), rb.corridorContent == null ? null : JsonUtility.ToJson(rb.corridorContent)));
                report.Append(Diff("branch", ra.sharedBranchKnowledge == null ? null : JsonUtility.ToJson(ra.sharedBranchKnowledge), rb.sharedBranchKnowledge == null ? null : JsonUtility.ToJson(rb.sharedBranchKnowledge)));
                report.Append(Diff("floorKnowledge", ra.sharedFloorKnowledge == null ? null : JsonUtility.ToJson(ra.sharedFloorKnowledge), rb.sharedFloorKnowledge == null ? null : JsonUtility.ToJson(rb.sharedFloorKnowledge)));
                report.Append($"continuity={((byte[])Call(a, "ContinuityBytes", Get(ca, "Continuity"))).AsSpan().SequenceEqual((byte[])Call(b, "ContinuityBytes", Get(cb, "Continuity")))} ");
                report.Append($"apparatus={((byte[])Call(a, "ApparatusBytes", Get(ca, "Apparatus"))).AsSpan().SequenceEqual((byte[])Call(b, "ApparatusBytes", Get(cb, "Apparatus")))} ");
                foreach (string scalar in new[] { "TickOrdinal", "FundingRevision", "OpportunityOrdinal", "NextOpportunity", "LastOpportunity", "TerminalCount", "MaintenanceGeneration", "RestorationSpent" })
                    report.Append($"{scalar}={Get(ca, scalar)}/{Get(cb, scalar)} ");
                var pa = (System.Collections.IDictionary)Get(ca, "Expeditions"); var pb = (System.Collections.IDictionary)Get(cb, "Expeditions");
                report.Append($"expeditions={pa.Count}/{pb.Count} ");
                foreach (System.Collections.DictionaryEntry pair in pa)
                {
                    bool present = pb.Contains(pair.Key);
                    bool same = present && ((byte[])Call(a, "DerivedIdentity", pair.Value)).AsSpan().SequenceEqual((byte[])Call(b, "DerivedIdentity", pb[pair.Key]));
                    bool sameAs = present && (bool)Call(pair.Value, "SameAs", pb[pair.Key]);
                    report.Append($"party{pair.Key}:present={present},derived={same},sameAs={sameAs} ");
                }
                report.Append($"exactDifference={FineExactRuntime.Difference(ra, rb) ?? "none"} ");
                report.Append($"manifest={capture(a).AsSpan().SequenceEqual(capture(b))} ");
                report.Append($"same={a.SameOccupiedState(b)}");
                return report.ToString();
            }

            // Root verification failure analysis: evaluate each comparison of the independent proof
            // separately, so a refusal names the exact component. Test-only reflection; no state changes.
            internal string ExplainProof()
            {
                const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
                object Get(object target, string name) => target.GetType().GetField(name, any)?.GetValue(target) ??
                    target.GetType().GetProperty(name, any)?.GetValue(target);
                object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, any).Invoke(target, args);
                var limits = Limits;
                var context = NewContext(Time);
                var head = Live.Session.GetCurrentBytes();
                var causal = new FineNativeBootstrap.ColdValidation(head, context);
                while (!causal.Continue(64)) { }
                var candidate = causal.CreateOccupiedTransition(out var candidateRecords);
                var restored = new FineNativeBootstrap.ColdValidation(candidate, context, candidateRecords);
                while (!restored.Continue(64)) { }
                var report = new StringBuilder();
                report.Append($"causal.IsExactHead={causal.IsExactHead} restored.IsExactHead={restored.IsExactHead} ");
                var a = (FineDetachedForeground)Get(Get(causal, "replay"), "Coordinator");
                var b = (FineDetachedForeground)Get(Get(restored, "replay"), "Coordinator");
                report.Append(Components(a, b, CaptureRoot));
                var identity = typeof(FineNativeBootstrap).GetMethod("Identity", any);
                var cursorA = Get(causal, "replay"); var cursorB = Get(restored, "replay");
                var primaryA = Call(cursorA, "Primary"); var primaryB = Call(cursorB, "Primary");
                report.Append($"primary={(string)identity.Invoke(null, new[] { primaryA, limits }) == (string)identity.Invoke(null, new[] { primaryB, limits })} ");
                report.Append($"template={(string)identity.Invoke(null, new[] { Get(cursorA, "Template"), limits }) == (string)identity.Invoke(null, new[] { Get(cursorB, "Template"), limits })} ");
                var same2 = typeof(FineNativeBootstrap).GetMethod("SameContent", any);
                report.Append($"content={same2.Invoke(null, new[] { Get(cursorA, "Content"), Get(cursorB, "Content"), limits })} ");
                var sameStarter = typeof(FineNativeBootstrap).GetMethod("SameStarter", any);
                report.Append($"starter={sameStarter.Invoke(null, new[] { Get(cursorA, "Starter"), Get(cursorB, "Starter"), limits })} ");
                report.Append($"proves={causal.ProvesOccupiedTransition(restored)}");
                return report.ToString();
            }

            // A no-root twin: an exact copy of the committed folder set (document, receipt and records), opened cold and
            // driven through identical wall time. It never takes a root.
            internal OccupiedRootBench Twin()
            {
                var t = new OccupiedRootBench { Fixture = Fixture, Inputs = Inputs, Manifest = Manifest, Floors = Floors, Acquisition = Acquisition };
                string source = System.IO.Path.GetDirectoryName(Path), directory = source + "-twin";
                Directory.CreateDirectory(directory);
                RestoreDirectory(directory, DirectoryState(source));
                t.Path = System.IO.Path.Combine(directory, System.IO.Path.GetFileName(Path));
                var preflight = SpatialMigrationFileSystemSelector.Evaluate(t.Path);
                Assert.That(preflight.IsSupported, Is.True, preflight.Reason);
                t.Files = new RecordingFileSystem(preflight.FileSystem);
                t.Wall.Seconds = Wall.Seconds; t.Wall.Fraction = Wall.Fraction;
                t.Time = new TimeService(new SimpleLogger(false), Inputs.Bootstrap.tickSeconds,
                    Inputs.Bootstrap.timeRules.detectClockSkewSeconds, t.Wall, () => t.Wall.Seconds - 100d + t.Wall.Fraction / 10000000d);
                t.Context = t.NewContext(t.Time);
                t.Live = OpenHeld(t.Path, t.Files, t.Context, t.Profile);
                Assert.That(t.Live.IsSuccess, Is.True, t.Live.Reason);
                CollectionAssert.AreEqual(Live.Session.GetCurrentBytes(), t.Live.Session.GetCurrentBytes());
                t.Time.AdoptFineForeground(t.Live);
                return t;
            }

            // The validated head coordinator the current lease holds (test-only reflection).
            internal FineDetachedForeground Coordinator()
            {
                const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
                object lease = Live.Session.NativeFineContinuation;
                object proof = lease.GetType().GetField("proof", any).GetValue(lease);
                object replay = proof.GetType().GetField("replay", any).GetValue(proof);
                return (FineDetachedForeground)replay.GetType().GetProperty("Coordinator", any).GetValue(replay);
            }

            internal static SaveData RuntimeOf(FineDetachedForeground coordinator)
            {
                const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
                object state = typeof(FineDetachedForeground).GetField("confirmed", any).GetValue(coordinator);
                return (SaveData)state.GetType().GetField("Runtime", any).GetValue(state);
            }

            // Continuation is bit-identical: the rooted branch and its no-root twin hold the same
            // coordinator, compared field by field (floating point by bits) and by its exact envelope.
            // Legitimate differences: publication sequence (+1 per root), root identity, transcript.
            // The rooted branch against a no-root twin. Expected differences, each asserted:
            // - publication sequence: one more per root;
            // - root identity and transcript length (the root retires the transcript prefix);
            // - admission identity, exactly for manual admissions after the first root. A manual admission
            //   binds the SHA-256 of the committed predecessor save (genuine input authorization), and the
            //   rooted lineage's predecessor saves differ from the twin's. The identity is a commitment only:
            //   no gameplay rule reads it. With those identities exchanged, the complete coordinator state,
            //   the execution commitment and the exact envelope must be identical.
            internal void AssertSameExecution(OccupiedRootBench twin)
            {
                const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Instance;
                var mine = Coordinator();
                var other = twin.Coordinator();
                Assert.That(FineExactRuntime.Difference(RuntimeOf(other), RuntimeOf(mine)), Is.Null, "Runtime, field by field");
                var stateType = typeof(FineDetachedForeground).GetNestedType("State", BindingFlags.NonPublic);
                object Confirmed(FineDetachedForeground c) => typeof(FineDetachedForeground).GetField("confirmed", any).GetValue(c);
                var expeditionsField = stateType.GetField("Expeditions", any | BindingFlags.Public);
                var mineParties = (System.Collections.IDictionary)expeditionsField.GetValue(Confirmed(mine));
                var otherParties = (System.Collections.IDictionary)expeditionsField.GetValue(Confirmed(other));
                Assert.That(mineParties.Keys.Cast<int>(), Is.EquivalentTo(otherParties.Keys.Cast<int>()), "Same expeditions");
                var expeditionType = typeof(FineDetachedForeground).GetNestedType("Expedition", BindingFlags.NonPublic);
                var identityField = expeditionType.GetField("Identity", any | BindingFlags.Public);
                string executionMine = (string)typeof(FineDetachedForeground).GetMethod("NativeExecutionIdentity", any).Invoke(mine, new[] { Confirmed(mine) });
                string executionOther = (string)typeof(FineDetachedForeground).GetMethod("NativeExecutionIdentity", any).Invoke(other, new[] { Confirmed(other) });
                var o = twin.Live.Validation.FinePublication;
                var n = Live.Validation.FinePublication;
                Assert.That(n.Execution?.Identity, Is.EqualTo(n.Execution == null ? null : executionMine), "Published execution binds the rooted coordinator");
                Assert.That(o.Execution?.Identity, Is.EqualTo(o.Execution == null ? null : executionOther), "Published execution binds the twin coordinator");
                var exchanged = new List<(object Party, string Identity)>();
                try
                {
                    foreach (int key in mineParties.Keys.Cast<int>().OrderBy(k => k))
                    {
                        object a = mineParties[key], b = otherParties[key];
                        string ia = (string)identityField.GetValue(a), ib = (string)identityField.GetValue(b);
                        bool provenance = LastSequenceBeforeRoot.HasValue && key > LastSequenceBeforeRoot.Value && ManualRuns.Contains(key);
                        if (!provenance) { Assert.That(ia, Is.EqualTo(ib), $"Admission identity of run {key} (before any root, or an automatic visitor)"); continue; }
                        Assert.That(ia, Is.Not.EqualTo(ib), $"Admission identity of run {key} binds the rooted lineage's predecessor");
                        exchanged.Add((a, ia));
                        identityField.SetValue(a, ib);
                    }
                    if (!other.SameOccupiedState(mine)) Assert.Fail("Complete coordinator state: " + Components(other, mine, CaptureRoot));
                    CollectionAssert.AreEqual(CaptureRoot(other), CaptureRoot(mine), "Exact manifest");
                    Assert.That((string)typeof(FineDetachedForeground).GetMethod("NativeExecutionIdentity", any).Invoke(mine, new[] { Confirmed(mine) }),
                        Is.EqualTo(executionOther), "Execution commitment, admission provenance exchanged");
                }
                finally
                {
                    foreach (var (party, identity) in exchanged) identityField.SetValue(party, identity);
                }
                Assert.That(executionMine == executionOther, Is.EqualTo(exchanged.Count == 0), "Execution commitments differ only by admission provenance");
                Assert.That(n.Execution?.TerminalCount, Is.EqualTo(o.Execution?.TerminalCount));
                // The confirmed primary binds the execution commitment (fineConfirmedExecution), so it differs
                // exactly by that commitment and is otherwise identical.
                string primaryMine = PrimaryText(), primaryOther = twin.PrimaryText();
                string Bound(string text, string execution)
                {
                    string field = "\"fineConfirmedExecution\":\"" + execution + "\"";
                    Assert.That(text.Split(new[] { field }, StringSplitOptions.None).Length, Is.EqualTo(2), "Primary binds its own execution commitment");
                    return text.Replace(field, "\"fineConfirmedExecution\":\"<execution>\"");
                }
                if (n.Execution != null)
                {
                    string difference = FirstDifference(Bound(primaryOther, executionOther), Bound(primaryMine, executionMine));
                    if (difference != null) Assert.Fail("Confirmed primary beyond the execution commitment: " + difference);
                }
                Assert.That(n.Reference.ConfirmedIdentity == o.Reference.ConfirmedIdentity, Is.EqualTo(primaryMine == primaryOther), "Confirmed identity follows the primary");
                Assert.That(n.Reference.AcceptedThrough, Is.EqualTo(o.Reference.AcceptedThrough));
                Assert.That(n.Reference.ProcessedThrough, Is.EqualTo(o.Reference.ProcessedThrough));
                Assert.That(n.Reference.ClosedThrough, Is.EqualTo(o.Reference.ClosedThrough));
                // A projection holds no execution commitment; if it ever did, it would differ exactly by it.
                Assert.That(JsonUtility.ToJson(Live.RuntimeProjection).Replace(executionMine, "<execution>"),
                    Is.EqualTo(JsonUtility.ToJson(twin.Live.RuntimeProjection).Replace(executionOther, "<execution>")), "Runtime projection");
                Assert.That(n.Sequence, Is.EqualTo(o.Sequence + Roots), "Publication sequence: one per root");
                if (Roots > 0)
                {
                    Assert.That(n.Reference.RootIdentity, Is.Not.EqualTo(o.Reference.RootIdentity), "Root identity");
                    Assert.That(n.Reference.Inputs.Count, Is.LessThan(o.Reference.Inputs.Count), "Transcript provenance");
                }
                ProvenanceExchanged = Math.Max(ProvenanceExchanged, exchanged.Count);
            }

            internal int ProvenanceExchanged;

            internal static System.Collections.IDictionary ConfirmedExpeditions(FineDetachedForeground coordinator)
            {
                const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
                object confirmed = typeof(FineDetachedForeground).GetField("confirmed", any).GetValue(coordinator);
                return (System.Collections.IDictionary)confirmed.GetType().GetField("Expeditions", any).GetValue(confirmed);
            }

            // Size terms for the root-size formula: per spatial floor, history and the remaining primary.
            internal string Terms()
            {
                var runtime = RuntimeOf(Coordinator());
                var floors = runtime.validatedCanonicalSpatialState.Floors.Select(floor => JsonUtility.ToJson(floor).Length).ToArray();
                var outcomes = runtime.runHistory.RecentOutcomes ?? Array.Empty<RunOutcomeRecord>();
                int history = JsonUtility.ToJson(runtime.runHistory).Length;
                int main = JsonUtility.ToJson(runtime).Length;
                int lifecycle = JsonUtility.ToJson(runtime.validatedCanonicalSpatialState.LifecycleAndOwnership).Length;
                return $"floors={floors.Length} spatialFloor=[{string.Join(",", floors)}] lifecycle={lifecycle} " +
                    $"corridor={(runtime.corridorContent == null ? 0 : JsonUtility.ToJson(runtime.corridorContent).Length)} " +
                    $"branchKnowledge={(runtime.sharedBranchKnowledge == null ? 0 : JsonUtility.ToJson(runtime.sharedBranchKnowledge).Length)} " +
                    $"floorKnowledge={(runtime.sharedFloorKnowledge == null ? 0 : JsonUtility.ToJson(runtime.sharedFloorKnowledge).Length)} " +
                    $"historyEntries={outcomes.Length} history={history} meanOutcome={(outcomes.Length == 0 ? 0 : outcomes.Sum(o => JsonUtility.ToJson(o).Length) / outcomes.Length)} " +
                    $"mainOther={main - history}";
            }

            // A fresh restore of the head, from which the coordinator can be measured.
            internal ColdValidationHandle Restored()
            {
                const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
                var validation = new FineNativeBootstrap.ColdValidation(Live.Session.GetCurrentBytes(), NewContext(Time));
                while (!validation.Continue(64)) { }
                object cursor = typeof(FineNativeBootstrap.ColdValidation).GetField("replay", any).GetValue(validation);
                var coordinator = (FineDetachedForeground)cursor.GetType().GetProperty("Coordinator", any).GetValue(cursor);
                return new ColdValidationHandle(coordinator, CaptureRoot(coordinator));
            }
        }
    }
}
#endif
