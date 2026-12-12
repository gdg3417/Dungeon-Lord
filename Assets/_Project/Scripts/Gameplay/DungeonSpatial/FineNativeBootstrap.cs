using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.RunSimulation;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Empty native lifecycle. The same foreground transaction coordinator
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
                if (!context.IsFineNative || !common.IsValid || common.State.Floors.Length != 0 ||
                    common.State.Authority.CreationKind != CanonicalSpatialCreationKind.NativeCanonical ||
                    !common.LivingDungeon.IsDormant || common.TimeProvenance?.Episode != null ||
                    common.TimeProvenance?.RecoveryContextSha256 != context.FineRecoveryDigest) return false;
                var limits = context.Limits.Serialized;
                var root = ReadRoot(bytes, limits, true);
                var primary = root.Fields[2].Value;
                var owner = root.Fields[3].Value;
                var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
                if (!ContractJson.ValidateShape(owner,
                    new[] { "SpatialRegistration", "SaveId", "PublicationSequence", "RootPrimary", "Reference" }, issues) ||
                    !ContractJson.Int(owner.Fields[0].Value, out int registration) || registration != FineSuccessorRegistry.SpatialRegistration ||
                    !ContractJson.String(owner.Fields[1].Value, out string id) ||
                    !long.TryParse(owner.Fields[2].Value.Text, System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out long sequence) ||
                    !ContractJson.String(owner.Fields[4].Value, out string encoded)) return false;
                var origin = owner.Fields[3].Value;
                string rootIdentity = Identity(origin, limits);
                if (!FineForegroundReference.TryDecode(Convert.FromBase64String(encoded),
                    limits, out var reference) || reference.RootIdentity != rootIdentity ||
                    reference.ConfirmedIdentity != Identity(primary, limits) || reference.RecoveryContext != context.FineRecoveryDigest ||
                    !bytes.AsSpan().SequenceEqual(Encode(primary, origin, id, sequence, reference, limits))) return false;

                var wall = common.TimeProvenance.AccountedBoundary;
                if (sequence == 1)
                {
                    if (reference.Inputs.Count != 0 || reference.AcceptedThrough != 0 ||
                        !reference.ProcessedThrough.Equals(new FineOuterTime(0, 0)) ||
                        reference.ConfirmedIdentity != rootIdentity) return false;
                }
                else
                {
                    var replay = Replay(origin, context, id, sequence, reference, out wall);
                    var regenerated = ConfirmedPrimary(origin, replay, context.Limits);
                    if (!bytes.AsSpan().SequenceEqual(Encode(regenerated, origin, id, sequence, reference, limits)))
                        return false;
                }
                binding = new FineSavePublicationBinding(id, sequence, reference, wall);
                return true;
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException ||
                error is ArgumentException || error is OverflowException || error is FormatException || error is InvalidOperationException)
            { return false; }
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
                    observation.WallEndpoint)), limits);
            return Encode(primary, origin, prior.SaveId, checked(prior.Sequence + 1), reference, limits);
        }

        internal static byte[] Advance(byte[] original, FineSavePublicationBinding prior,
            DetachedCurrentTargetValidationContext context)
        {
            if (prior == null || prior.Reference.ProcessedThrough.Equals(new FineOuterTime(prior.Reference.AcceptedThrough, 0))) return null;
            var limits = context.Limits.Serialized;
            var origin = ReadRoot(original, limits, true).Fields[3].Value.Fields[3].Value;
            var replay = Replay(origin, context, prior.SaveId, prior.Sequence, prior.Reference, out _);
            AdvanceCut(replay);
            var primary = ConfirmedPrimary(origin, replay, context.Limits);
            var next = Reference(replay, prior.Reference.RootIdentity, context.FineRecoveryDigest,
                Identity(primary, limits), prior.Reference.Inputs, limits);
            return Encode(primary, origin, prior.SaveId, checked(prior.Sequence + 1), next, limits);
        }

        private static FineDetachedForeground Replay(ContractJsonNode origin, DetachedCurrentTargetValidationContext context,
            string id, long sequence, FineForegroundReference reference, out UnixTimePoint wall)
        {
            var limits = context.Limits.Serialized;
            var initialReference = FineForegroundReference.Create(reference.RootIdentity, context.FineRecoveryDigest,
                reference.RootIdentity, 0, new FineOuterTime(0, 0), 0,
                Array.Empty<FineForegroundReference.RecordedInput>(), limits);
            // A genesis contains only the canonical primary. Its validation
            // cannot depend on replaying the outer reference being checked.
            var genesisBytes = Encode(origin, origin, id, 1, initialReference, limits);
            var genesis = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(genesisBytes, context);
            var replay = FineDetachedForeground.OpenNativeEmptyReplay(genesis, context, context.GetFineManifest());
            wall = genesis.TimeProvenance.AccountedBoundary;
            long replayedSequence = 1;
            byte[] predecessor = genesisBytes;
            for (int i = 0; i < reference.Inputs.Count; i++)
            {
                var input = reference.Inputs[i];
                if (input.Kind != FineForegroundReference.InputKind.Observe || !input.At.Equals(replay.ProcessedThrough) ||
                    input.WallEndpoint.CompareTo(wall) < 0 || input.Predecessor != SpatialContractSha256.Compute(predecessor))
                    throw new InvalidDataException(Invalid);

                replay.ReplayNativeHorizon(input.AcceptedThrough);
                wall = input.WallEndpoint;
                replayedSequence = checked(replayedSequence + 1);
                var target = i + 1 == reference.Inputs.Count ? reference.ProcessedThrough : reference.Inputs[i + 1].At;
                while (replay.ProcessedThrough.CompareTo(target) < 0)
                {
                    if (replayedSequence >= sequence) throw new InvalidDataException(Invalid);
                    AdvanceCut(replay);
                    replayedSequence = checked(replayedSequence + 1);
                }
                if (!replay.ProcessedThrough.Equals(target)) throw new InvalidDataException(Invalid);
                if (i + 1 < reference.Inputs.Count)
                {
                    var primary = ConfirmedPrimary(origin, replay, context.Limits);
                    var prefix = Reference(replay, reference.RootIdentity, context.FineRecoveryDigest,
                        Identity(primary, limits), reference.Inputs.Take(i + 1), limits);
                    predecessor = Encode(primary, origin, id, replayedSequence, prefix, limits);
                }
            }
            if (replayedSequence != sequence || replay.AcceptedThrough.Milliseconds != reference.AcceptedThrough ||
                !replay.ProcessedThrough.Equals(reference.ProcessedThrough) || replay.ClosedThrough != reference.ClosedThrough)
                throw new InvalidDataException(Invalid);
            return replay;
        }

        private static void AdvanceCut(FineDetachedForeground replay)
        {
            var token = replay.Begin();
            // In the empty dungeon the only endogenous event in a cut is
            // the existing passive and paid-Research tick. There are no
            // expeditions, admissions or maintenance to compute.
            if (!replay.Advance(token, 1)) throw new InvalidDataException(Invalid);
            replay.Promote(token);
        }

        private static FineForegroundReference Reference(FineDetachedForeground replay, string root,
            string context, string confirmed, IEnumerable<FineForegroundReference.RecordedInput> inputs,
            SpatialSerializedInputLimits limits) =>
            FineForegroundReference.Create(root, context, confirmed, replay.AcceptedThrough.Milliseconds,
                replay.ProcessedThrough, replay.ClosedThrough.Value, inputs, limits);

        private static ContractJsonNode ConfirmedPrimary(ContractJsonNode origin, FineDetachedForeground replay,
            CanonicalSpatialSerializationLimits limits)
        {
            var runtime = replay.CaptureNativeRuntime();
            var budget = limits.Serialized;
            if (!RecoveryEpisode.TryInteger(origin.Fields.Single(field => field.Key == "totalTicks").Value, out long initial))
                throw new InvalidDataException(Invalid);
            if (runtime.totalTicks == initial) return origin;
            var captured = DetachedRecognizedSaveStateSnapshot.CaptureWithMana(runtime, runtime.structureRuntime.ManaReserve, limits);
            if (!captured.IsSuccess) throw new InvalidDataException(captured.Reason);
            var writer = new ContractJsonWriter(budget);
            writer.Node(); writer.Token("{");
            bool first = true;
            foreach (var field in origin.Fields)
            {
                if (!first) writer.Token(",");
                first = false;
                writer.String(field.Key); writer.Token(":");
                if (field.Key == "totalTicks" || field.Key == "structureRuntime" ||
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
