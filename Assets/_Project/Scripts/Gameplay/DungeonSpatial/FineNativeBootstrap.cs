using System;
using System.IO;
using System.Linq;
using DungeonBuilder.M0.Gameplay.RunSimulation;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // First native lifecycle: an empty canonical dungeon and the first
    // authenticated horizon before any processing. Active-floor state is
    // deliberately refused until its replay validator is connected.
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
                if (rootIdentity != Identity(primary, limits) || !FineForegroundReference.TryDecode(Convert.FromBase64String(encoded),
                    limits, out var reference) || reference.RootIdentity != rootIdentity ||
                    reference.ConfirmedIdentity != rootIdentity || reference.RecoveryContext != context.FineRecoveryDigest ||
                    !reference.ProcessedThrough.Equals(new FineOuterTime(0, 0)) || reference.ClosedThrough != 0 ||
                    !bytes.AsSpan().SequenceEqual(Encode(primary, origin, id, sequence, reference, limits))) return false;

                var wall = common.TimeProvenance.AccountedBoundary;
                var clock = new FineForegroundClock();
                clock.Accept(0);
                clock.TryClose(null, false);
                if (sequence != 1)
                {
                    if (sequence != 2 || reference.Inputs.Count != 1) return false;
                    var input = reference.Inputs[0];
                    var initialReference = FineForegroundReference.Create(rootIdentity, context.FineRecoveryDigest, rootIdentity,
                        0, clock.ProcessedThrough, 0, Array.Empty<FineForegroundReference.RecordedInput>(), limits);
                    var first = Encode(origin, origin, id, 1, initialReference, limits);
                    if (input.Kind != FineForegroundReference.InputKind.Observe || !input.At.Equals(clock.ProcessedThrough) ||
                        input.Predecessor != SpatialContractSha256.Compute(first) || input.WallEndpoint.CompareTo(wall) < 0)
                        return false;
                    // Regenerate the accepted-but-owed clock. No event or time
                    // effect can be inferred from a cold wall timestamp.
                    clock.Accept(input.AcceptedThrough);
                    wall = input.WallEndpoint;
                }
                else if (reference.Inputs.Count != 0) return false;
                if (clock.AcceptedThrough.Milliseconds != reference.AcceptedThrough ||
                    !clock.ProcessedThrough.Equals(reference.ProcessedThrough) || clock.ClosedThrough != reference.ClosedThrough)
                    return false;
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
            if (prior == null || prior.Sequence != 1 || prior.Reference.AcceptedThrough != prior.Reference.ClosedThrough ||
                observation.CapturedThrough <= prior.Reference.AcceptedThrough || observation.WallEndpoint.CompareTo(prior.AccountedWall) < 0)
                return null;
            var root = ReadRoot(original, limits, true);
            var primary = root.Fields[2].Value;
            var origin = root.Fields[3].Value.Fields[3].Value;
            var reference = FineForegroundReference.Create(prior.Reference.RootIdentity, prior.Reference.RecoveryContext,
                prior.Reference.ConfirmedIdentity, observation.CapturedThrough, prior.Reference.ProcessedThrough,
                prior.Reference.ClosedThrough, new[] { FineForegroundReference.RecordedInput.Observe(
                    prior.Reference.ProcessedThrough, observation.PredecessorSha256, observation.CapturedThrough,
                    observation.WallEndpoint) }, limits);
            return Encode(primary, origin, prior.SaveId, checked(prior.Sequence + 1), reference, limits);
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
