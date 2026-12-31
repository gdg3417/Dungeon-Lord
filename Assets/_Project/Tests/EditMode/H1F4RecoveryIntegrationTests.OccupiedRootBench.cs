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
    // A reusable two-floor workbench on the production limits profile. It plays one real native save on the calling
    // thread with the running dungeon and the timed-save writer that the game uses.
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
            internal DetachedCurrentTargetValidationContext Context;
            // The save on disk as a new game session opens it, and the dungeon that play continues from. A saving bench
            // plays on from the reopened save every time, so that anything a save loses shows. A twin never saves.
            internal NativeCanonicalSaveResult Live;
            internal FineNativeBootstrap.RunningDungeon Dungeon;
            internal bool Saves = true;
            internal string First = "compat.floor.00", Second = "canonical.floor.01";
            internal SaveSpatialMigrationLimitsProfile Profile => Fixture.Profile;
            internal SpatialSerializedInputLimits Limits => Fixture.Profile.Canonical.Serialized;
            internal int Admissions;
            internal FineDetachedForeground.NativeExecution Execution => Dungeon.Core.CaptureNativeExecution();

            internal DetachedCurrentTargetValidationContext NewContext(FineRootLimits rootLimits = null, string records = null)
            {
                var target = new DetachedCurrentTargetValidationContext(Inputs.Compatibility, Fixture.Production,
                    LegacyGameplayConfigurationContract.SerializeCanonical(Inputs.Configuration), Fixture.Profile.Canonical,
                    Inputs.Occupancy, monsterRecovery: Inputs.Monsters);
                target.BindRecoveryInputs(Inputs);
                target.BindFineNative(Manifest, contentPricing: Acquisition, removalPolicy: Fixture.RemovalPolicy, floors: Floors, rootLimits: rootLimits ?? FineRootTestLimits.Production);
                if (Path != null) target.BindFineStore(Path, Files, records);
                return target;
            }

            // The adverse build is the fullest two-floor layout today's native commands can make: one basic room on the
            // first floor, the large chamber on the second, and long corridors with every trap slot researched. It has no
            // content yet, and test prices of one mana so that storage can be filled to the record cap.
            // `single` stops after the first floor and its bare room, with the mana to build the second floor in play.
            // `fresh` starts without any finished research, as the real game does.
            internal static OccupiedRootBench Build(bool adverse = false, bool single = false, byte[] manifest = null, bool fresh = false, params string[] learned)
            {
                if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("gd66.test.windows_only");
                var b = new OccupiedRootBench();
                var profile = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile
                    .ForNative(FineRootTestLimits.Production.Store);
                b.Fixture = Fixture.Create("\"lastSavedUtcUnix\":100", productionTrapRules: true, workloadProfile: profile);
                b.Inputs = WithActiveMana(b.Fixture, traps: true, monsterology: true, revival: RevivalConfiguration(false));
                const string research = "Assets/_Project/Data/Production/Research/Dungeon_Builder_Research_Export_Bundle/architecture/";
                b.Floors = new FineFloorConstructionRules(File.ReadAllBytes("Assets/_Project/Resources/floor_construction_profiles.json"),
                    File.ReadAllBytes(research + "research_nodes.json"), File.ReadAllBytes(research + "tables.json"),
                    b.Fixture.Production, b.Fixture.Profile.Canonical);
                b.Manifest = manifest ?? File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
                var balance = JsonUtility.FromJson<ContentAcquisitionEconomyConfiguration>(
                    File.ReadAllText("Assets/_Project/Resources/content_acquisition_economy.json"));
                balance.StartingMana = adverse || single ? 1000 : 750;
                if (adverse) foreach (var price in balance.Prices) price.Mana = 1;
                Assert.That(ContentAcquisitionEconomySnapshot.TryCreate(balance, b.Inputs.Economy, b.Fixture.Profile.Canonical,
                    out b.Acquisition), Is.True);
                var initial = new SaveData { completedResearch = new CompletedResearchState { ProjectIds = adverse
                    ? new[] { "ac_100", "research.project.corridor_trap_capacity_i", "research.project.corridor_trap_capacity_ii", "research.project.m7_a2_scaffold" }
                    : (fresh ? Array.Empty<string>() : new[] { "ac_100" }).Concat(learned).ToArray() } };
                string directory = System.IO.Path.Combine(Application.persistentDataPath, "fine-bench-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(directory);
                b.Path = System.IO.Path.GetFullPath(System.IO.Path.Combine(directory, "save.json"));
                var preflight = SpatialMigrationFileSystemSelector.Evaluate(b.Path);
                Assert.That(preflight.IsSupported, Is.True, preflight.Reason);
                b.Files = new RecordingFileSystem(preflight.FileSystem);
                var started = CreateHeld(b.Path, b.Files, initial, b.Fixture.Production,
                    b.Fixture.Profile, b.Acquisition, b.Inputs, new UnixTimePoint(100, 0), b.Manifest, b.Floors);
                Assert.That(started.IsSuccess, Is.True, started.Reason);

                b.Open();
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
                b.Act(FineNativeBootstrap.PlayerActionKind.Starter, FineStarterDraftJournal.Command(intent, 1));
                if (single) return b;
                b.Act(FineNativeBootstrap.PlayerActionKind.FloorShell);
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
                b.Act(FineNativeBootstrap.PlayerActionKind.FloorLayout, layout.Command(1));
                b.Act(FineNativeBootstrap.PlayerActionKind.FloorActivation);
                if (adverse) return b;
                var roomContent = new FineRoomContentIntent { FloorInstanceId = b.Second, PriceIdentity = b.Acquisition.Identity,
                    Purchases = new[] {
                        b.Buy(newRoom, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId, 0, 0),
                        b.Buy(newRoom, MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId, 2, 0),
                        b.Buy(newRoom, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.BasicLootNodeOptionId, 6, 6)
                    } };
                b.Act(FineNativeBootstrap.PlayerActionKind.RoomContent, roomContent.Command(1));
                return b;
            }

            // Open the save on disk like a new game session, and continue from it.
            internal void Open()
            {
                Context = NewContext();
                Adopt(OpenHeld(Path, Files, Context, Profile));
            }

            internal void Adopt(NativeCanonicalSaveResult opened)
            {
                Assert.That(opened.IsSuccess, Is.True, opened.Reason);
                Live = opened;
                Dungeon = Proof(opened).Run();
                Dungeon.StartVisitors(Validated);
            }

            void Act(FineNativeBootstrap.PlayerActionKind kind, DungeonDraftCommand command = null) =>
                Adopt(CommitDraft(Path, Files, Live, Context, Profile, kind, command, Paid));

            FineAcceptedInputReceipt Head => ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(Path, Files);
            internal DetachedCompleteSaveValidationResult Validated() => Dungeon.BuildSave(Head, Head.Wall, Profile, () => { }).Validated;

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
                var trial = Dungeon.Copy();
                try { trial.Apply(FineNativeBootstrap.PlayerActionKind.ManualAdmission, null, Validated); }
                catch (Exception error) when (error is InvalidDataException || error is InvalidOperationException) { return false; }
                Dungeon = trial;
                Dungeon.StartVisitors(Validated);
                Admissions++;
                if (Saves) Save();
                return true;
            }

            // Play, then save once.
            internal void Observe(int seconds = 1)
            {
                Wall.Seconds += seconds;
                Dungeon.Advance(Dungeon.PlayedThrough + seconds * 1000L, Validated);
                if (Saves) Save();
            }

            internal sealed class SaveReport
            {
                internal double BuildMs, WriteMs;
                internal long DocumentBytes;
                // The save's records live beside the document.
                internal StoreCost Store;
                internal int NewRecords;
                internal long NewRecordBytes;
                public override string ToString() => $"buildMs={BuildMs:F0} writeMs={WriteMs:F0} document={DocumentBytes} written={NewRecords}/{NewRecordBytes}B {Store}";
            }

            // One timed save of the dungeon as it is now, reopened from disk.
            internal SaveReport Save()
            {
                var before = Store();
                var head = Head;
                var wall = new UnixTimePoint(Wall.Seconds, Wall.Fraction);
                var watch = Stopwatch.StartNew();
                var saved = Dungeon.BuildSave(head, wall.CompareTo(head.Wall) < 0 ? head.Wall : wall, Profile, () => { });
                var report = new SaveReport { BuildMs = watch.Elapsed.TotalMilliseconds, DocumentBytes = saved.Document.Length };
                var writer = Writer(this, Live);
                watch.Restart();
                Assert.That(writer.Write(saved), Is.EqualTo(TimedSaveOutcome.Done), writer.Diagnostic);
                report.WriteMs = watch.Elapsed.TotalMilliseconds;
                var opened = OpenHeld(Path, Files, Context, Profile);
                Assert.That(opened.IsSuccess, Is.True, opened.Reason);
                CollectionAssert.AreEqual(saved.Document, opened.Session.GetCurrentBytes());
                Adopt(opened);
                report.Store = Store();
                foreach (var record in report.Store.Records.Where(r => !before.Records.ContainsKey(r.Key)))
                { report.NewRecords++; report.NewRecordBytes += record.Value.Bytes; }
                return report;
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

            internal NativeCanonicalSaveResult ColdOpen(out double milliseconds)
            {
                var watch = Stopwatch.StartNew();
                var opened = OpenHeld(Path, Files, NewContext(), Profile);
                milliseconds = watch.Elapsed.TotalMilliseconds;
                Assert.That(opened.IsSuccess, Is.True, opened.Reason);
                return opened;
            }

            // The canonical primary text of the committed head (test diagnostics only).
            internal string PrimaryText()
            {
                const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
                var root = (ContractJsonNode)typeof(FineNativeBootstrap).GetMethod("ReadRoot", any).Invoke(null, new object[] { Live.Session.GetCurrentBytes(), Limits, true });
                var writer = new ContractJsonWriter(new SpatialSerializedInputLimits(int.MaxValue / 4, 1000000, 1000000, int.MaxValue / 4, 8));
                DetachedCompleteSaveContract.WriteCanonicalNode(writer, root.Fields[2].Value);
                return Encoding.UTF8.GetString(writer.Finish());
            }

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

            // An exact copy of the folder set on disk, opened cold and played through the same time without ever saving.
            internal OccupiedRootBench Twin()
            {
                var t = new OccupiedRootBench { Fixture = Fixture, Inputs = Inputs, Manifest = Manifest, Floors = Floors, Acquisition = Acquisition, Saves = false };
                string source = System.IO.Path.GetDirectoryName(Path), directory = source + "-twin-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                Directory.CreateDirectory(directory);
                RestoreDirectory(directory, DirectoryState(source));
                t.Path = System.IO.Path.Combine(directory, System.IO.Path.GetFileName(Path));
                var preflight = SpatialMigrationFileSystemSelector.Evaluate(t.Path);
                Assert.That(preflight.IsSupported, Is.True, preflight.Reason);
                t.Files = new RecordingFileSystem(preflight.FileSystem);
                t.Wall.Seconds = Wall.Seconds; t.Wall.Fraction = Wall.Fraction;
                t.Open();
                CollectionAssert.AreEqual(Live.Session.GetCurrentBytes(), t.Live.Session.GetCurrentBytes());
                return t;
            }

            internal FineDetachedForeground Coordinator() => Dungeon.Core;

            internal static SaveData RuntimeOf(FineDetachedForeground coordinator)
            {
                const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
                object state = typeof(FineDetachedForeground).GetField("confirmed", any).GetValue(coordinator);
                return (SaveData)state.GetType().GetField("Runtime", any).GetValue(state);
            }

            // Saving and reopening changes nothing: this bench and a twin that never saved hold the same dungeon, field by
            // field (floating point by bits), and capture the same records byte for byte.
            internal void AssertSameExecution(OccupiedRootBench twin)
            {
                AssertSameDungeon(twin.Dungeon, Dungeon, "against play that was never saved");
                CollectionAssert.AreEqual(CaptureRoot(twin.Dungeon.Core), CaptureRoot(Dungeon.Core), "Exact manifest");
                Assert.That(Execution?.Identity, Is.EqualTo(twin.Execution?.Identity), "Execution commitment");
            }

            internal static System.Collections.IDictionary ConfirmedExpeditions(FineDetachedForeground coordinator)
            {
                const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
                object confirmed = typeof(FineDetachedForeground).GetField("confirmed", any).GetValue(coordinator);
                return (System.Collections.IDictionary)confirmed.GetType().GetField("Expeditions", any).GetValue(confirmed);
            }
        }
    }
}
#endif
