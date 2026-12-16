using System;
using System.Linq;
using System.Text;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Derived immutable identity of the twelve inputs already validated by their
    // owning loaders. This object grants no save, migration or settlement authority.
    internal sealed class RecoveryContextIdentity
    {
        internal const int ComponentCount = 12;
        internal const string Domain = "DL-H1F4-context-v3\n";
        private const string ActiveManaDomain = "DL-H1F4-context-v4\n";
        private const string TrapApparatusDomain = "DL-H1F4-context-v5\n";
        private const string MonsterInvestmentDomain = "DL-H1F4-context-v6\n";
        private const string RevivalRestorationDomain = "DL-H1F4-context-v7\n";
        private const string QualifiedTrapRulesLf = "5a945f2fcd1c2dc8ea66a92be469eb5237748fe2074c4efcb87bd57ef2f91c66";
        private const string QualifiedTrapRulesCrLf = "c4697e8636b75ece8440ae2fdccfa00a6c27b95f73734f6182126bbd73d63df2";
        private readonly byte[][] inputs;
        private readonly string alternateHistoricalTrapDigest;
        private readonly bool hasRevivalRestoration;
        internal string Digest { get; }
        internal string LegacyDigest { get; }
        internal string ActiveManaDigest { get; }
        internal string TrapApparatusDigest { get; }
        internal string PriorMonsterInvestmentDigest { get; }

        internal RecoveryContextIdentity(params byte[][] validatedInputs) : this(validatedInputs, null) { }

        internal RecoveryContextIdentity(byte[][] validatedInputs, byte[] activeMana, byte[] trapRestoration = null,
            byte[] progression = null, byte[] actualCombat = null, byte[] revivalRestoration = null)
        {
            if (validatedInputs == null || validatedInputs.Length != ComponentCount ||
                validatedInputs.Any(b => b == null || b.Length == 0)) throw new ArgumentException(RecoveryEpisode.ContextMismatch);
            inputs = validatedInputs.Select(b => (byte[])b.Clone()).ToArray();
            LegacyDigest = DigestInputs(Domain, inputs);
            ActiveManaDigest = activeMana == null ? LegacyDigest : DigestInputs(ActiveManaDomain, inputs.Append(activeMana).ToArray());
            if (trapRestoration != null && activeMana == null) throw new ArgumentException(RecoveryEpisode.ContextMismatch);
            TrapApparatusDigest = trapRestoration == null ? ActiveManaDigest :
                DigestInputs(TrapApparatusDomain, inputs.Append(activeMana).Append(trapRestoration).ToArray());
            if ((progression == null) != (actualCombat == null) || progression != null && trapRestoration == null)
                throw new ArgumentException(RecoveryEpisode.ContextMismatch);
            if (revivalRestoration != null && progression == null) throw new ArgumentException(RecoveryEpisode.ContextMismatch);
            if (progression != null)
            {
                // The qualified schema-22 player shipped these exact LF rules.
                // Windows development checkouts also supplied the exact CRLF form.
                // Current bindings continue to hash the original consumed bytes.
                byte[] alternate = SpatialContractSha256.Compute(trapRestoration) switch
                {
                    QualifiedTrapRulesLf => Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(trapRestoration).Replace("\n", "\r\n")),
                    QualifiedTrapRulesCrLf => Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(trapRestoration).Replace("\r\n", "\n")),
                    _ => null
                };
                if (alternate != null)
                    alternateHistoricalTrapDigest = DigestInputs(TrapApparatusDomain, inputs.Append(activeMana).Append(alternate).ToArray());
            }
            var investmentInputs = inputs.Append(activeMana).Append(trapRestoration).Append(progression).Append(actualCombat);
            PriorMonsterInvestmentDigest = progression == null ? TrapApparatusDigest :
                DigestInputs(MonsterInvestmentDomain, investmentInputs.ToArray());
            hasRevivalRestoration = revivalRestoration != null;
            Digest = revivalRestoration == null ? PriorMonsterInvestmentDigest :
                DigestInputs(RevivalRestorationDomain, investmentInputs.Append(revivalRestoration).ToArray());
        }

        internal string FineSuccessorDigest(byte[] fineManifest, FineFloorConstructionRules floors = null)
        {
            if (!hasRevivalRestoration || fineManifest == null ||
                SpatialContractSha256.Compute(fineManifest) != FineSuccessorRegistry.ManifestSha256)
                throw new ArgumentException(RecoveryEpisode.ContextMismatch);
            // The v7 digest commits to the exact common consumed configuration.
            // Fixed-order framed components add the native rules and export.
            var executor = RunSimulation.RunCheckpointCodec.Bytes(writer =>
            {
                writer.Write(FineSuccessorRegistry.Scheduler);
                writer.Write(FineSuccessorRegistry.Executable);
                writer.Write(FineRetreatPolicy.ProtectedId);
                writer.Write(1);
                writer.Write(FineSuccessorRegistry.SpatialRegistration);
                writer.Write(FineSuccessorRegistry.Admission);
                writer.Write(FineSuccessorRegistry.ForegroundReference);
                writer.Write(FineSuccessorRegistry.EnvelopeVersion);
            });
            var components = new[] { Encoding.ASCII.GetBytes(Digest), executor, fineManifest };
            if (floors != null) components = components.Append(Encoding.ASCII.GetBytes(floors.Identity)).ToArray();
            return DigestInputs(FineSuccessorRegistry.RecoveryContextDomain, components);
        }

        private static string DigestInputs(string domain, byte[][] components)
        {
            var prefix = Encoding.ASCII.GetBytes(domain);
            var framed = new byte[prefix.Length + components.Length * 32];
            Buffer.BlockCopy(prefix, 0, framed, 0, prefix.Length);
            using var hash = System.Security.Cryptography.SHA256.Create();
            for (int i = 0; i < components.Length; i++)
            {
                byte[] digest = hash.ComputeHash(components[i]);
                Buffer.BlockCopy(digest, 0, framed, prefix.Length + i * 32, 32);
            }
            return SpatialContractSha256.Compute(framed);
        }
        internal byte[] GetInput(int index) => (byte[])inputs[index].Clone();
        internal bool Matches(TimeProvenance time) => time?.Mode == TimeProvenance.PreciseMode && time.RecoveryContextSha256 == Digest;
        internal bool MatchesLegacy(TimeProvenance time) =>
            time?.Mode == TimeProvenance.PreciseMode && time.RecoveryContextSha256 == LegacyDigest;
        internal bool MatchesActiveMana(TimeProvenance time) =>
            time?.Mode == TimeProvenance.PreciseMode && time.RecoveryContextSha256 == ActiveManaDigest;
        internal bool MatchesTrapApparatus(TimeProvenance time) =>
            time?.Mode == TimeProvenance.PreciseMode && (time.RecoveryContextSha256 == TrapApparatusDigest ||
                alternateHistoricalTrapDigest != null && time.RecoveryContextSha256 == alternateHistoricalTrapDigest);

        // Schema activation may add only successor registration records to the
        // compatibility table. No numerical rules or existing records are replaced.
        internal bool SupportsHistorical(RecoveryContextIdentity original, SpatialSerializedInputLimits limits)
        {
            if (original == null) return false;
            for (int i = 0; i < ComponentCount; i++)
                if (i != 9 && !inputs[i].AsSpan().SequenceEqual(original.inputs[i])) return false;
            if (inputs[9].AsSpan().SequenceEqual(original.inputs[9])) return true;
            var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
            if (!ContractJson.TryParse(original.inputs[9], limits, issues, out var before, true) ||
                !ContractJson.TryParse(inputs[9], limits, issues, out var after, true) || before.Kind != ContractJsonKind.Object ||
                after.Kind != ContractJsonKind.Object || before.Fields.Count != after.Fields.Count) return false;
            for (int i = 0; i < before.Fields.Count; i++)
            {
                var oldField = before.Fields[i]; var newField = after.Fields[i];
                if (oldField.Key != newField.Key) return false;
                if (oldField.Value.Kind == ContractJsonKind.Array && newField.Value.Kind == ContractJsonKind.Array)
                {
                    var retained = newField.Value.Items.Where(n => !SuccessorRegistration(n)).ToArray();
                    if (retained.Length != oldField.Value.Items.Count) return false;
                    for (int j = 0; j < retained.Length; j++) if (!SameNode(oldField.Value.Items[j], retained[j], limits)) return false;
                }
                else if (!SameNode(oldField.Value, newField.Value, limits)) return false;
            }
            return true;
        }
        private static bool SuccessorRegistration(ContractJsonNode node) => node.Kind == ContractJsonKind.Object &&
            node.Fields.Any(f => f.Key == "TargetSchemaVersion" && f.Value.Kind == ContractJsonKind.Number && f.Value.Text == "17");
        private static bool SameNode(ContractJsonNode a, ContractJsonNode b, SpatialSerializedInputLimits limits)
        {
            var wa = new ContractJsonWriter(limits); var wb = new ContractJsonWriter(limits);
            DetachedCompleteSaveContract.WriteCanonicalNode(wa, a); DetachedCompleteSaveContract.WriteCanonicalNode(wb, b);
            return wa.Finish().AsSpan().SequenceEqual(wb.Finish());
        }
    }

    // Supplied only by an independently trusted producer/evidence integration.
    // Save labels, a user-supplied digest, or hashing current defaults cannot
    // implement this authority. No default production evidence is fabricated.
    internal interface IHistoricalRecoveryEvidence
    {
        bool TryGetProvenInputs(byte[] exactSourceSave, out RecoveryContextIdentity originalInputs);
    }
}
