using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Native bootstrap and starter construction. The foreground coordinator
    // supplies the cuts and reducers used by detached expeditions.
    internal static class FineNativeBootstrap
    {
        internal const string Owner = "fineForeground";
        private const string Invalid = "save.fine_bootstrap_invalid";

        internal static byte[] Initial(byte[] common, DetachedCurrentTargetValidationContext context)
        {
            var limits = context.Limits.Serialized;
            var primary = ReadRoot(common, limits, false).Fields[2].Value;
            string root = Identity(primary, limits);
            string id = Guid.NewGuid().ToString("N");
            var reference = FineForegroundReference.Create(root, context.FineRecoveryDigest, root,
                0, new FineOuterTime(0, 0), 0, Array.Empty<FineForegroundReference.RecordedInput>(), limits);
            return Encode(primary, primary, id, 1, reference, limits);
        }

        internal static bool TryValidate(byte[] bytes, DetachedCurrentTargetValidationContext context,
            DetachedCompleteSaveValidationResult common, out FineSavePublicationBinding binding)
        {
            binding = null;
            try
            {
                var validation = new ColdValidation(bytes, context);
                while (!validation.Continue(64)) { }
                return validation.TryBind(bytes, context, common, out binding);
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is ArgumentException ||
                error is OverflowException || error is FormatException || error is InvalidOperationException)
            { return false; }
        }

        internal sealed class ColdValidation
        {
            private readonly byte[] candidate;
            private readonly DetachedCurrentTargetValidationContext context;
            private readonly ContractJsonNode origin;
            private readonly FineForegroundReference reference;
            private readonly FineReferenceRootTransition transition;
            private readonly string id;
            private readonly long sequence;
            private readonly ReplayCursor replay;

            internal ColdValidation(byte[] bytes, DetachedCurrentTargetValidationContext context)
            {
                if (context?.IsFineNative != true || bytes == null) throw new InvalidDataException(Invalid);
                this.context = context;
                candidate = (byte[])bytes.Clone();
                var limits = context.Limits.Serialized;
                var root = ReadRoot(candidate, limits, true);
                var primary = root.Fields[2].Value;
                var owner = root.Fields[3].Value;
                var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
                if (!ContractJson.ValidateShape(owner,
                    new[] { "SpatialRegistration", "SaveId", "PublicationSequence", "RootPrimary", "Reference" }, issues) ||
                    !ContractJson.Int(owner.Fields[0].Value, out int registration) || registration != FineSuccessorRegistry.SpatialRegistration ||
                    !ContractJson.String(owner.Fields[1].Value, out id) ||
                    !long.TryParse(owner.Fields[2].Value.Text, System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out sequence) || sequence < 1 ||
                    !ContractJson.String(owner.Fields[4].Value, out string encoded)) throw new InvalidDataException(Invalid);
                origin = owner.Fields[3].Value;
                if (!FineForegroundReference.TryDecode(Convert.FromBase64String(encoded),
                    limits, out reference) || reference.RootIdentity != Identity(origin, limits) ||
                    reference.ConfirmedIdentity != Identity(primary, limits) || reference.RecoveryContext != context.FineRecoveryDigest ||
                    !candidate.AsSpan().SequenceEqual(Encode(primary, origin, id, sequence, reference, limits)))
                    throw new InvalidDataException(Invalid);

                var rootPrimary = origin;
                long funding = 0;
                if (reference.SegmentRoot != null)
                {
                    transition = ReadEmptyRoot(origin, out rootPrimary, out funding, limits);
                    if (reference.SegmentRoot.Sequence > sequence ||
                        reference.SegmentRoot.Sequence == sequence && reference.Inputs.Count != 0)
                        throw new InvalidDataException(Invalid);
                }
                if (rootPrimary.Kind != ContractJsonKind.Object || rootPrimary.Fields.Any(field =>
                    string.Equals(field.Key, FineDetachedForeground.NativeExecution.Member, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(field.Key, FineNativeRoomContent.Owner, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException(Invalid);

                if (sequence == 1)
                {
                    if (reference.Inputs.Count != 0 || reference.AcceptedThrough != 0 ||
                        !reference.ProcessedThrough.Equals(new FineOuterTime(0, 0)) ||
                        reference.ConfirmedIdentity != reference.RootIdentity || transition != null) throw new InvalidDataException(Invalid);
                }
                else replay = new ReplayCursor(rootPrimary, context, id, sequence, reference, origin, funding);
            }

            // This overload is reached only from a fully verified replay and
            // a coordinator-promoted cut. The on-disk reference stays unchanged.
            private ColdValidation(byte[] bytes, ColdValidation prior, FineForegroundReference next, ReplayCursor cut)
            {
                candidate = (byte[])bytes.Clone();
                context = prior.context;
                origin = prior.origin;
                id = prior.id;
                sequence = checked(prior.sequence + 1);
                reference = next;
                replay = cut;
                transition = prior.transition;
            }

            internal byte[] CreateEmptyTransition()
            {
                var cursor = ForkConfirmed();
                long funding = cursor.Coordinator.CaptureEmptyRootFunding();
                var primary = cursor.Primary();
                var limits = context.Limits.Serialized;
                var prior = new FineReferenceRootTransition(reference.RootIdentity, SpatialContractSha256.Compute(reference.Encode(limits)));
                var root = WriteEmptyRoot(primary, prior, funding, limits);
                var boundary = new FineForegroundReference.RootBoundary(checked(sequence + 1), reference.AcceptedThrough,
                    reference.ProcessedThrough, cursor.Wall);
                var next = FineForegroundReference.Create(Identity(root, limits), reference.RecoveryContext,
                    reference.ConfirmedIdentity, reference.AcceptedThrough, reference.ProcessedThrough, reference.ClosedThrough,
                    Array.Empty<FineForegroundReference.RecordedInput>(), limits, boundary);
                return Encode(primary, root, id, boundary.Sequence, next, limits);
            }

            internal bool Continue(int work) => replay == null || replay.Continue(work);

            internal bool MatchesCutSource(byte[] bytes, DetachedCurrentTargetValidationContext caller, FineSavePublicationBinding binding) =>
                ReferenceEquals(context, caller) && ReferenceEquals(reference, binding?.Reference) &&
                id == binding.SaveId && sequence == binding.Sequence && candidate.AsSpan().SequenceEqual(bytes) &&
                (replay == null || replay.Complete);

            internal bool CanReplay(int sequence) => sequence > 0 && replay?.Complete == true &&
                replay.Coordinator.TerminalFor(sequence) != null;

            internal CompletedReplay OpenCompletedReplay(int sequence) =>
                CanReplay(sequence) ? CompletedReplay.From(this, sequence) : null;

            // This reader consumes the already verified immutable prefix. It owns
            // no file handle, time source or writer, and retains no frame ledger.
            internal sealed class CompletedReplay
            {
                internal string Format => FineSuccessorRegistry.Replay;
                internal const int VersionWithIdleCoalescing = 2;
                internal int Version => cursor.reference.SegmentRoot == null
                    ? FineSuccessorRegistry.EnvelopeVersion : VersionWithIdleCoalescing;
                private readonly ColdValidation cursor;
                private readonly int run;
                private FineOuterTime last;
                private FineDetachedForeground.NativeReplayFrame previous;
                internal bool Complete { get; private set; }
                internal SavedSpatialFloor CapturedFloor { get; private set; }
                internal IReadOnlyDictionary<string, IReadOnlyList<FineCell>> CapturedFootprints { get; private set; }

                internal static CompletedReplay From(ColdValidation source, int run) =>
                    new CompletedReplay(source.candidate, source.context, run);

                private CompletedReplay(byte[] committed, DetachedCurrentTargetValidationContext context, int run)
                {
                    cursor = new ColdValidation(committed, context);
                    this.run = run;
                }

                internal FineDetachedForeground.NativeReplayFrame Continue(int grant)
                {
                    if (grant <= 0) throw new ArgumentOutOfRangeException(nameof(grant));
                    if (Complete) return null;
                    if (!cursor.context.RecoveryInputs.ConsumedValuesStillBound(cursor.context.RoomContentOccupancy))
                        throw new InvalidDataException(Invalid);
                    while (grant-- > 0)
                    {
                        bool finished = cursor.Continue(1);
                        var replay = cursor.replay;
                        if (replay.AtConfirmedBoundary && !replay.Coordinator.ProcessedThrough.Equals(last))
                        {
                            var frame = replay.Coordinator.CaptureNativeReplayFrame(run);
                            if (frame != null)
                            {
                                last = frame.At;
                                // A private confirmation with no applied event can still be a
                                // replay step in v1. Version 2 combines it only when poses,
                                // held state, and absolute transit timing are also identical.
                                if (Version == VersionWithIdleCoalescing && replay.ObservationOnlyBoundary &&
                                    !frame.Terminal && previous?.FloorId == frame.FloorId &&
                                    frame.Occupied.SamePresentation(previous.Occupied))
                                    continue;

                                if (CapturedFloor?.FloorInstanceId != frame.FloorId)
                                {
                                    CapturedFloor = replay.Coordinator.CopyNativeReplayFloor(frame.FloorId);
                                    CapturedFootprints = replay.Content?.Footprints;
                                }
                                previous = frame;
                                Complete = frame.Terminal;
                                return frame;
                            }
                        }
                        if (finished) throw new InvalidDataException(Invalid);
                    }
                    return null;
                }
            }

            internal ColdValidation AcceptObservation(ForegroundObservation observation, UnixTimePoint accountedWall, out byte[] next)
            {
                next = null;
                if (!reference.ProcessedThrough.Equals(new FineOuterTime(reference.AcceptedThrough, 0)) ||
                    observation.CapturedThrough <= reference.AcceptedThrough || observation.WallEndpoint.CompareTo(accountedWall) < 0)
                    return null;
                var cursor = ForkConfirmed();
                bool seed = !reference.Inputs.Any(input => input.Kind == FineForegroundReference.InputKind.ObserveWithSchedule) &&
                    FineDetachedForeground.NativeOpportunityInterval(cursor.Coordinator.CaptureNativeRuntime(), context) > 0;
                if (seed && !cursor.Coordinator.HasNativeLayout)
                    cursor.EnsureNativeLayout(DetachedCompleteSaveContract.ParseValidateNativeReadback(candidate, context, this));
                cursor.AcceptObservation(observation.CapturedThrough, observation.WallEndpoint, seed);
                return SealCommand(cursor, FineForegroundReference.RecordedInput.Observe(reference.ProcessedThrough,
                    observation.PredecessorSha256, observation.CapturedThrough, observation.WallEndpoint, seed), out next);
            }

            internal ColdValidation AdmitManual(out byte[] next)
            {
                next = null;
                if (!reference.ProcessedThrough.Equals(new FineOuterTime(reference.AcceptedThrough, 0))) return null;
                var cursor = ForkConfirmed();
                if (!cursor.Coordinator.HasNativeLayout)
                    cursor.EnsureNativeLayout(DetachedCompleteSaveContract.ParseValidateNativeReadback(candidate, context, this));
                string predecessor = SpatialContractSha256.Compute(candidate);
                int run = cursor.Coordinator.AdmitManual(predecessor);
                return SealCommand(cursor, FineForegroundReference.RecordedInput.Admit(reference.ProcessedThrough, predecessor, run), out next);
            }

            private ReplayCursor ForkConfirmed()
            {
                if (replay != null) return replay.ForkForCut();
                var empty = new ReplayCursor(origin, context, id, sequence, reference);
                if (!empty.Continue(1)) throw new InvalidDataException(Invalid);
                return empty;
            }

            internal FineNativeRoomContent.Effect PreviewRoomContent(FineRoomContentIntent intent)
            {
                if (replay?.Complete != true || !reference.ProcessedThrough.Equals(new FineOuterTime(reference.AcceptedThrough, 0)))
                    throw new InvalidDataException(TransactionalDungeonDraft.PendingReason);
                var cursor = replay.ForkForCut();
                return cursor.EditRoom(intent.Copy());
            }

            internal ColdValidation CommitRoomDraft(byte[] journal, out byte[] next)
            {
                next = null;
                if (replay?.Complete != true || !reference.ProcessedThrough.Equals(new FineOuterTime(reference.AcceptedThrough, 0)))
                    return null;
                var cursor = replay.ForkForCut();
                string predecessor = SpatialContractSha256.Compute(candidate);
                cursor.EditRoom(journal, predecessor);
                var input = FineForegroundReference.RecordedInput.EditRoom(reference.ProcessedThrough, predecessor,
                    new UTF8Encoding(false, true).GetString(journal));
                var limits = context.Limits.Serialized;
                var primary = cursor.Primary();
                var continuation = Reference(cursor.Coordinator, reference.RootIdentity, context.FineRecoveryDigest,
                    Identity(primary, limits), reference.Inputs.Append(input), limits, reference.SegmentRoot);
                next = Encode(primary, origin, id, checked(sequence + 1), continuation, limits);
                return new ColdValidation(next, this, continuation, cursor);
            }

            internal ColdValidation ConstructFloorShell(out byte[] next)
            {
                next = null;
                if (replay?.Complete != true || !reference.ProcessedThrough.Equals(new FineOuterTime(reference.AcceptedThrough, 0)))
                    throw new InvalidDataException(TransactionalDungeonDraft.PendingReason);
                var cursor = replay.ForkForCut();
                cursor.ConstructFloorShell();
                string predecessor = SpatialContractSha256.Compute(candidate);
                var input = FineForegroundReference.RecordedInput.BuildFloorShell(reference.ProcessedThrough, predecessor);
                var limits = context.Limits.Serialized;
                var primary = cursor.Primary();
                var continuation = Reference(cursor.Coordinator, reference.RootIdentity, context.FineRecoveryDigest,
                    Identity(primary, limits), reference.Inputs.Append(input), limits, reference.SegmentRoot);
                next = Encode(primary, origin, id, checked(sequence + 1), continuation, limits);
                return new ColdValidation(next, this, continuation, cursor);
            }

            internal ColdValidation PublishFloorLayout(byte[] journal, out byte[] next)
            {
                if (replay?.Complete != true || !reference.ProcessedThrough.Equals(new FineOuterTime(reference.AcceptedThrough, 0)))
                    throw new InvalidDataException(TransactionalDungeonDraft.PendingReason);
                var cursor = replay.ForkForCut();
                string predecessor = SpatialContractSha256.Compute(candidate);
                cursor.BuildFloorLayout(journal, predecessor);
                return SealCommand(cursor, FineForegroundReference.RecordedInput.BuildFloorLayout(reference.ProcessedThrough,
                    predecessor, new UTF8Encoding(false, true).GetString(journal)), out next);
            }

            internal ColdValidation ActivateFloorTwo(out byte[] next)
            {
                if (replay?.Complete != true || !reference.ProcessedThrough.Equals(new FineOuterTime(reference.AcceptedThrough, 0)))
                    throw new InvalidDataException(TransactionalDungeonDraft.PendingReason);
                var cursor = replay.ForkForCut();
                cursor.ActivateFloorTwo();
                return SealCommand(cursor, FineForegroundReference.RecordedInput.ActivateFloor(reference.ProcessedThrough,
                    SpatialContractSha256.Compute(candidate)), out next);
            }

            private ColdValidation SealCommand(ReplayCursor cursor, FineForegroundReference.RecordedInput input, out byte[] next)
            {
                var limits = context.Limits.Serialized;
                var primary = cursor.Primary();
                var continuation = Reference(cursor.Coordinator, reference.RootIdentity, context.FineRecoveryDigest,
                    Identity(primary, limits), reference.Inputs.Append(input), limits, reference.SegmentRoot);
                next = Encode(primary, origin, id, checked(sequence + 1), continuation, limits);
                return new ColdValidation(next, this, continuation, cursor);
            }

            internal RetainedCut PrepareCut()
            {
                if (replay?.Complete != true || reference.ProcessedThrough.Equals(new FineOuterTime(reference.AcceptedThrough, 0)))
                    return null;
                return RetainedCut.From(this);
            }

            internal sealed class RetainedCut
            {
                private readonly ColdValidation source;
                private readonly ReplayCursor cut;
                private object token;
                private bool ready;
                private byte[] bytes;
                internal byte[] Candidate => bytes == null ? null : (byte[])bytes.Clone();
                internal ColdValidation Evidence { get; private set; }
                internal bool BelongsTo(ColdValidation predecessor) => ReferenceEquals(source, predecessor);

                internal static RetainedCut From(ColdValidation source) => new RetainedCut(source, source.replay.ForkForCut());

                private RetainedCut(ColdValidation source, ReplayCursor cut)
                {
                    this.source = source;
                    this.cut = cut;
                }

                internal bool Continue(int work)
                {
                    if (work <= 0) throw new ArgumentOutOfRangeException(nameof(work));
                    var coordinator = cut.Coordinator;
                    token ??= coordinator.Begin();
                    while (Evidence == null && work-- > 0)
                    {
                        if (!ready)
                        {
                            ready = coordinator.Advance(token, 1);
                            continue;
                        }
                        if (!coordinator.TryPromote(token, 1)) continue;
                        var limits = source.context.Limits.Serialized;
                        var primary = cut.Primary();
                        var reference = Reference(coordinator, source.reference.RootIdentity, source.reference.RecoveryContext,
                            Identity(primary, limits), source.reference.Inputs, limits, source.reference.SegmentRoot);
                        bytes = Encode(primary, source.origin, source.id, checked(source.sequence + 1), reference, limits);
                        Evidence = new ColdValidation(bytes, source, reference, cut);
                    }
                    return Evidence != null;
                }
            }

            internal bool TryBind(byte[] bytes, DetachedCurrentTargetValidationContext caller,
                DetachedCompleteSaveValidationResult common, out FineSavePublicationBinding binding)
            {
                binding = null;
                if (!ReferenceEquals(context, caller) || !candidate.AsSpan().SequenceEqual(bytes) ||
                    !common.IsValid || common.State.Floors.Length != (replay?.Coordinator.NativeFloorCount ?? 0) ||
                    common.State.Authority.CreationKind != CanonicalSpatialCreationKind.NativeCanonical ||
                    // Schema 24 carries active execution in its exact-clock reference.
                // The historical scheduler member remains a dormant compatibility shell.
                !common.LivingDungeon.IsDormant || common.TimeProvenance?.Episode != null ||
                    common.TimeProvenance?.RecoveryContextSha256 != context.FineRecoveryDigest) return false;
                if (replay != null)
                {
                    if (!replay.Complete) return false;
                    var regenerated = replay.Primary();
                    if (!candidate.AsSpan().SequenceEqual(Encode(regenerated, origin, id, sequence, reference, context.Limits.Serialized)))
                        return false;
                }
                binding = new FineSavePublicationBinding(id, sequence, reference, replay?.Wall ?? common.TimeProvenance.AccountedBoundary,
                    replay?.Content?.Placements, replay?.Coordinator.CaptureNativeExecution(), replay?.Content?.Footprints,
                    reference.SegmentRoot?.Sequence == sequence ? transition : null);
                return true;
            }
        }

        internal static byte[] Accept(byte[] original, FineSavePublicationBinding prior,
            ForegroundObservation observation, SpatialSerializedInputLimits limits)
        {
            if (prior == null || !prior.Reference.ProcessedThrough.Equals(new FineOuterTime(prior.Reference.AcceptedThrough, 0)) ||
                observation.CapturedThrough <= prior.Reference.AcceptedThrough || observation.WallEndpoint.CompareTo(prior.AccountedWall) < 0)
                return null;
            var root = ReadRoot(original, limits, true);
            var primary = root.Fields[2].Value;
            var origin = root.Fields[3].Value.Fields[3].Value;
            var reference = FineForegroundReference.Create(prior.Reference.RootIdentity, prior.Reference.RecoveryContext,
                prior.Reference.ConfirmedIdentity, observation.CapturedThrough, prior.Reference.ProcessedThrough,
                prior.Reference.ClosedThrough, prior.Reference.Inputs.Append(FineForegroundReference.RecordedInput.Observe(
                    prior.Reference.ProcessedThrough, observation.PredecessorSha256, observation.CapturedThrough,
                    observation.WallEndpoint)), limits, prior.Reference.SegmentRoot);
            return Encode(primary, origin, prior.SaveId, checked(prior.Sequence + 1), reference, limits);
        }

        internal static byte[] Advance(byte[] original, FineSavePublicationBinding prior,
            DetachedCurrentTargetValidationContext context)
        {
            if (prior == null || prior.Reference.ProcessedThrough.Equals(new FineOuterTime(prior.Reference.AcceptedThrough, 0))) return null;
            var limits = context.Limits.Serialized;
            var origin = ReadRoot(original, limits, true).Fields[3].Value.Fields[3].Value;
            var cursor = Reconstruct(origin, context, prior);
            var replay = cursor.Coordinator;
            AdvanceCut(replay);
            var primary = cursor.Primary();
            var next = Reference(replay, prior.Reference.RootIdentity, context.FineRecoveryDigest,
                Identity(primary, limits), prior.Reference.Inputs, limits, prior.Reference.SegmentRoot);
            return Encode(primary, origin, prior.SaveId, checked(prior.Sequence + 1), next, limits);
        }

        internal static byte[] CommitStarterDraft(byte[] original, FineSavePublicationBinding prior, byte[] acknowledgedJournal,
            DetachedCurrentTargetValidationContext context)
        {
            if (prior == null || !prior.Reference.ProcessedThrough.Equals(new FineOuterTime(prior.Reference.AcceptedThrough, 0)))
                return null;
            var limits = context.Limits.Serialized;
            var origin = ReadRoot(original, limits, true).Fields[3].Value.Fields[3].Value;
            var cursor = Reconstruct(origin, context, prior);
            string predecessor = SpatialContractSha256.Compute(original);
            string journal = new UTF8Encoding(false, true).GetString(acknowledgedJournal);
            cursor.BuildStarter(acknowledgedJournal, predecessor);
            var input = FineForegroundReference.RecordedInput.BuildStarter(prior.Reference.ProcessedThrough, predecessor, journal);
            var primary = cursor.Primary();
            var inputs = prior.Reference.Inputs.Append(input);
            var next = Reference(cursor.Coordinator, prior.Reference.RootIdentity, context.FineRecoveryDigest,
                Identity(primary, limits), inputs, limits, prior.Reference.SegmentRoot);
            return Encode(primary, origin, prior.SaveId, checked(prior.Sequence + 1), next, limits);
        }

        private static ReplayCursor Reconstruct(ContractJsonNode record, DetachedCurrentTargetValidationContext context,
            FineSavePublicationBinding prior)
        {
            var primary = record;
            long funding = 0;
            if (prior.Reference.SegmentRoot != null)
                ReadEmptyRoot(record, out primary, out funding, context.Limits.Serialized);
            var cursor = new ReplayCursor(primary, context, prior.SaveId, prior.Sequence, prior.Reference, record, funding);
            while (!cursor.Continue(64)) { }
            return cursor;
        }

        private sealed class StarterEffect
        {
            internal readonly CanonicalSpatialSaveSerializer.SerializedMembers Spatial;
            internal readonly StructuralInvestmentRecord[] Investment;

            internal StarterEffect(CanonicalSpatialSaveSerializer.SerializedMembers spatial, StructuralInvestmentRecord[] investment)
            { Spatial = spatial; Investment = investment; }
        }

        private sealed class ReplayCursor
        {
            private readonly ContractJsonNode origin;
            private readonly DetachedCurrentTargetValidationContext context;
            private readonly string id;
            private readonly long sequence;
            private readonly FineForegroundReference reference;
            private readonly SpatialSerializedInputLimits limits;
            private int inputIndex;
            private long replayedSequence = 1;
            private bool drainingRoot;
            private readonly ContractJsonNode rootRecord;
            private byte[] predecessor;
            private bool needsHorizon = true;
            private object pendingCut;
            private bool cutFinished;
            private ColdValidation admissionPrefix;
            private readonly DetachedCompleteSaveValidationResult genesis;

            internal FineDetachedForeground Coordinator { get; private set; }
            internal UnixTimePoint Wall { get; private set; }
            internal bool Complete { get; private set; }
            internal bool AtConfirmedBoundary => pendingCut == null;
            internal bool ObservationOnlyBoundary { get; private set; }
            internal StarterEffect Starter { get; private set; }
            internal FineNativeRoomContent.Effect Content { get; private set; }

            internal ReplayCursor(ContractJsonNode origin, DetachedCurrentTargetValidationContext context,
                string id, long sequence, FineForegroundReference reference, ContractJsonNode rootRecord = null, long funding = 0)
            {
                this.origin = origin;
                this.rootRecord = rootRecord ?? origin;
                this.context = context;
                this.id = id;
                this.sequence = sequence;
                this.reference = reference;
                limits = context.Limits.Serialized;
                string primaryIdentity = Identity(origin, limits);
                var initialReference = FineForegroundReference.Create(primaryIdentity, context.FineRecoveryDigest,
                    primaryIdentity, 0, new FineOuterTime(0, 0), 0,
                    Array.Empty<FineForegroundReference.RecordedInput>(), limits);
                // Genesis validation cannot depend on replay of the enclosing reference.
                predecessor = Encode(origin, origin, id, 1, initialReference, limits);
                genesis = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(predecessor, context);
                Coordinator = FineDetachedForeground.OpenNativeEmptyReplay(genesis, context, context.GetFineManifest());
                Wall = genesis.TimeProvenance.AccountedBoundary;
                if (reference.SegmentRoot is FineForegroundReference.RootBoundary boundary)
                {
                    Coordinator.RestoreEmptyRoot(boundary, funding);
                    Wall = boundary.Wall;
                    replayedSequence = boundary.Sequence;
                    drainingRoot = true;
                }
            }

            internal bool Continue(int work)
            {
                if (work <= 0) throw new ArgumentOutOfRangeException(nameof(work));
                while (!Complete && work-- > 0)
                {
                    if (drainingRoot)
                    {
                        var target = reference.Inputs.Count == 0 ? reference.ProcessedThrough : reference.Inputs[0].At;
                        if (!DrainTo(target)) continue;
                        if (reference.Inputs.Count != 0) predecessor = EncodePrefix(0);
                        drainingRoot = false;
                    }
                    else if (inputIndex == reference.Inputs.Count)
                    {
                        if (replayedSequence != sequence || Coordinator.AcceptedThrough.Milliseconds != reference.AcceptedThrough ||
                            !Coordinator.ProcessedThrough.Equals(reference.ProcessedThrough) || Coordinator.ClosedThrough != reference.ClosedThrough)
                            throw new InvalidDataException(Invalid);
                        Complete = true;
                    }
                    else if (needsHorizon)
                    {
                        var input = reference.Inputs[inputIndex];
                        if (!input.At.Equals(Coordinator.ProcessedThrough) || input.Predecessor != SpatialContractSha256.Compute(predecessor))
                            throw new InvalidDataException(Invalid);
                        if (!Coordinator.HasNativeLayout &&
                            (input.Kind == FineForegroundReference.InputKind.ManualAdmission ||
                            input.Kind == FineForegroundReference.InputKind.ObserveWithSchedule))
                        {
                            admissionPrefix ??= new ColdValidation(predecessor, context);
                            if (!admissionPrefix.Continue(1)) continue;
                            var verified = DetachedCompleteSaveContract.ParseValidateNativeReadback(predecessor, context, admissionPrefix);
                            Coordinator = FineDetachedForeground.PrepareNativeAdmission(verified, context);
                            admissionPrefix = null;
                        }
                        if (input.IsObservation && input.WallEndpoint.CompareTo(Wall) >= 0)
                            AcceptObservation(input.AcceptedThrough, input.WallEndpoint,
                                input.Kind == FineForegroundReference.InputKind.ObserveWithSchedule);
                        else if (input.Kind == FineForegroundReference.InputKind.StarterDraft)
                            BuildStarter(Encoding.UTF8.GetBytes(input.Draft), input.Predecessor);
                        else if (input.Kind == FineForegroundReference.InputKind.RoomContentDraft)
                            EditRoom(Encoding.UTF8.GetBytes(input.Draft), input.Predecessor);
                        else if (input.Kind == FineForegroundReference.InputKind.FloorShell)
                            ConstructFloorShell();
                        else if (input.Kind == FineForegroundReference.InputKind.FloorLayoutDraft)
                            BuildFloorLayout(Encoding.UTF8.GetBytes(input.Draft), input.Predecessor);
                        else if (input.Kind == FineForegroundReference.InputKind.FloorActivation)
                            ActivateFloorTwo();
                        else if (input.Kind == FineForegroundReference.InputKind.ManualAdmission)
                        {
                            if (Coordinator.AdmitManual(input.Predecessor) != input.Sequence)
                                throw new InvalidDataException(Invalid);
                        }
                        else throw new InvalidDataException(Invalid);
                        if (!input.IsObservation) ObservationOnlyBoundary = false;
                        replayedSequence = checked(replayedSequence + 1);
                        needsHorizon = false;
                    }
                    else
                    {
                        var target = inputIndex + 1 == reference.Inputs.Count ? reference.ProcessedThrough : reference.Inputs[inputIndex + 1].At;
                        if (!DrainTo(target)) continue;
                        inputIndex++;
                        if (inputIndex < reference.Inputs.Count) predecessor = EncodePrefix(inputIndex);
                        needsHorizon = true;
                    }
                }
                return Complete;
            }

            private bool DrainTo(FineOuterTime target)
            {
                int relation = Coordinator.ProcessedThrough.CompareTo(target);
                if (relation == 0) return true;
                if (relation > 0 || replayedSequence >= sequence) throw new InvalidDataException(Invalid);
                pendingCut ??= Coordinator.Begin();
                if (!cutFinished)
                {
                    cutFinished = Coordinator.Advance(pendingCut, 1);
                    return false;
                }
                if (Coordinator.TryPromote(pendingCut, 1))
                {
                    pendingCut = null;
                    cutFinished = false;
                    ObservationOnlyBoundary = Coordinator.LastPromotedEventCount == 0;
                    replayedSequence = checked(replayedSequence + 1);
                }
                return false;
            }

            private byte[] EncodePrefix(int inputs)
            {
                var primary = Primary();
                var prefix = Reference(Coordinator, reference.RootIdentity, context.FineRecoveryDigest,
                    Identity(primary, limits), reference.Inputs.Take(inputs), limits, reference.SegmentRoot);
                return Encode(primary, rootRecord, id, replayedSequence, prefix, limits);
            }

            internal ReplayCursor ForkForCut()
            {
                if (!Complete) throw new InvalidOperationException(Invalid);
                var copy = (ReplayCursor)MemberwiseClone();
                copy.Coordinator = Coordinator.ForkNativeContinuation();
                return copy;
            }

            internal ContractJsonNode Primary() => ConfirmedPrimary(origin, Coordinator, context.Limits, Starter, Content);

            internal void AcceptObservation(long through, UnixTimePoint wall, bool seedSchedule)
            {
                if (seedSchedule) Coordinator.SeedNativeSchedule();
                Coordinator.ReplayNativeHorizon(through);
                Wall = wall;
            }

            internal void EnsureNativeLayout(DetachedCompleteSaveValidationResult verified)
            {
                if (!Coordinator.HasNativeLayout)
                    Coordinator = FineDetachedForeground.PrepareNativeAdmission(verified, context);
            }

            private DungeonDraftCommand ReadCommand(byte[] bytes, string predecessorIdentity, DungeonDraftCommandKind kind)
            {
                if (bytes.Length > limits.MaximumInputBytes ||
                    !Coordinator.ProcessedThrough.Equals(Coordinator.AcceptedThrough))
                    throw new InvalidDataException(Invalid);
                var journal = DungeonDraftFormat.Parse(bytes);
                var command = journal.Commands?.SingleOrDefault();
                if (!bytes.AsSpan().SequenceEqual(DungeonDraftFormat.Encode(journal)) ||
                    journal.FormatVersion != FineSuccessorRegistry.DraftJournal || journal.PrefixSequence != 1 ||
                    journal.BaselineFingerprint != predecessorIdentity || journal.RuleIdentity != context.FineRecoveryDigest ||
                    command?.Kind != kind || command.Sequence != 1 || !command.HasExactPayload)
                    throw new InvalidDataException(Invalid);
                return command;
            }

            internal void EditRoom(byte[] bytes, string predecessorIdentity)
            {
                var command = ReadCommand(bytes, predecessorIdentity, DungeonDraftCommandKind.FineRoomContent);
                EditRoom(command.FineRoomContent);
            }

            internal FineNativeRoomContent.Effect EditRoom(FineRoomContentIntent intent)
            {
                if (Starter == null || intent?.HasExactPayload != true) throw new InvalidDataException(Invalid);
                Coordinator.RequireNativeVacantEdit(intent.FloorInstanceId);
                var runtime = Coordinator.CaptureNativeRuntime();
                var edited = FineNativeRoomContent.Apply(runtime.validatedCanonicalSpatialState, Starter.Investment,
                    runtime.corridorContent, Coordinator.BranchKnowledge, Coordinator.NativeApparatus,
                    Coordinator.NativeContinuity, Content?.Placements ?? Array.Empty<FineNativeRoomContent.Placement>(),
                    runtime, intent, context);
                var serialized = CanonicalSpatialSaveSerializer.SerializeMembers(edited.Spatial, context.Limits);
                if (!serialized.IsValid) throw new InvalidDataException(Invalid);
                Coordinator.ApplyNativeRoomContent(intent.FloorInstanceId, edited);
                Starter = new StarterEffect(serialized.Value, edited.Investment);
                Content = edited;
                return edited;
            }

            internal void ConstructFloorShell()
            {
                var floors = context.FineFloorRules;
                if (Starter == null || floors == null) throw new InvalidDataException(FloorConstructionService.InvalidContextReason);
                var runtime = Coordinator.CaptureNativeRuntime();
                if (runtime.structureRuntime.PlacementLocked) throw new InvalidDataException(Invalid);
                var preview = FloorConstructionService.Preview(runtime.validatedCanonicalSpatialState, runtime,
                    runtime.completedResearch, floors.Profiles, floors.Research, context.Production,
                    context.RecoveryInputs.Configuration, context.Limits);
                string reason = FloorConstructionService.PreparePayment(preview, runtime.structureRuntime.ManaReserve,
                    Starter.Investment, out double mana, out var investment);
                if (reason != null) throw new InvalidDataException(reason);
                if (mana < MonsterContinuity.RequiredReserve(preview.Candidate, context.MonsterRecovery, Coordinator.NativeContinuity))
                    throw new InvalidDataException(MonsterRecoveryRules.Insufficient);
                var serialized = CanonicalSpatialSaveSerializer.SerializeMembers(preview.Candidate, context.Limits);
                if (!serialized.IsValid) throw new InvalidDataException(Invalid);
                Coordinator.ApplyNativeFloorShell(preview.Candidate, mana);
                Starter = new StarterEffect(serialized.Value, investment);
            }

            internal void BuildFloorLayout(byte[] bytes, string predecessorIdentity)
            {
                if (Starter == null || context.FineFloorRules == null) throw new InvalidDataException(Invalid);
                var intent = ReadCommand(bytes, predecessorIdentity, DungeonDraftCommandKind.FineFloorLayout).FineFloorLayout;
                var runtime = Coordinator.CaptureNativeRuntime();
                var baseline = runtime.validatedCanonicalSpatialState;
                var shell = baseline.Floors.SingleOrDefault(item => item.FloorIndex == 1 && item.FloorInstanceId == intent.Room.FloorInstanceId);
                if (shell == null || shell.ActivationState != FloorActivationState.Inactive ||
                    shell.Layout.Rooms.Length != 0 || runtime.structureRuntime.PlacementLocked)
                    throw new InvalidDataException(Invalid);
                Coordinator.RequireNativeVacantEdit(shell.FloorInstanceId);

                var draft = new DungeonDraftContext(context);
                var room = StructuralEditService.PreviewIndependentPlacement(baseline, intent.Room, draft);
                if (!room.IsValid) throw new InvalidDataException(room.ReasonCodes.FirstOrDefault() ?? Invalid);
                if (room.TargetRoomInstanceId != intent.ExpectedRoomId)
                    throw new InvalidDataException(TransactionalDungeonDraft.StaleReason);
                var candidate = room.DetachedCandidate;
                foreach (var action in intent.Route)
                {
                    var edit = StructuralRouteRenovationService.Preview(draft, baseline, candidate,
                        action, Array.Empty<string>(), Array.Empty<string>(), nativeLayout: true);
                    if (!edit.IsValid) throw new InvalidDataException(edit.Reason);
                    if (!string.IsNullOrEmpty(action.ExpectedConnectionId) && action.ExpectedConnectionId != edit.ConnectionId)
                        throw new InvalidDataException(TransactionalDungeonDraft.StaleReason);
                    candidate = edit.Candidate;
                }
                _ = new FineFloorProjection(candidate.Floors.Single(item => item.FloorIndex == 1), context.Production.Catalog,
                    new SpatialValidationWorkloadLimits(context.Limits.Spatial.MaximumMaterializedTiles), Array.Empty<FineCell>());
                var price = StructuralEconomyService.PreviewFinalContentDraft(baseline, candidate, Starter.Investment,
                    Array.Empty<string>(), runtime.structureRuntime.ManaReserve, context.RecoveryInputs.Economy, null,
                    explicitRetirements: Array.Empty<string>());
                price.RequiredReserveBefore = MonsterContinuity.RequiredReserve(baseline, context.MonsterRecovery, Coordinator.NativeContinuity);
                price.RequiredReserveAfter = MonsterContinuity.RequiredReserve(candidate, context.MonsterRecovery, Coordinator.NativeContinuity);
                StructuralEconomyService.RefreshBalance(price, runtime.structureRuntime.ManaReserve, context.RecoveryInputs.Economy);
                if (!price.IsAffordable) throw new InvalidDataException(price.Reason);
                var serialized = CanonicalSpatialSaveSerializer.SerializeMembers(candidate, context.Limits);
                if (!serialized.IsValid) throw new InvalidDataException(Invalid);
                Coordinator.ApplyNativeFloorLayout(shell.FloorInstanceId, candidate, price.ResultingMana);
                Starter = new StarterEffect(serialized.Value, price.Investment);
            }

            internal void ActivateFloorTwo()
            {
                var floors = context.FineFloorRules;
                if (Starter == null || floors == null) throw new InvalidDataException(Invalid);
                var runtime = Coordinator.CaptureNativeRuntime();
                var source = runtime.validatedCanonicalSpatialState;
                var eligible = FloorActivationEligibilityAuthority.Resolve(source, runtime.completedResearch, floors.Profiles,
                    floors.Research, context.Production, context.RecoveryInputs.Configuration, context.Limits, nativeRoomPlacement: true);
                if (!eligible.IsEligible) throw new InvalidDataException(eligible.PrimaryBlocker);
                Coordinator.RequireNativeVacantEdit(eligible.TargetFloorInstanceId);
                if (!CanonicalSpatialSaveContracts.TryCanonicalize(source, context.Limits.Spatial, out var candidate))
                    throw new InvalidDataException(Invalid);
                DetachedCanonicalWriteAuthority.ApplyDetachedActivation(candidate, eligible.TargetFloorInstanceId, true);
                var serialized = CanonicalSpatialSaveSerializer.SerializeMembers(candidate, context.Limits);
                if (!serialized.IsValid) throw new InvalidDataException(Invalid);

                if (runtime.structureRuntime.ManaReserve < MonsterContinuity.RequiredReserve(candidate, context.MonsterRecovery, Coordinator.NativeContinuity))
                    throw new InvalidDataException(MonsterRecoveryRules.Insufficient);
                var shell = candidate.Floors.Single(item => item.FloorInstanceId == eligible.TargetFloorInstanceId);
                _ = new FineFloorProjection(shell, context.Production.Catalog,
                    new SpatialValidationWorkloadLimits(context.Limits.Spatial.MaximumMaterializedTiles), Array.Empty<FineCell>());
                var addresses = Content?.Placements.Where(item => !item.InCustody)
                    .Select(item => item.ToForegroundAddress()).ToArray() ?? Array.Empty<FineDetachedForeground.Address>();
                Coordinator.ApplyNativeFloorActivation(shell.FloorInstanceId, candidate, addresses);
                Starter = new StarterEffect(serialized.Value, Starter.Investment);
            }

            internal void BuildStarter(byte[] bytes, string predecessorIdentity)
            {
                if (Starter != null) throw new InvalidDataException(Invalid);
                var command = ReadCommand(bytes, predecessorIdentity, DungeonDraftCommandKind.FineStarter);
                var draft = new DungeonDraftContext(context);
                var runtime = Coordinator.CaptureNativeRuntime();
                if (runtime.structureRuntime.PlacementLocked) throw new InvalidDataException(Invalid);
                var seed = DetachedCanonicalSpatialMutation.Prepare(genesis.State,
                    DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                        MvpDungeonPlacementIds.BasicRoomOptionId, null, null, null),
                    draft.Production, draft.Compatibility, draft.Configuration, draft.SpatialLimits, null,
                    genesis.CorridorContent, genesis.BranchKnowledge, runtime.completedResearch, null, draft.Occupancy);
                if (!seed.IsSuccess) throw new InvalidDataException(seed.Reason);
                var baseline = seed.State;
                var floor = baseline.Floors.Single();
                var candidate = baseline;
                foreach (var action in command.FineStarter.Route)
                {
                    if (action.FloorInstanceId != floor.FloorInstanceId) throw new InvalidDataException(Invalid);
                    var edit = StructuralRouteRenovationService.Preview(draft, baseline, candidate, action,
                        Array.Empty<string>(), Array.Empty<string>());
                    if (!edit.IsValid) throw new InvalidDataException(edit.Reason);
                    if (!string.IsNullOrEmpty(action.ExpectedConnectionId) && action.ExpectedConnectionId != edit.ConnectionId)
                        throw new InvalidDataException(TransactionalDungeonDraft.StaleReason);
                    candidate = edit.Candidate;
                }
                if (!draft.Validate(candidate)) throw new InvalidDataException(Invalid);
                var final = candidate.Floors.Single();
                // Authored sockets and passages must compile under the same geometry authority used for play.
                _ = new FineFloorProjection(final, draft.Production.Catalog,
                    new SpatialValidationWorkloadLimits(draft.SpatialLimits.Spatial.MaximumMaterializedTiles),
                    Array.Empty<FineCell>());
                var room = floor.Layout.Rooms.Single();
                var moved = final.Layout.Rooms.Single();
                var movedRooms = !room.Anchor.Equals(moved.Anchor) || room.Orientation != moved.Orientation
                    ? new[] { room.RoomInstanceId } : Array.Empty<string>();
                var price = StructuralEconomyService.PreviewFinalContentDraft(baseline, candidate,
                    StructuralInvestment.Zero(baseline), movedRooms, runtime.structureRuntime.ManaReserve,
                    context.RecoveryInputs.Economy, null, explicitRetirements: Array.Empty<string>());
                if (!price.IsAffordable) throw new InvalidDataException(price.Reason);
                var serialized = CanonicalSpatialSaveSerializer.SerializeMembers(candidate, draft.SpatialLimits);
                if (!serialized.IsValid) throw new InvalidDataException(Invalid);
                Coordinator.ApplyNativeStarter(candidate, price.ResultingMana);
                Starter = new StarterEffect(serialized.Value, price.Investment);
            }
        }

        private static void AdvanceCut(FineDetachedForeground replay)
        {
            var token = replay.Begin();
            while (!replay.Advance(token, 64)) { }
            while (!replay.TryPromote(token, 64)) { }
        }

        private static FineForegroundReference Reference(FineDetachedForeground replay, string root,
            string context, string confirmed, IEnumerable<FineForegroundReference.RecordedInput> inputs,
            SpatialSerializedInputLimits limits, FineForegroundReference.RootBoundary boundary = null) =>
            FineForegroundReference.Create(root, context, confirmed, replay.AcceptedThrough.Milliseconds,
                replay.ProcessedThrough, replay.ClosedThrough.Value, inputs, limits, boundary);

        private static ContractJsonNode ConfirmedPrimary(ContractJsonNode origin, FineDetachedForeground replay,
            CanonicalSpatialSerializationLimits limits, StarterEffect starter, FineNativeRoomContent.Effect content)
        {
            var runtime = replay.CaptureNativeRuntime();
            var execution = replay.CaptureNativeExecution();
            var budget = limits.Serialized;
            if (!RecoveryEpisode.TryInteger(origin.Fields.Single(field => field.Key == "totalTicks").Value, out long initial))
                throw new InvalidDataException(Invalid);
            if (runtime.totalTicks == initial && starter == null) return origin;
            var captured = DetachedRecognizedSaveStateSnapshot.CaptureWithMana(runtime, runtime.structureRuntime.ManaReserve, limits);
            if (!captured.IsSuccess) throw new InvalidDataException(captured.Reason);
            var writer = new ContractJsonWriter(budget);
            writer.Node(); writer.Token("{");
            bool first = true;
            foreach (var field in origin.Fields)
            {
                if (!first) writer.Token(",");
                first = false;
                if (content != null && field.Key == "canonicalSpatialAuthority")
                {
                    writer.String(FineNativeRoomContent.Owner); writer.Token(":");
                    FineNativeRoomContent.Write(writer, content.Placements);
                    writer.Token(",");
                }
                if (execution != null && field.Key == "canonicalSpatialAuthority")
                {
                    writer.String(FineDetachedForeground.NativeExecution.Member); writer.Token(":");
                    writer.String(execution.Identity); writer.Token(",");
                }
                writer.String(field.Key); writer.Token(":");
                if (content != null && field.Key == PhaseFiveSaveContracts.CorridorOwnerName)
                {
                    PhaseFiveSaveContracts.Write(writer, runtime.corridorContent);
                    continue;
                }
                if (content != null && field.Key == TrapApparatusState.Owner)
                {
                    replay.NativeApparatus.Write(writer);
                    continue;
                }
                if (content != null && field.Key == MonsterContinuity.Owner)
                {
                    MonsterContinuity.Write(writer, replay.NativeContinuity);
                    continue;
                }
                if (execution != null && field.Key == PhaseFiveSaveContracts.KnowledgeOwnerName)
                {
                    PhaseFiveSaveContracts.Write(writer, replay.BranchKnowledge);
                    continue;
                }
                if (execution != null && field.Key == PhaseSixFloorKnowledge.OwnerName)
                {
                    PhaseSixFloorKnowledge.Write(writer, replay.FloorKnowledge);
                    continue;
                }
                if (starter != null)
                {
                    byte[] geometry = field.Key == "canonicalSpatialAuthority" ? starter.Spatial.Authority :
                        field.Key == "spatialFloors" ? starter.Spatial.Floors :
                        field.Key == "structuralLifecycleAndOwnership" ? starter.Spatial.LifecycleAndOwnership : null;
                    if (geometry != null)
                    {
                        DetachedCompleteSaveContract.WriteCanonicalNode(writer, Parse(geometry, budget));
                        continue;
                    }
                    if (field.Key == "structuralInvestment")
                    {
                        StructuralInvestment.Write(writer, starter.Investment);
                        continue;
                    }
                }
                bool restoreRecognized = execution != null && field.Key != "lastSavedUtcUnix" &&
                    DetachedCanonicalSaveSession.IsLiveRecognizedMember(field.Key);
                if (restoreRecognized || field.Key == "totalTicks" || field.Key == "structureRuntime" ||
                    (field.Key == "researchProgress" || field.Key == DetachedRecognizedSaveStateSnapshot.BlueprintMember) &&
                    field.Value.Kind != ContractJsonKind.Null)
                {
                    if (!captured.Snapshot.TryGet(field.Key, out var updated)) throw new InvalidDataException(Invalid);
                    DetachedCompleteSaveContract.WriteCanonicalNode(writer, Parse(updated, budget));
                }
                else DetachedCompleteSaveContract.WriteCanonicalNode(writer, field.Value);
            }
            writer.Token("}");
            return Parse(writer.Finish(), budget);
        }

        private static FineReferenceRootTransition ReadEmptyRoot(ContractJsonNode root, out ContractJsonNode primary,
            out long funding, SpatialSerializedInputLimits limits)
        {
            var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
            if (!ContractJson.ValidateShape(root, new[] { "Kind", "Primary", "PriorRoot", "PriorTranscript", "Funding" }, issues) ||
                !ContractJson.String(root.Fields[0].Value, out string kind) || kind != "fine.root.empty.v1" ||
                !ContractJson.String(root.Fields[2].Value, out string priorRoot) ||
                !ContractJson.String(root.Fields[3].Value, out string priorTranscript) ||
                !RecoveryEpisode.TryInteger(root.Fields[4].Value, out funding))
                throw new InvalidDataException(Invalid);
            primary = root.Fields[1].Value;
            return new FineReferenceRootTransition(priorRoot, priorTranscript);
        }

        private static ContractJsonNode WriteEmptyRoot(ContractJsonNode primary, FineReferenceRootTransition previous,
            long funding, SpatialSerializedInputLimits limits)
        {
            var writer = new ContractJsonWriter(limits);
            writer.Node(); writer.Token("{\"Kind\":\"fine.root.empty.v1\",\"Primary\":");
            DetachedCompleteSaveContract.WriteCanonicalNode(writer, primary);
            writer.Token(",\"PriorRoot\":"); writer.String(previous.PriorRoot);
            writer.Token(",\"PriorTranscript\":"); writer.String(previous.PriorTranscript);
            writer.Token(",\"Funding\":"); writer.Token(funding.ToString(System.Globalization.CultureInfo.InvariantCulture));
            writer.Token("}");
            return Parse(writer.Finish(), limits);
        }

        private static ContractJsonNode Parse(byte[] bytes, SpatialSerializedInputLimits limits)
        {
            var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
            if (!ContractJson.TryParse(bytes, limits, issues, out var node)) throw new InvalidDataException(Invalid);
            return node;
        }

        private static ContractJsonNode ReadRoot(byte[] bytes, SpatialSerializedInputLimits limits, bool withFine)
        {
            var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
            string[] fields = withFine ? new[] { "schema", "schemaVersion", "primary", Owner } :
                new[] { "schema", "schemaVersion", "primary" };
            if (!ContractJson.TryParse(bytes, limits, issues, out var root) ||
                !ContractJson.ValidateShape(root, fields, issues) || root.Fields[0].Value.Text != "save_root" ||
                !ContractJson.Int(root.Fields[1].Value, out int schema) || schema != CanonicalSaveSchemaVersions.FineGeometryIntroduction ||
                root.Fields[2].Value.Kind != ContractJsonKind.Object) throw new InvalidDataException(Invalid);
            return root;
        }

        private static string Identity(ContractJsonNode node, SpatialSerializedInputLimits limits)
        {
            var writer = new ContractJsonWriter(limits);
            DetachedCompleteSaveContract.WriteCanonicalNode(writer, node);
            return SpatialContractSha256.Compute(writer.Finish());
        }

        private static byte[] Encode(ContractJsonNode primary, ContractJsonNode origin, string id,
            long sequence, FineForegroundReference reference, SpatialSerializedInputLimits limits)
        {
            var writer = new ContractJsonWriter(limits);
            writer.Node(); writer.Token("{\"schema\":\"save_root\",\"schemaVersion\":");
            writer.Token(CanonicalSaveSchemaVersions.FineGeometryIntroduction.ToString(System.Globalization.CultureInfo.InvariantCulture));
            writer.Token(",\"primary\":");
            DetachedCompleteSaveContract.WriteCanonicalNode(writer, primary);
            writer.Token(","); writer.String(Owner);
            writer.Node(); writer.Token(":{\"SpatialRegistration\":");
            writer.Token(FineSuccessorRegistry.SpatialRegistration.ToString(System.Globalization.CultureInfo.InvariantCulture));
            writer.Token(",\"SaveId\":"); writer.String(id); writer.Token(",\"PublicationSequence\":");
            writer.Token(sequence.ToString(System.Globalization.CultureInfo.InvariantCulture));
            writer.Token(",\"RootPrimary\":"); DetachedCompleteSaveContract.WriteCanonicalNode(writer, origin);
            writer.Token(",\"Reference\":"); writer.String(Convert.ToBase64String(reference.Encode(limits)));
            writer.Token("}}");
            return writer.Finish();
        }
    }
}
