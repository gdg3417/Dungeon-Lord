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
            Assert.That(FineNativeBootstrap.OccupiedRootKind, Is.EqualTo("fine.root.occupied.v2"));
        }
    }
}
