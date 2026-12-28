#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // Two parties on two floors, saved and reopened at the moments that are hard to restore, and forged saves of them.
    public partial class H1F4RecoveryIntegrationTests
    {
        // Lets parties in until one is on each floor.
        static (int Incumbent, int Incoming) TwoPartiesOnTwoFloors(OccupiedRootBench bench)
        {
            for (int step = 0; ; step++)
            {
                Assert.That(step, Is.LessThan(6000), "No two-floor overlap was reached.");
                var floors = bench.Dungeon.Core.ObserveOccupiedFloors();
                if (!floors.ContainsKey(bench.First))
                {
                    int next = bench.Dungeon.Core.NextSequence;
                    Assert.That(bench.Admit(), Is.True);
                    if (floors.TryGetValue(bench.Second, out var explorer))
                    {
                        var together = bench.Dungeon.Core.ObserveOccupiedFloors();
                        Assert.That(together[bench.Second].Sequence, Is.EqualTo(explorer.Sequence));
                        Assert.That(together[bench.First].Sequence, Is.EqualTo(next));
                        Assert.That(together[bench.First].AdmittedAt.CompareTo(together[bench.Second].AdmittedAt), Is.Positive);
                        return (explorer.Sequence, next);
                    }
                }
                bench.Dungeon.Advance(bench.Dungeon.PlayedThrough + 100, () => throw new InvalidOperationException());
            }
        }

        [Test, Timeout(840000)]
        public void H1FineNativeConcurrentColdReopenAndWaitingLanding()
        {
            var bench = OccupiedRootBench.Build();
            bench.Saves = false;
            var (incumbent, incoming) = TwoPartiesOnTwoFloors(bench);
            int terminals = bench.Dungeon.Core.NativeTerminalCount, expectedNext = bench.Dungeon.Core.NextSequence;
            var refused = bench.Dungeon.Copy();
            Assert.Throws<InvalidOperationException>(() => refused.Apply(FineNativeBootstrap.PlayerActionKind.ManualAdmission, null, null), "Both floors are taken.");
            Assert.That(bench.Dungeon.Core.NextSequence, Is.EqualTo(expectedNext));

            var twin = bench.Dungeon.Copy();
            string secondTrap = bench.Live.Validation.State.Floors.Single(item => item.FloorIndex == 1).RoomContents.Assignments
                .Single(item => item.CategoryId == MvpDungeonPlacementIds.TrapCategoryId).AssignmentId;
            FineDetachedForeground.FloorObservation Reopened(string what)
            {
                string identity = bench.Execution.Identity;
                bench.Save();
                Assert.That(bench.Live.Validation.FinePublication.Execution.Identity, Is.EqualTo(identity), what);
                Assert.That(bench.Execution.Identity, Is.EqualTo(identity), what);
                bench.Execution.OccupiedFloors.TryGetValue(bench.First, out var view);
                return view;
            }
            Reopened("together");
            Assert.That(bench.Execution.OccupiedFloors.Count, Is.EqualTo(2));
            bool waited = false, crossing = false, landed = false, crossedTrap = false, recovered = false;
            for (int step = 0; !landed || bench.Dungeon.Core.NativeTerminalCount < terminals + 2; step++)
            {
                Assert.That(step, Is.LessThan(6000), $"waited={waited} crossing={crossing} landed={landed} terminals={bench.Dungeon.Core.NativeTerminalCount}");
                bench.Dungeon.Advance(bench.Dungeon.PlayedThrough + 50, () => throw new InvalidOperationException());
                var floors = bench.Dungeon.Core.ObserveOccupiedFloors();
                if (floors.TryGetValue(bench.First, out var queued) && queued.Sequence == incoming)
                {
                    if (queued.WaitingForDestination && !waited)
                    {
                        waited = true;
                        var confirmed = Reopened("waiting for vacancy");
                        Assert.That(confirmed.WaitingForDestination, Is.True);
                        Assert.That(ProductionDungeonController.FineActivityKey(confirmed), Is.EqualTo("ui.living.waiting"));
                    }
                    else if (queued.TransferDue.IsInitialized && !queued.WaitingForDestination && !crossing)
                    {
                        crossing = true;
                        var confirmed = Reopened("released during crossing");
                        Assert.That(confirmed.TransferDue, Is.EqualTo(queued.TransferDue));
                        Assert.That(ProductionDungeonController.FineActivityKey(confirmed), Is.EqualTo("ui.living.pending.FloorTransferReleased"));
                        Assert.That(bench.Execution.OccupiedFloors.ContainsKey(bench.Second), Is.False);
                    }
                }
                bool ready = bench.Dungeon.Core.Ready(secondTrap);
                crossedTrap |= !ready;
                if (floors.TryGetValue(bench.Second, out var occupant) && occupant.Sequence == incoming) { landed = true; recovered |= ready; }
            }
            Assert.That(waited, Is.True, "The incoming party must wait while the incumbent holds the second floor.");
            Assert.That(crossing, Is.True, "A release must leave a distinct in-flight transfer with source occupation.");
            Assert.That(crossedTrap && recovered, Is.True, "The spent destination trap must be restored before the incoming landing.");
            Reopened("finished");
            twin.Advance(bench.Dungeon.PlayedThrough, () => throw new InvalidOperationException());
            AssertSameDungeon(twin, bench.Dungeon, "saved while waiting and crossing, or never");
            TestContext.WriteLine($"native concurrent runs={incumbent},{incoming}, playedMs={bench.Dungeon.PlayedThrough}");
        }

        // Every way to change a save of two concurrent parties, re-signed so that it is consistent in itself, is refused
        // when the save is opened, or for what opening cannot know by the checks before it is written.
        [Test, Timeout(840000)]
        public void H1FineForgedSavesOfConcurrentPartiesAreRefused()
        {
            var bench = OccupiedRootBench.Build();
            bench.Saves = false;
            TwoPartiesOnTwoFloors(bench);
            var limits = bench.Limits;
            var head = ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(bench.Path, bench.Files);
            var saved = BuildTimed(bench, bench.Dungeon, head);
            byte[] candidate = saved.Document;
            var records = new CandidateRecordResolver(FineRootTestLimits.Production.Store);
            foreach (var record in saved.Records) records.Add(record.Reference.Kind, record.Bytes);

            // Nothing of this save is on disk yet: a disk-resolved validation of it refuses.
            Assert.That(Refused(candidate, null), Is.True, "The candidate's records are not on disk yet.");
            Assert.That(WouldBeWritten(candidate, records), Is.True);
            Assert.That(WouldBeWritten(Manifest(candidate, payload => ReplaceAscii(payload, head.Transcript, new string('f', 64))), records),
                Is.False, "A self-consistent root bound to another predecessor is refused.");
            Assert.That(Refused(Forge(candidate, bench.Context, text => text.Replace(FineNativeBootstrap.OccupiedRootKind,
                "fine.root.occupied.v5")), records), Is.True, "Unknown root kinds fail closed.");
            Assert.That(Refused(Forge(candidate, bench.Context, text => text.Replace(FineNativeBootstrap.OccupiedRootKind,
                "fine.root.occupied.v3")), records), Is.True, "The retired v3 root is refused, never migrated.");
            Assert.That(Refused(Forge(candidate, bench.Context, text => text.Replace(FineNativeBootstrap.OccupiedRootKind,
                "fine.root.occupied.v2")), records), Is.True, "The retired v2 root is refused, never migrated.");
            Assert.That(Refused(Forge(candidate, bench.Context, text => text.Replace(FineNativeBootstrap.OccupiedRootKind,
                "fine.root.occupied.v1")), records), Is.True, "The retired v1 root is refused, never migrated.");
            Assert.That(Refused(Manifest(candidate, payload => ReplayableFrom(payload, +1)), records), Is.True);
            Assert.That(Refused(ManifestFrame(candidate, bytes => bytes.Concat(new byte[] { 0 }).ToArray()), records), Is.True, "Trailing bytes");
            Assert.That(Refused(ManifestFrame(candidate, bytes => bytes.Take(bytes.Length - 1).ToArray()), records), Is.True, "Truncation");
            // Fixed offsets in the fixed-length manifest, with a mutation that keeps a byte's class: a hex
            // digit becomes another hex digit (0 or 1), any other byte is XORed with 0x5a. The owner and draft
            // ids are random per run, so the digit at an offset varies; this mutation makes the outcome depend
            // only on the field at the offset. Each probe is refused by the cold open, or, where the field is
            // carried provenance (see the field-by-field case below), by the checks before writing.
            var manifestFrame = ManifestFrame(candidate, null);
            var envelopeLength = manifestFrame.Length;
            static byte SameClass(byte value) => value >= (byte)'0' && value <= (byte)'9' || value >= (byte)'a' && value <= (byte)'f'
                ? (byte)(value == (byte)'0' ? '1' : '0') : (byte)(value ^ 0x5a);
            foreach (int offset in new[] { 8, envelopeLength / 3, envelopeLength / 2, envelopeLength * 2 / 3, envelopeLength - 2 })
            {
                var flipped = ManifestFrame(candidate, bytes => { var copy = (byte[])bytes.Clone(); copy[offset] = SameClass(copy[offset]); return copy; });
                bool cold = Refused(flipped, records);
                TestContext.WriteLine($"manifest byte {offset} of {envelopeLength}: " + (cold ? "refused by the cold open" : "refused before writing"));
                if (!cold)
                    Assert.That(WouldBeWritten(flipped, records), Is.False, $"Manifest byte {offset} of {envelopeLength}");
            }

            // Field by field: corrupt each manifest field once to another well-formed value inside a re-signed,
            // self-consistent save, and record which check refuses it.
            var manifestStore = FineRootTestLimits.Production.Store;
            var parsed = FineCodecFrame.Read(manifestFrame, FineRecordKind.Manifest, FineRecordKind.Version, manifestStore.ManifestBytes,
                FineRecordKind.MaximumReferences(FineRecordKind.Manifest, manifestStore));
            var fields = new List<(string Name, int Start, int Length, char Type, int Reference)>();
            using (var walk = new BinaryReader(new MemoryStream(parsed.Payload)))
            {
                int position() => (int)walk.BaseStream.Position;
                int nextReference = 0;
                void Field(string name, char type)
                {
                    int start = position();
                    int reference = -1;
                    switch (type)
                    {
                        case 'S': if (walk.ReadByte() == 1) walk.ReadBytes(walk.ReadInt32()); break;
                        case 'B': walk.ReadByte(); break;
                        case '4': case 'C': walk.ReadInt32(); break;
                        case '8': case 'D': walk.ReadInt64(); break;
                        case 'T': if (walk.ReadByte() == 1) { walk.ReadInt64(); walk.ReadInt32(); } break;
                        case 'O': if (walk.ReadByte() == 1) walk.ReadInt64(); break;
                        case 'R': walk.ReadBytes(walk.ReadInt32()); walk.ReadUInt16(); walk.ReadBytes(32); reference = nextReference++; break;
                    }
                    fields.Add((name, start, position() - start, type, reference));
                }
                Field("Executable", 'S'); Field("ManifestSha256", 'S'); Field("PriorRoot", 'S'); Field("PriorTranscript", 'S');
                Field("ReplayableFrom", '4'); Field("Closed", '8'); Field("OpeningSequence", '4'); Field("OpportunityPredecessor", 'S');
                Field("ScheduleSeeded", 'B'); Field("ScheduleProfile", 'S'); Field("AcceptedThrough", '8'); Field("ProcessedThrough", 'T');
                Field("TickOrdinal", '8'); Field("FundingRevision", '8'); Field("OpportunityOrdinal", '8'); Field("TerminalCount", '4');
                Field("NextOpportunity", 'O'); Field("LastOpportunity", 'O'); Field("PendingMaintenance", 'T');
                Field("MaintenanceGeneration", '4'); Field("RestorationSpent", 'D');
                Field("Template", 'R'); Field("Primary", 'R'); Field("Runtime", 'R'); Field("Apparatus", 'R'); Field("Continuity", 'R');
                int expeditionCount = (int)(walk.BaseStream.Length - walk.BaseStream.Position - 4) / (4 + FineRecordKind.Expedition.Length + 2 + 32);
                Field("ExpeditionCount", 'C');
                for (int i = 0; i < expeditionCount; i++) Field($"Expedition[{i}]", 'R');
                Assert.That(walk.BaseStream.Position, Is.EqualTo(walk.BaseStream.Length), "The field walk covers the whole manifest payload.");
            }
            var writeOnly = new List<string>();
            foreach (var field in fields)
            {
                var payload = (byte[])parsed.Payload.Clone();
                var references = parsed.References.ToArray();
                string how;
                // An absent value is replaced by a present, well-formed one (not a malformed presence byte).
                byte[] Insert(byte[] value) => payload.Take(field.Start).Append((byte)1).Concat(value)
                    .Concat(payload.Skip(field.Start + 1)).ToArray();
                switch (field.Type)
                {
                    case 'S':
                        if (payload[field.Start] != 1)
                        {
                            payload = Insert(BitConverter.GetBytes(LivingDungeonForegroundConfig.ProfileId.Length)
                                .Concat(Encoding.UTF8.GetBytes(LivingDungeonForegroundConfig.ProfileId)).ToArray());
                            how = "absent string set to " + LivingDungeonForegroundConfig.ProfileId;
                            break;
                        }
                        int last = field.Start + field.Length - 1;
                        payload[last] = SameClass(payload[last]) is byte changed && changed >= 0x20 && changed < 0x7f ? changed : (byte)'x';
                        how = "last character changed";
                        break;
                    case 'T': case 'O':
                        if (payload[field.Start] != 1)
                        {
                            payload = Insert(field.Type == 'T' ? BitConverter.GetBytes(1L).Concat(BitConverter.GetBytes(0)).ToArray()
                                : BitConverter.GetBytes(1L));
                            how = "absent value set to 1";
                            break;
                        }
                        payload[field.Start + 1] ^= 1; how = "lowest bit of the value";
                        break;
                    case 'R':
                        var digest = (byte[])references[field.Reference].Digest.Clone();
                        digest[0] ^= 1;
                        references[field.Reference] = new FineRecordReference(references[field.Reference].Kind, references[field.Reference].KindVersion, digest);
                        payload[field.Start + field.Length - 32] ^= 1;
                        how = "digest changed in the table and the payload";
                        break;
                    default:
                        payload[field.Start] ^= 1; how = "lowest bit";
                        break;
                }
                var forged = ManifestFrame(candidate, _ => FineCodecFrame.Write(parsed.Kind, parsed.KindVersion, references, payload));
                bool cold = Refused(forged, records);
                if (!cold)
                {
                    writeOnly.Add(field.Name);
                    Assert.That(WouldBeWritten(forged, records), Is.False, $"Manifest field {field.Name} ({how})");
                }
                TestContext.WriteLine($"manifest field {field.Name} ({how}): " + (cold ? "refused by the cold open" : "refused before writing only"));
            }
            TestContext.WriteLine("manifest fields refused before writing only: " + string.Join(", ", writeOnly));
            // Carried provenance that opening cannot check: the predecessor, which the receipt binds, and what visits
            // before the next layout derive their identity from. This root is unseeded, so its profile is the opening
            // document's.
            CollectionAssert.AreEqual(new[] { "PriorRoot", "PriorTranscript", "OpportunityPredecessor", "ScheduleProfile" }, writeOnly);
            // A seeded root's profile is the configured two-floor profile: claiming seeded with another
            // profile is refused by the cold open.
            {
                var seededField = fields.Single(item => item.Name == "ScheduleSeeded");
                var profileField = fields.Single(item => item.Name == "ScheduleProfile");
                Assert.That(parsed.Payload[seededField.Start], Is.EqualTo(0));
                Assert.That(parsed.Payload[profileField.Start], Is.EqualTo(0));
                string other = LivingDungeonForegroundConfig.ProfileId;
                Assert.That(other, Is.Not.EqualTo(LivingDungeonForegroundConfig.TwoFloorProfileId));
                var seeded = (byte[])parsed.Payload.Clone();
                seeded[seededField.Start] = 1;
                seeded = seeded.Take(profileField.Start).Append((byte)1).Concat(BitConverter.GetBytes(Encoding.UTF8.GetByteCount(other)))
                    .Concat(Encoding.UTF8.GetBytes(other)).Concat(seeded.Skip(profileField.Start + 1)).ToArray();
                Assert.That(Refused(ManifestFrame(candidate, _ => FineCodecFrame.Write(parsed.Kind, parsed.KindVersion, parsed.References, seeded)),
                    records), Is.True, "A seeded root with another profile is refused by the cold open.");
            }

            // Record by record: change one digit inside each record the manifest references directly, then
            // re-sign the record, the manifest and the save. Every such change is refused.
            {
                var closure = saved.Records;
                for (int item = 0; item < parsed.References.Length; item++)
                {
                    var original = records.Read(parsed.References[item]);
                    var digits = Enumerable.Range(0, original.Frame.Payload.Length)
                        .Where(i => original.Frame.Payload[i] >= (byte)'0' && original.Frame.Payload[i] <= (byte)'9').ToArray();
                    Assert.That(digits, Is.Not.Empty, original.Reference.Kind);
                    foreach (int at in new[] { digits[0], digits[digits.Length / 2], digits[digits.Length - 1] }.Distinct())
                    {
                        var payload = (byte[])original.Frame.Payload.Clone();
                        payload[at] = (byte)(payload[at] == (byte)'9' ? '8' : payload[at] + 1);
                        var forgedRecords = new CandidateRecordResolver(manifestStore);
                        foreach (var record in closure) forgedRecords.Add(record.Reference.Kind, record.Bytes);
                        var changed = forgedRecords.Add(original.Reference.Kind, FineCodecFrame.Write(original.Reference.Kind,
                            original.Reference.KindVersion, original.Frame.References, payload));
                        var references = parsed.References.ToArray();
                        references[item] = changed;
                        var field = fields.Single(f => f.Reference == item);
                        var manifestPayload = (byte[])parsed.Payload.Clone();
                        changed.Digest.CopyTo(manifestPayload, field.Start + field.Length - 32);
                        var forged = ManifestFrame(candidate, _ => FineCodecFrame.Write(parsed.Kind, parsed.KindVersion, references, manifestPayload));
                        bool cold = Refused(forged, forgedRecords);
                        TestContext.WriteLine($"record {field.Name} digit {at} of {payload.Length}: " + (cold ? "refused by the cold open" : "refused before writing only"));
                        if (!cold)
                            Assert.That(WouldBeWritten(forged, forgedRecords), Is.False, $"Record {field.Name}, digit {at}");
                    }
                }
            }

            // What a save is checked for before it is written: it reloads to exactly this dungeon, and its receipt follows
            // the save on disk.
            bool WouldBeWritten(byte[] bytes, CandidateRecordResolver candidateRecords)
            {
                try
                {
                    var restored = new FineNativeBootstrap.ColdValidation(bytes, bench.Context, candidateRecords);
                    if (!restored.RestoresExactly(bench.Dungeon)) return false;
                    var validated = DetachedCompleteSaveContract.ValidateNativeCandidate(bytes, bench.Context, restored);
                    return validated.IsValid && FineAcceptedInputReceipt.Issue(validated.FinePublication, bytes, head, limits).Follows(head);
                }
                catch (Exception error) when (error is InvalidDataException || error is InvalidOperationException) { return false; }
            }

            // Refused when opened from the save's own records (or from disk when none are given).
            bool Refused(byte[] bytes, CandidateRecordResolver candidateRecords)
            {
                try
                {
                    _ = candidateRecords == null ? new FineNativeBootstrap.ColdValidation(bytes, bench.Context) :
                        new FineNativeBootstrap.ColdValidation(bytes, bench.Context, candidateRecords);
                    return false;
                }
                catch (Exception error) when (error is IOException || error is InvalidDataException || error is ArgumentException ||
                    error is InvalidOperationException || error is OverflowException || error is FormatException ||
                    error is KeyNotFoundException || error is IndexOutOfRangeException) { return true; }
            }

            // The raw manifest frame of a root, or a forged root carrying a changed frame.
            byte[] ManifestFrame(byte[] bytes, Func<byte[], byte[]> change)
            {
                const string member = "\"Manifest\":\"([A-Za-z0-9+/=]+)\"";
                if (change == null)
                    return Convert.FromBase64String(Regex.Match(Encoding.UTF8.GetString(bytes), member).Groups[1].Value);
                return Forge(bytes, bench.Context, text => Regex.Replace(text, member, match => "\"Manifest\":\"" +
                    Convert.ToBase64String(change(Convert.FromBase64String(match.Groups[1].Value))) + "\""));
            }

            // A forged root whose manifest is re-framed, self-consistently, around a changed payload.
            byte[] Manifest(byte[] bytes, Func<byte[], byte[]> change) => ManifestFrame(bytes, frame =>
            {
                var store = FineRootTestLimits.Production.Store;
                var read = FineCodecFrame.Read(frame, FineRecordKind.Manifest, FineRecordKind.Version, store.ManifestBytes,
                    FineRecordKind.MaximumReferences(FineRecordKind.Manifest, store));
                return FineCodecFrame.Write(read.Kind, read.KindVersion, read.References, change(read.Payload));
            });

            byte[] ReplaceAscii(byte[] payload, string from, string to)
            {
                string text = Encoding.ASCII.GetString(payload);
                int at = text.IndexOf(from, StringComparison.Ordinal);
                Assert.That(at, Is.GreaterThanOrEqualTo(0));
                Assert.That(text.IndexOf(from, at + 1, StringComparison.Ordinal), Is.LessThan(0));
                var copy = (byte[])payload.Clone();
                Encoding.ASCII.GetBytes(to).CopyTo(copy, at);
                return copy;
            }

            // ReplayableFrom follows the manifest's four leading strings (presence, length, bytes).
            byte[] ReplayableFrom(byte[] payload, int delta)
            {
                int offset = 0;
                for (int i = 0; i < 4; i++) offset += 5 + BitConverter.ToInt32(payload, offset + 1);
                var copy = (byte[])payload.Clone();
                BitConverter.GetBytes(BitConverter.ToInt32(payload, offset) + delta).CopyTo(copy, offset);
                return copy;
            }
        }
    }
}
#endif
