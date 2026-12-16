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
            internal ObservedFileSystem Files;
            internal Clock Wall = new Clock();
            internal TimeService Time;
            internal DetachedCurrentTargetValidationContext Context;
            internal NativeCanonicalSaveResult Live;
            internal string First = "compat.floor.00", Second = "canonical.floor.01";
            internal SaveSpatialMigrationLimitsProfile Profile => Fixture.Profile;
            internal SpatialSerializedInputLimits Limits => Fixture.Profile.Canonical.Serialized;
            internal int Roots, Admissions;

            internal FineDetachedForeground.NativeExecution Execution => Live.Validation.FinePublication.Execution;
            internal FineForegroundReference Reference => Live.Validation.FinePublication.Reference;

            internal DetachedCurrentTargetValidationContext NewContext(TimeService time)
            {
                var target = new DetachedCurrentTargetValidationContext(Inputs.Compatibility, Fixture.Production,
                    LegacyGameplayConfigurationContract.SerializeCanonical(Inputs.Configuration), Fixture.Profile.Canonical,
                    Inputs.Occupancy, monsterRecovery: Inputs.Monsters);
                target.BindRecoveryInputs(Inputs);
                target.BindFineNative(Manifest, time, contentPricing: Acquisition, removalPolicy: Fixture.RemovalPolicy, floors: Floors);
                return target;
            }

            internal static OccupiedRootBench Build()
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
                balance.StartingMana = 750;
                Assert.That(ContentAcquisitionEconomySnapshot.TryCreate(balance, b.Inputs.Economy, b.Fixture.Profile.Canonical,
                    out b.Acquisition), Is.True);
                var initial = new SaveData { completedResearch = new CompletedResearchState { ProjectIds = new[] { "ac_100" } } };
                string directory = System.IO.Path.Combine(Application.persistentDataPath, "fine-bench-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(directory);
                b.Path = System.IO.Path.GetFullPath(System.IO.Path.Combine(directory, "save.json"));
                var preflight = SpatialMigrationFileSystemSelector.Evaluate(b.Path);
                Assert.That(preflight.IsSupported, Is.True, preflight.Reason);
                b.Files = new ObservedFileSystem(preflight.FileSystem);
                var started = NativeCanonicalSaveCreator.CreateFinePrecise(b.Path, b.Files, initial, b.Fixture.Production,
                    b.Fixture.Profile, b.Acquisition, b.Inputs, new UnixTimePoint(100, 0), b.Manifest, b.Floors);
                Assert.That(started.IsSuccess, Is.True, started.Reason);

                var context = b.NewContext(null);
                var baseline = DetachedCanonicalWriteAuthority.OpenFineBootstrap(b.Path, b.Files, context, b.Profile);
                Assert.That(baseline.IsSuccess, Is.True, baseline.Reason);
                var draft = DetachedCanonicalWriteAuthority.OpenFineStarterDraft(b.Path, b.Files, baseline.Session, context, b.Profile);
                var journal = new DungeonDraftJournal { FormatVersion = FineSuccessorRegistry.DraftJournal,
                    DraftId = Guid.NewGuid().ToString("N"), BaselineFingerprint = SpatialContractSha256.Compute(baseline.Session.GetCurrentBytes()),
                    RuleIdentity = context.FineRecoveryDigest, Commands = Array.Empty<DungeonDraftCommand>() };
                var empty = DungeonDraftFormat.Encode(journal);
                Assert.That(draft.Write(null, empty), Is.True);
                var intent = new FineStarterIntent { Route = new[] {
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
                var purchased = DetachedCanonicalWriteAuthority.ConstructFineFloorShell(b.Path, b.Files, built.Session, context, b.Profile,
                    new GateEvaluationInput(RestrictedActionType.Purchase, true, false));
                Assert.That(purchased.IsSuccess, Is.True, purchased.Reason);

                var layoutContext = b.NewContext(null);
                var layoutBase = DetachedCanonicalWriteAuthority.OpenFineBootstrap(b.Path, b.Files, layoutContext, b.Profile);
                Assert.That(layoutBase.IsSuccess, Is.True, layoutBase.Reason);
                var layoutJournal = new DungeonDraftJournal { FormatVersion = FineSuccessorRegistry.DraftJournal,
                    DraftId = Guid.NewGuid().ToString("N"), BaselineFingerprint = SpatialContractSha256.Compute(layoutBase.Session.GetCurrentBytes()),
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
                var live = DetachedCanonicalWriteAuthority.OpenFineBootstrap(b.Path, b.Files, b.Context, b.Profile);
                Assert.That(live.IsSuccess, Is.True, live.Reason);
                var roomContent = new FineRoomContentIntent { FloorInstanceId = b.Second, PriceIdentity = b.Acquisition.Identity,
                    Purchases = new[] {
                        b.Buy(newRoom, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId, 0, 0),
                        b.Buy(newRoom, MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId, 2, 0),
                        b.Buy(newRoom, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.BasicLootNodeOptionId, 6, 6)
                    } };
                var store = DetachedCanonicalWriteAuthority.OpenFineRoomContentDraft(b.Path, b.Files, live.Session, b.Context, b.Profile);
                var contents = new DungeonDraftJournal { FormatVersion = FineSuccessorRegistry.DraftJournal,
                    DraftId = Guid.NewGuid().ToString("N"), BaselineFingerprint = SpatialContractSha256.Compute(live.Session.GetCurrentBytes()),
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
                return true;
            }

            // One observation of elapsed wall time followed by every owed cut.
            internal void Observe(int seconds = 1)
            {
                Wall.Seconds += seconds;
                var accepted = DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(Path, Files, Live.Session, Context,
                    Profile, Time.CaptureForegroundObservation(Live.Session));
                Assert.That(accepted.IsSuccess, Is.True, accepted.Reason);
                Live = accepted;
                Time.AdoptFineForeground(Live);
                Drain();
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
            }

            // Verify and publish one occupied root at the current confirmed head.
            internal TransitionReport Transition(FineNativeBootstrap.OccupiedRootTransition prepared = null)
            {
                var report = new TransitionReport { BeforeBytes = Live.Session.GetCurrentBytes().Length, BeforeInputs = Reference.Inputs.Count };
                var transition = prepared ?? new FineNativeBootstrap.OccupiedRootTransition(Live.Session.GetCurrentBytes(), Context);
                var watch = Stopwatch.StartNew();
                while (!transition.Continue(16)) { report.Grants++; Assert.That(report.Grants, Is.LessThan(200000)); }
                report.ValidationMs = watch.Elapsed.TotalMilliseconds;
                watch.Restart();
                var published = DetachedCanonicalWriteAuthority.TransitionOccupiedFineRoot(Path, Files, Live.Session, Context, Profile, transition);
                report.PublishMs = watch.Elapsed.TotalMilliseconds;
                Assert.That(published.IsSuccess, Is.True, published.Reason);
                Live = published;
                Time.AdoptFineForeground(Live);
                Roots++;
                report.Result = published;
                report.AfterBytes = published.Session.GetCurrentBytes().Length;
                return report;
            }

            internal NativeCanonicalSaveResult ColdOpen(out double milliseconds, out int grants)
            {
                var context = NewContext(Time);
                var watch = Stopwatch.StartNew();
                var open = new DetachedCanonicalWriteAuthority.FineColdOpen(Path, Files, context, Profile);
                grants = 1;
                while (!open.Continue(11)) Assert.That(++grants, Is.LessThan(2000000));
                milliseconds = watch.Elapsed.TotalMilliseconds;
                Assert.That(open.Result.IsSuccess, Is.True, open.Result.Reason);
                return open.Result;
            }

            // Where the bytes of the current save go. Sizes only; nothing here changes state.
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
                    foreach (var field in record.Fields.Where(f => f.Key == "Template" || f.Key == "Primary" || f.Key == "Coordinator"))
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
                return $"envelope={handle.Envelope.Length} runtimeRecord={record} apparatus={apparatus} continuity={continuity} " +
                    $"live={live}/{liveBytes}B retired={retired}/{retiredBytes}B admissionBasis={basis}B receipts={receipts} " +
                    $"terminals={Execution?.TerminalCount}";
            }

            internal readonly struct ColdValidationHandle
            {
                internal readonly FineDetachedForeground Coordinator;
                internal readonly byte[] Envelope;
                internal ColdValidationHandle(FineDetachedForeground coordinator, byte[] envelope) { Coordinator = coordinator; Envelope = envelope; }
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
                var candidate = causal.CreateOccupiedTransition();
                var restored = new FineNativeBootstrap.ColdValidation(candidate, context);
                while (!restored.Continue(64)) { }
                var report = new StringBuilder();
                report.Append($"causal.IsExactHead={causal.IsExactHead} restored.IsExactHead={restored.IsExactHead} ");
                var a = (FineDetachedForeground)Get(Get(causal, "replay"), "Coordinator");
                var b = (FineDetachedForeground)Get(Get(restored, "replay"), "Coordinator");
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
                    report.Append($"party{pair.Key}:present={present},derived={same} ");
                }
                report.Append($"envelope={a.CaptureOccupiedRoot().AsSpan().SequenceEqual(b.CaptureOccupiedRoot())} ");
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

            // A fresh restore of the head, from which the coordinator can be measured.
            internal ColdValidationHandle Restored()
            {
                const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
                var validation = new FineNativeBootstrap.ColdValidation(Live.Session.GetCurrentBytes(), NewContext(Time));
                while (!validation.Continue(64)) { }
                object cursor = typeof(FineNativeBootstrap.ColdValidation).GetField("replay", any).GetValue(validation);
                var coordinator = (FineDetachedForeground)cursor.GetType().GetProperty("Coordinator", any).GetValue(cursor);
                return new ColdValidationHandle(coordinator, coordinator.CaptureOccupiedRoot());
            }
        }
    }
}
#endif
