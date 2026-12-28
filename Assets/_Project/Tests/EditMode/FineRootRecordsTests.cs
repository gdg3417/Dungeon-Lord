#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Root format revision 2 and 3 (P1 step 4): the occupied root's records. Primary segmentation and
    // reassembly, the runtime split into runtime, runtime-floor, history and floor-page records, the floor-key
    // rules (C8), the per-member floor order and the version gate. Pure: no Unity scene, no file system.
    public sealed class FineRootRecordsTests
    {
        const string A = "floor.a", B = "floor.b";

        static SpatialSerializedInputLimits Serial()
        {
            var loaded = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath));
            Assert.That(loaded.IsSuccess, Is.True, loaded.Reason);
            return loaded.Profile.Canonical.Serialized;
        }

        static byte[] Canonical(string json)
        {
            var limits = Serial();
            var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
            Assert.That(ContractJson.TryParse(Encoding.UTF8.GetBytes(json), limits, issues, out var node), Is.True, json);
            var writer = new ContractJsonWriter(limits);
            DetachedCompleteSaveContract.WriteCanonicalNode(writer, node);
            return writer.Finish();
        }

        // A two-floor schema-24 primary with every segmented member, in each member's canonical floor order.
        static string Primary(string corridor = null, string investment = null, string placements = null) =>
            "{\"spatialFloors\":[{\"FloorInstanceId\":\"" + A + "\",\"FloorIndex\":1},{\"FloorInstanceId\":\"" + B + "\",\"FloorIndex\":2}]," +
            "\"structuralLifecycleAndOwnership\":{\"Floors\":[{\"FloorInstanceId\":\"" + A + "\"},{\"FloorInstanceId\":\"" + B + "\"}],\"ReturnedContents\":[]}," +
            "\"structuralInvestment\":" + (investment ?? "[{\"StructureId\":\"" + A + ".room.1\"},{\"StructureId\":\"" + B + ".room.2\"}]") + "," +
            "\"corridorContent\":{\"Assignments\":" + (corridor ?? "[{\"FloorInstanceId\":\"" + A + "\",\"N\":1},{\"FloorInstanceId\":\"" + B + "\",\"N\":2}]") + "}," +
            "\"sharedBranchKnowledge\":{\"Records\":[]}," +
            "\"sharedFloorKnowledge\":{\"Records\":[{\"FloorInstanceId\":\"" + B + "\"}]}," +
            "\"fineRoomPlacements\":" + (placements ?? "[{\"FloorInstanceId\":\"" + A + "\",\"AssignmentId\":\"p.2\"},{\"FloorInstanceId\":\"" + B + "\",\"AssignmentId\":\"p.1\"}]") + "," +
            "\"monsterContinuity\":{\"Records\":[{\"AssignmentId\":\"z\"}]}," +
            "\"runHistory\":{\"LatestOutcome\":{\"RunId\":\"r2\"},\"RecentOutcomes\":[{\"RunId\":\"r1\"},{\"RunId\":\"r2\"}]}}";

        // The codec test runtime, made floor-consistent: two floors, every split list grouped by floor.
        static SaveData Runtime()
        {
            var r = FineRuntimeCodecTests.Runtime();
            var state = r.validatedCanonicalSpatialState;
            Assert.That(state?.Floors?.Length, Is.EqualTo(2));
            // The filler leaves null entries; a split list owns every element by its floor, so drop them.
            T[] Present<T>(T[] items) where T : class => items?.Where(item => item != null).ToArray();
            Assert.That(state.Floors.All(f => f != null), Is.True);
            if (state.LifecycleAndOwnership != null) state.LifecycleAndOwnership.Floors = Present(state.LifecycleAndOwnership.Floors);
            if (r.sharedBranchKnowledge != null) r.sharedBranchKnowledge.Records = Present(r.sharedBranchKnowledge.Records);
            if (r.sharedFloorKnowledge != null) r.sharedFloorKnowledge.Records = Present(r.sharedFloorKnowledge.Records);
            state.Floors[0].FloorInstanceId = A; state.Floors[0].FloorIndex = 1;
            state.Floors[1].FloorInstanceId = B; state.Floors[1].FloorIndex = 2;
            string Half<T>(T[] items, int i) => i < (items.Length + 1) / 2 ? A : B;
            if (state.LifecycleAndOwnership?.Floors != null)
                for (int i = 0; i < state.LifecycleAndOwnership.Floors.Length; i++)
                    state.LifecycleAndOwnership.Floors[i].FloorInstanceId = Half(state.LifecycleAndOwnership.Floors, i);
            if (r.corridorContent?.Assignments != null)
            {
                foreach (var item in r.corridorContent.Assignments) item.FloorInstanceId = A;
                r.corridorContent = PhaseFiveSaveContracts.Canonicalize(r.corridorContent);
            }
            if (r.sharedBranchKnowledge?.Records != null)
                for (int i = 0; i < r.sharedBranchKnowledge.Records.Length; i++)
                    r.sharedBranchKnowledge.Records[i].FloorInstanceId = Half(r.sharedBranchKnowledge.Records, i);
            if (r.sharedFloorKnowledge?.Records != null)
                for (int i = 0; i < r.sharedFloorKnowledge.Records.Length; i++)
                    r.sharedFloorKnowledge.Records[i].FloorInstanceId = Half(r.sharedFloorKnowledge.Records, i);
            return r;
        }

        static void Throws(TestDelegate action, string because)
        {
            try { action(); }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is InvalidOperationException)
            { return; }
            Assert.Fail("Expected a refusal: " + because);
        }

        [Test]
        public void PrimarySegmentsReassembleExactlyAndHoldOneRunPerFloor()
        {
            var bytes = Canonical(Primary());
            var split = FinePrimarySegments.Segment(bytes, Serial());
            Assert.That(split.Floors.Select(f => f.Id), Is.EqualTo(new[] { A, B }));
            Assert.That(split.Floors.All(f => f.Segments.Length == FinePrimarySegments.Members.Length), Is.True);
            Assert.That(split.History.Length, Is.EqualTo(2));
            CollectionAssert.AreEqual(bytes, FinePrimarySegments.Reassemble(split.Skeleton, split.Points, split.Floors, split.History));
            // Declared-global members stay in the skeleton.
            Assert.That(Encoding.UTF8.GetString(split.Skeleton), Does.Contain("\"monsterContinuity\""));
            Assert.That(Encoding.UTF8.GetString(split.Skeleton), Does.Not.Contain(A + ".room.1"));
        }

        [Test]
        public void PrimarySegmentationRefusesFloorsOutOfEachMembersOrder()
        {
            var serial = Serial();
            string a = "{\"FloorInstanceId\":\"" + A + "\",\"N\":1}", b = "{\"FloorInstanceId\":\"" + B + "\",\"N\":2}";
            Throws(() => FinePrimarySegments.Segment(Canonical(Primary(corridor: "[" + b + "," + a + "]")), serial), "floor id order");
            Throws(() => FinePrimarySegments.Segment(Canonical(Primary(corridor: "[" + a + "," + b + "," + a + "]")), serial), "non-contiguous");
            Throws(() => FinePrimarySegments.Segment(Canonical(Primary(corridor: "[{\"FloorInstanceId\":\"floor.c\"}]")), serial), "unknown floor");
            Throws(() => FinePrimarySegments.Segment(Canonical(Primary(investment: "[{\"StructureId\":\"room.1\"}]")), serial),
                "structure id without its floor prefix");
            Throws(() => FinePrimarySegments.Segment(Canonical(Primary(placements:
                "[{\"FloorInstanceId\":\"" + B + "\",\"AssignmentId\":\"p.1\"},{\"FloorInstanceId\":\"" + A + "\",\"AssignmentId\":\"p.2\"}]")), serial),
                "placements ordered by assignment id instead of floor first");
            Throws(() => FinePrimarySegments.Segment(Canonical(Primary().Replace("\"sharedBranchKnowledge\":{\"Records\":[]},", "")), serial),
                "a required member is missing");
            // The placement list alone may be absent (a template has none).
            string template = Primary().Replace(
                "\"fineRoomPlacements\":[{\"FloorInstanceId\":\"" + A + "\",\"AssignmentId\":\"p.2\"},{\"FloorInstanceId\":\"" + B + "\",\"AssignmentId\":\"p.1\"}],", "");
            Assert.DoesNotThrow(() => FinePrimarySegments.Segment(Canonical(template), serial));
        }

        [Test]
        public void RuntimeFloorKeysAreOrderedUniqueAndOwnEveryElement()
        {
            var r = Runtime();
            Assert.That(FineRuntimeCodec.Floors(r).Select(f => (f.Id, f.Index)), Is.EqualTo(new[] { (A, 1), (B, 2) }));
            var swapped = Runtime();
            swapped.validatedCanonicalSpatialState.Floors[0].FloorIndex = 3;
            Assert.Throws<FineCodecException>(() => FineRuntimeCodec.Floors(swapped), "floor indexes must ascend");
            var duplicate = Runtime();
            duplicate.validatedCanonicalSpatialState.Floors[1].FloorInstanceId = A;
            Assert.Throws<FineCodecException>(() => FineRuntimeCodec.Floors(duplicate), "floor ids are unique");
            var stranger = Runtime();
            Assume.That(stranger.sharedFloorKnowledge?.Records?.Length > 0, Is.True);
            stranger.sharedFloorKnowledge.Records[0].FloorInstanceId = "floor.c";
            Assert.Throws<FineCodecException>(() => Basis(stranger), "an element of an unknown floor");
            var interleaved = Runtime();
            Assume.That(interleaved.sharedFloorKnowledge.Records.Length >= 2, Is.True);
            interleaved.sharedFloorKnowledge.Records[0].FloorInstanceId = B;
            interleaved.sharedFloorKnowledge.Records[interleaved.sharedFloorKnowledge.Records.Length - 1].FloorInstanceId = A;
            Assert.Throws<FineCodecException>(() => Basis(interleaved), "floor groups out of the member's order");
        }

        static FineRecordReference Basis(SaveData runtime) =>
            FineRootRecords.Basis(new CandidateRecordResolver(FineRootTestLimits.Production.Store), runtime, FineRootTestLimits.Production);

        // Revision 3, 7.2 (C8): a runtime list whose elements name a floor or a dungeon position is split by floor
        // or declared global with its reason, so the global record cannot start to grow with floors unnoticed.
        [Test]
        public void EveryFloorKeyedRuntimeListIsSplitByFloorOrDeclaredGlobal()
        {
            var assembly = typeof(SaveData).Assembly;
            string[] keys = { "Floor", "Room", "Node", "Edge", "Assignment", "Structure", "Slot" };
            Type Element(Type type) => type.IsArray ? type.GetElementType() : type.IsGenericType ? type.GetGenericArguments()[0] : null;
            string Name(System.Reflection.FieldInfo field) => field.Name[0] == '<' ? field.Name.Substring(1, field.Name.IndexOf('>') - 1) : field.Name;
            bool Positioned(Type type, HashSet<Type> seen) => type.Assembly == assembly && !type.IsEnum && seen.Add(type) &&
                FineExactRuntime.Fields(type).Where(FineCodecGenerator.IsEncoded).Any(field =>
                    keys.Any(key => Name(field).IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    Positioned(Element(field.FieldType) ?? field.FieldType, seen));
            var found = new SortedSet<string>(StringComparer.Ordinal);
            var members = new HashSet<string>(StringComparer.Ordinal);
            void Walk(Type type, string at)
            {
                foreach (var field in FineExactRuntime.Fields(type).Where(FineCodecGenerator.IsEncoded))
                {
                    string path = at + Name(field);
                    members.Add(path);
                    var element = Element(field.FieldType);
                    if (element != null) { if (Positioned(element, new HashSet<Type>())) found.Add(path); }
                    else if (field.FieldType.Assembly == assembly && field.FieldType.IsClass) Walk(field.FieldType, path + ".");
                }
            }
            Walk(typeof(SaveData), "");
            TestContext.WriteLine(string.Join("\n", found));
            var declared = FineRuntimeCodec.SplitFields.Append(FineRuntimeCodec.HistoryField).Concat(FineRuntimeCodec.DeclaredGlobal.Keys).ToArray();
            bool Covers(string entry, string path) => path == entry || path.StartsWith(entry + ".", StringComparison.Ordinal);
            Assert.That(found.Where(path => !declared.Any(entry => Covers(entry, path))), Is.Empty, "Neither split by floor nor declared global");
            Assert.That(declared.Where(entry => !members.Contains(entry)), Is.Empty, "Declared, but no such member exists");
            Assert.That(FineRuntimeCodec.DeclaredGlobal.Values.All(reason => reason.Length > 20), Is.True);
        }

        // Revision 3, 7.2: members order floors by floor index or by floor id. Here the two orders differ.
        [Test]
        public void PrimaryReassemblesExactlyWhenFloorIndexOrderDiffersFromFloorIdOrder()
        {
            string first = "{\"FloorInstanceId\":\"" + A + "\",\"FloorIndex\":1}", second = "{\"FloorInstanceId\":\"" + B + "\",\"FloorIndex\":2}";
            string json = Primary();
            Assert.That(json, Does.Contain("[" + first + "," + second + "]"));
            json = json.Replace("[" + first + "," + second + "]", "[" + second.Replace(":2}", ":1}") + "," + first.Replace(":1}", ":2}") + "]");
            var bytes = Canonical(json);
            var split = FinePrimarySegments.Segment(bytes, Serial());
            Assert.That(split.Floors.Select(f => (f.Id, f.Index)), Is.EqualTo(new[] { (B, 1), (A, 2) }));
            CollectionAssert.AreEqual(bytes, FinePrimarySegments.Reassemble(split.Skeleton, split.Points, split.Floors, split.History));
        }

        // Owner decision 2026-12-18 (schema 24 only): every structure id starts with its own floor's id and ".".
        [Test]
        public void StructuralInvestmentIdsMustStartWithTheirOwnFloorsId()
        {
            SavedSpatialFloor Floor(string id, params string[] rooms) => new SavedSpatialFloor {
                FloorInstanceId = id, FloorIndex = 0, Layout = new FloorSpatialLayout {
                    Rooms = rooms.Select(room => new RoomSpatialInstance { RoomInstanceId = room }).ToArray(), Edges = Array.Empty<FloorRouteEdge>() } };
            string Refusal(params SavedSpatialFloor[] floors) => StructuralInvestment.NativeFloorPrefixRefusal(
                floors.SelectMany(floor => floor.Layout.Rooms).Select(room => new StructuralInvestmentRecord { StructureId = room.RoomInstanceId }).ToArray(),
                new DetachedCanonicalSpatialSaveState { Floors = floors });
            Assert.That(Refusal(Floor(A, A + ".room.1"), Floor(B, B + ".room.1")), Is.Null);
            Assert.That(Refusal(Floor(A, "room.1")), Is.EqualTo(StructuralInvestment.FloorPrefixReason), "no floor prefix");
            Assert.That(Refusal(Floor(A, A + "room.1")), Is.EqualTo(StructuralInvestment.FloorPrefixReason), "no separator");
            Assert.That(Refusal(Floor(A, B + ".room.1"), Floor(B)), Is.EqualTo(StructuralInvestment.FloorPrefixReason), "another floor's prefix");
            Assert.That(Refusal(Floor(A, A + ".room.1"), Floor(A + ".b", A + ".b.room.1")), Is.EqualTo(StructuralInvestment.FloorPrefixReason),
                "a floor id that begins another floor's ids");
            Assert.That(StructuralInvestment.NativeFloorPrefixRefusal(new[] { new StructuralInvestmentRecord { StructureId = A + ".room.9" } },
                new DetachedCanonicalSpatialSaveState { Floors = new[] { Floor(A, A + ".room.1") } }),
                Is.EqualTo(StructuralInvestment.FloorPrefixReason), "a structure the floor does not hold");
        }

        // The approved two-floor capacity counts every floor of the root, with or without coordinator counters.
        [Test]
        public void ARootManifestWithMoreThanTwoFloorsIsRefusedAndTwoAreRead()
        {
            const string C = "floor.c";
            var limits = FineRootTestLimits.Production;
            byte[] Manifest(CandidateRecordResolver sink, bool third)
            {
                var runtime = Runtime();
                string primary = Primary();
                if (third)
                {
                    var state = runtime.validatedCanonicalSpatialState;
                    var extra = Runtime().validatedCanonicalSpatialState.Floors[1];
                    extra.FloorInstanceId = C; extra.FloorIndex = 3;
                    state.Floors = state.Floors.Append(extra).ToArray();
                    runtime.spatialFloors = state.Floors;
                    string last = "{\"FloorInstanceId\":\"" + B + "\",\"FloorIndex\":2}";
                    Assert.That(primary, Does.Contain(last));
                    primary = primary.Replace(last, last + ",{\"FloorInstanceId\":\"" + C + "\",\"FloorIndex\":3}");
                }
                // Only one floor has counters: the capacity must not depend on them.
                var counters = new Dictionary<string, FineRootRecords.Counters>(StringComparer.Ordinal) { [A] = new FineRootRecords.Counters(1, 1, (0, 0, 0)) };
                var main = FineRootRecords.Main(sink, Canonical(primary), runtime, counters, limits, Serial());
                string zero = new string('0', 64);
                var w = new FineCodecWriter();
                w.String(FineSuccessorRegistry.Executable, 1024); w.String(FineSuccessorRegistry.ManifestSha256, 1024);
                w.String(zero, 1024); w.String(zero, 1024); w.I32(1); w.I64(0); w.I32(1); w.String(zero, 1024);
                w.Bool(false); w.String(null, 1024); w.I64(0); w.Presence(true); w.I64(0); w.I32(0);
                w.I64(0); w.I64(0); w.I64(0); w.I32(0); w.Presence(false); w.Presence(false); w.Presence(false); w.I32(0); w.Double(0);
                w.Reference(FineRootRecords.Opaque(sink, FineRecordKind.Template, new byte[] { 1 }, limits.Store));
                w.Reference(main.Primary); w.Reference(main.Runtime);
                w.Reference(FineRootRecords.Opaque(sink, FineRecordKind.Apparatus, new byte[] { 1 }, limits.Store));
                w.Reference(FineRootRecords.Opaque(sink, FineRecordKind.Continuity, new byte[] { 1 }, limits.Store));
                w.Count(0, limits.Store.ExpeditionReferences);
                return w.Frame(FineRecordKind.Manifest, FineRecordKind.Version);
            }
            var two = new CandidateRecordResolver(limits.Store);
            Assert.DoesNotThrow(() => FineDetachedForeground.ReadRootManifest(Manifest(two, false), two, limits, Serial()));
            var three = new CandidateRecordResolver(limits.Store);
            var refused = Assert.Throws<InvalidDataException>(() => FineDetachedForeground.ReadRootManifest(Manifest(three, true), three, limits, Serial()));
            Assert.That(refused.Message, Is.EqualTo(FineDetachedForeground.RootFloorCapacity));
        }

        [Test]
        public void AdmissionBasisSplitsIntoPagedRecordsAndReadsBackExactly()
        {
            var limits = FineRootTestLimits.Production;
            var live = Runtime();
            var sink = new CandidateRecordResolver(limits.Store);
            var reference = FineRootRecords.Basis(sink, live, limits);
            var restored = FineRootRecords.ReadBasis(sink, reference, limits);
            CollectionAssert.AreEqual(FineRootRecords.Full(live, limits.Codec), FineRootRecords.Full(restored, limits.Codec));
            Assert.That(FineExactRuntime.Difference(live, restored), Is.Null);
            Assert.That(ReferenceEquals(restored.spatialFloors, restored.validatedCanonicalSpatialState.Floors), Is.True);
            // Same runtime, same records: the split is deterministic.
            Assert.That(FineRootRecords.Basis(sink, Runtime(), limits).Equals(reference), Is.True);
            var closure = FineRecordClosure.Compute(new[] { reference }, sink, limits.Store);
            Assert.That(closure.Records.Select(r => r.Reference.Kind).Distinct().OrderBy(k => k, StringComparer.Ordinal),
                Is.SupersetOf(new[] { FineRecordKind.FloorPage, FineRecordKind.Runtime, FineRecordKind.RuntimeFloor }));
        }

        [Test]
        public void MainRootRecordsReassembleThePrimaryTheRuntimeAndTheCounters()
        {
            var limits = FineRootTestLimits.Production;
            var primary = Canonical(Primary());
            var runtime = Runtime();
            var counters = new Dictionary<string, FineRootRecords.Counters>(StringComparer.Ordinal) {
                [B] = new FineRootRecords.Counters(4, 5, (6, 7, 8))
            };
            var sink = new CandidateRecordResolver(limits.Store);
            var main = FineRootRecords.Main(sink, primary, runtime, counters, limits, Serial());
            var read = FineRootRecords.ReadMain(sink, main.Primary, main.Runtime, limits);
            CollectionAssert.AreEqual(primary, read.Primary);
            Assert.That(FineRootRecords.Same(runtime, read.Runtime, limits.Codec), Is.True);
            Assert.That(read.Floors, Is.EqualTo(2));
            Assert.That(read.Counters.Keys, Is.EquivalentTo(new[] { B }));
            Assert.That(read.Counters[B].Maintained, Is.EqualTo((6L, 7L, 8L)));
            // Counters for a floor the runtime does not hold are refused at capture.
            Throws(() => FineRootRecords.Main(new CandidateRecordResolver(limits.Store), primary, runtime,
                new Dictionary<string, FineRootRecords.Counters> { ["floor.c"] = default }, limits, Serial()), "unknown floor counters");
            // A primary whose floors differ from the runtime's is refused.
            Throws(() => FineRootRecords.Main(new CandidateRecordResolver(limits.Store), Canonical(Primary().Replace("\"FloorIndex\":2", "\"FloorIndex\":3")),
                runtime, counters, limits, Serial()), "primary and runtime floors differ");
        }

        // Owner-approved deviation from revision 2 section 4.1 rule 1 (2026-12-19): only a zero-length T[] may be
        // shared. A shared non-empty array, or a shared List<T> even when empty, is still refused.
        [Test]
        public void OnlyAZeroLengthArrayMayBeSharedInACapture()
        {
            var bounds = FineRootTestLimits.Production.Codec;
            void Twice(object value)
            {
                var capture = new FineCodecCapture(bounds);
                var writer = new FineCodecWriter();
                Assert.That(capture.Enter(writer, value, value.GetType()), Is.True);
                capture.Enter(writer, value, value.GetType());
            }
            Assert.DoesNotThrow(() => Twice(Array.Empty<string>()));
            Assert.DoesNotThrow(() => Twice(new string[0]));
            Assert.That(Assert.Throws<FineCodecException>(() => Twice(new[] { "a" })).Message, Is.EqualTo(FineCodec.SharedReferenceReason));
            Assert.That(Assert.Throws<FineCodecException>(() => Twice(new List<string>())).Message, Is.EqualTo(FineCodec.SharedReferenceReason));
            Assert.That(Assert.Throws<FineCodecException>(() => Twice(new List<string> { "a" })).Message, Is.EqualTo(FineCodec.SharedReferenceReason));
            Assert.That(FineCodecCapture.NewArray<string>(0), Is.SameAs(Array.Empty<string>()));
            Assert.That(FineCodecCapture.NewArray<string>(1), Is.Not.SameAs(FineCodecCapture.NewArray<string>(1)));
        }

        [Test]
        public void ASharedEmptyArrayRestoresToTheSameEncodingAndASharedNonEmptyArrayIsRefused()
        {
            var bounds = FineRootTestLimits.Production.Codec;
            var runtime = Runtime();
            var outcome = runtime.runHistory?.LatestOutcome;
            Assume.That(outcome?.LootSummary != null && outcome.LootExtractionSummary != null, Is.True);
            // The game's own pattern (RunSimulationService): one empty singleton in three fields.
            var empty = Array.Empty<string>();
            outcome.LootSummary.GeneratedItemIds = empty;
            outcome.LootExtractionSummary.ExtractedItemIds = empty;
            outcome.LootExtractionSummary.LostItemIds = empty;
            byte[] encoded = FineRootRecords.Full(runtime, bounds);
            var restored = FineRootRecords.ReadFull(encoded, bounds);
            CollectionAssert.AreEqual(encoded, FineRootRecords.Full(restored, bounds));
            var back = restored.runHistory.LatestOutcome;
            Assert.That(back.LootSummary.GeneratedItemIds, Is.SameAs(Array.Empty<string>()));
            Assert.That(back.LootExtractionSummary.ExtractedItemIds, Is.SameAs(Array.Empty<string>()));
            Assert.That(back.LootExtractionSummary.LostItemIds, Is.SameAs(Array.Empty<string>()));
            // Separate empty arrays encode identically to a shared one.
            outcome.LootExtractionSummary.LostItemIds = new string[0];
            CollectionAssert.AreEqual(encoded, FineRootRecords.Full(runtime, bounds));
            var items = new[] { "item.1" };
            outcome.LootExtractionSummary.ExtractedItemIds = items;
            outcome.LootExtractionSummary.LostItemIds = items;
            Assert.That(Assert.Throws<FineCodecException>(() => FineRootRecords.Full(runtime, bounds)).Message,
                Is.EqualTo(FineCodec.SharedReferenceReason));
        }

        // Owner-approved design addition (2026-12-19): RunHistoryState.LatestOutcome is a conditional alias of the
        // last RecentOutcomes entry. One shared-reference check covers every record of a runtime.
        static SaveData WithAppended(out RunOutcomeRecord appended)
        {
            var runtime = Runtime();
            Assume.That(runtime.runHistory?.RecentOutcomes?.Length > 0, Is.True);
            appended = FineRuntimeCodecTests.Runtime().runHistory.RecentOutcomes[0];
            appended.RunId = "run.appended";
            runtime.runHistory.AppendOutcome(appended, 100);
            Assert.That(runtime.runHistory.LatestOutcome, Is.SameAs(runtime.runHistory.RecentOutcomes.Last()));
            return runtime;
        }

        static SaveData SplitRoundTrip(SaveData runtime)
        {
            var limits = FineRootTestLimits.Production;
            var sink = new CandidateRecordResolver(limits.Store);
            return FineRootRecords.ReadBasis(sink, FineRootRecords.Basis(sink, runtime, limits), limits);
        }

        [Test]
        public void LatestOutcomeThatIsTheLastHistoryEntryIsReconnectedAndAnyOtherIsWrittenInFull()
        {
            var bounds = FineRootTestLimits.Production.Codec;
            // Flag set: the same object. Its body is omitted and both decoders reconnect it.
            var aliased = WithAppended(out _);
            byte[] encoded = FineRootRecords.Full(aliased, bounds);
            foreach (var restored in new[] { FineRootRecords.ReadFull(encoded, bounds), SplitRoundTrip(aliased) })
            {
                Assert.That(restored.runHistory.LatestOutcome, Is.SameAs(restored.runHistory.RecentOutcomes.Last()));
                CollectionAssert.AreEqual(encoded, FineRootRecords.Full(restored, bounds));
            }
            // Flag clear: a distinct latest outcome with equal content is written in full and stays distinct.
            var distinct = WithAppended(out _);
            distinct.runHistory.LatestOutcome = FineRootRecords.ReadFull(FineRootRecords.Full(distinct, bounds), bounds)
                .runHistory.RecentOutcomes.Last();
            Assert.That(distinct.runHistory.LatestOutcome, Is.Not.SameAs(distinct.runHistory.RecentOutcomes.Last()));
            byte[] full = FineRootRecords.Full(distinct, bounds);
            Assert.That(full.Length, Is.GreaterThan(encoded.Length), "the body is written when it is not the same object");
            foreach (var restored in new[] { FineRootRecords.ReadFull(full, bounds), SplitRoundTrip(distinct) })
            {
                Assert.That(restored.runHistory.LatestOutcome, Is.Not.SameAs(restored.runHistory.RecentOutcomes.Last()));
                CollectionAssert.AreEqual(full, FineRootRecords.Full(restored, bounds));
            }
            // A flag set over an empty history is refused on decode.
            Assert.Throws<FineCodecException>(() => FineCodecCapture.ReadLastAlias(Array.Empty<RunOutcomeRecord>()));
            Assert.Throws<FineCodecException>(() => FineCodecCapture.ReadLastAlias<RunOutcomeRecord>(null));
        }

        [Test]
        public void ASharedObjectAcrossTheRecordsOfOneRuntimeIsRefused()
        {
            var limits = FineRootTestLimits.Production;
            void Refused(SaveData runtime, string because)
            {
                var error = Assert.Throws<FineCodecException>(() =>
                    FineRootRecords.Basis(new CandidateRecordResolver(limits.Store), runtime, limits), because);
                Assert.That(error.Message, Is.EqualTo(FineCodec.SharedReferenceReason), because);
            }
            // The latest outcome shared with an earlier history record (global record and history record).
            var earlier = WithAppended(out _);
            earlier.runHistory.LatestOutcome = earlier.runHistory.RecentOutcomes[0];
            Refused(earlier, "latest outcome shared with a history entry that is not the last");
            // One outcome in two history records.
            var twice = WithAppended(out var appended);
            twice.runHistory.RecentOutcomes[0] = appended;
            Refused(twice, "one outcome in two history records");
            // A non-empty array shared between two history records.
            var inner = WithAppended(out _);
            var outcomes = inner.runHistory.RecentOutcomes;
            Assume.That(outcomes[0].LootExtractionSummary != null && outcomes[outcomes.Length - 1].LootExtractionSummary != null, Is.True);
            outcomes[0].LootExtractionSummary.LostItemIds = new[] { "item.shared" };
            outcomes[outcomes.Length - 1].LootExtractionSummary.LostItemIds = outcomes[0].LootExtractionSummary.LostItemIds;
            Refused(inner, "a non-empty array shared across history records");
            // A part of floor A's record shared into floor B's record (two runtime-floor records).
            var floor = Runtime();
            var floors = floor.validatedCanonicalSpatialState.Floors;
            var part = FineExactRuntime.Fields(typeof(SavedSpatialFloor)).FirstOrDefault(f => FineCodecGenerator.IsEncoded(f) &&
                !f.FieldType.IsValueType && f.FieldType != typeof(string) && f.GetValue(floors[0]) is object value &&
                !(value is Array array && array.Length == 0));
            Assume.That(part, Is.Not.Null);
            part.SetValue(floors[1], part.GetValue(floors[0]));
            Refused(floor, "one object in two floor records");
        }

        // Equivalence: a restored runtime takes the completed run's fingerprint update exactly as the uninterrupted
        // twin does, history entry included. Before the alias, a restore split the two objects (v1 did too).
        [Test]
        public void FingerprintUpdateAfterRestoreMatchesTheUninterruptedTwinIncludingTheHistoryEntry()
        {
            var bounds = FineRootTestLimits.Production.Codec;
            var twin = WithAppended(out _);
            var restoredFull = FineRootRecords.ReadFull(FineRootRecords.Full(WithAppended(out _), bounds), bounds);
            var restoredSplit = SplitRoundTrip(WithAppended(out _));
            foreach (var runtime in new[] { twin, restoredFull, restoredSplit })
            {
                DetachedCanonicalWriteAuthority.RecordLayoutFingerprint(runtime, "layout.fingerprint");
                DetachedCanonicalWriteAuthority.RecordCorridorFingerprint(runtime, "corridor.fingerprint");
            }
            foreach (var restored in new[] { restoredFull, restoredSplit })
            {
                Assert.That(FineRootRecords.Same(twin, restored, bounds), Is.True);
                foreach (var outcome in new[] { restored.runHistory.LatestOutcome, restored.runHistory.RecentOutcomes.Last() })
                {
                    Assert.That(outcome.PresentationLayoutFingerprint, Is.EqualTo(twin.runHistory.RecentOutcomes.Last().PresentationLayoutFingerprint));
                    Assert.That(outcome.PresentationCorridorFingerprint, Is.EqualTo(twin.runHistory.RecentOutcomes.Last().PresentationCorridorFingerprint));
                }
                Assert.That(restored.runHistory.RecentOutcomes.Last().PresentationLayoutFingerprint, Is.EqualTo("layout.fingerprint"));
            }
            // Control: had the restore split the two objects, the history entry would miss the update.
            var split = WithAppended(out _);
            split.runHistory.LatestOutcome = FineRootRecords.ReadFull(FineRootRecords.Full(split, bounds), bounds).runHistory.RecentOutcomes.Last();
            DetachedCanonicalWriteAuthority.RecordLayoutFingerprint(split, "layout.fingerprint");
            Assert.That(split.runHistory.RecentOutcomes.Last().PresentationLayoutFingerprint, Is.Not.EqualTo("layout.fingerprint"));
        }

        [Test]
        public void UnknownKindsVersionsAndMissingRecordsAreRefused()
        {
            var limits = FineRootTestLimits.Production;
            var sink = new CandidateRecordResolver(limits.Store);
            var reference = FineRootRecords.Basis(sink, Runtime(), limits);
            var nextVersion = new FineRecordReference(reference.Kind, (ushort)(reference.KindVersion + 1), reference.Digest);
            Throws(() => FineRootRecords.ReadBasis(sink, nextVersion, limits), "a later kind version");
            var otherKind = new FineRecordReference(FineRecordKind.History, reference.KindVersion, reference.Digest);
            Throws(() => FineRootRecords.ReadBasis(sink, otherKind, limits), "another kind under the same digest");
            Throws(() => FineRootRecords.ReadBasis(new CandidateRecordResolver(limits.Store), reference, limits), "records not present");
            var frame = sink.Read(reference).Bytes;
            Assert.Throws<FineCodecException>(() => FineCodecFrame.Read(frame, FineRecordKind.Runtime, (ushort)(FineRecordKind.Version + 1),
                limits.Store.RuntimeBytes, FineRecordKind.MaximumReferences(FineRecordKind.Runtime, limits.Store)));
            Assert.That(FineNativeBootstrap.OccupiedRootKind, Is.EqualTo("fine.root.occupied.v4"));
        }
    }
}
#endif
