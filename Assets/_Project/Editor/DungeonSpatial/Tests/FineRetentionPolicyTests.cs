#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;

namespace DungeonBuilder.M0.Editor.DungeonSpatial
{
    // Native retention (2026-12-16): the version-bound retention threshold row. Measured value and its
    // rationale are in the retention evidence; these tests pin how it is authored, bound and refused.
    public sealed class FineRetentionPolicyTests
    {
        private static readonly byte[] Csv = File.ReadAllBytes(FineGeometryAuthoring.InputPath);
        private static readonly byte[] Export = File.ReadAllBytes(FineGeometryAuthoring.OutputPath);
        private const string Row = "retention.occupied.v1,RetentionPolicy,48,12288,,,,,\n";

        private static SpatialSerializedInputLimits Limits() =>
            SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile.Canonical.Serialized;

        private static byte[] Variant(Func<string, string> edit) => Encoding.UTF8.GetBytes(edit(Encoding.UTF8.GetString(Csv)));

        private static string Message(TestDelegate action) => Assert.Throws<InvalidDataException>(action).Message;

        [Test]
        public void CheckedInManifestCarriesTheMeasuredVersionBoundPolicy()
        {
            var limits = Limits();
            var policy = FineGeometryAuthoring.ReadVerifiedRetentionPolicy(Csv, Export, limits);
            Assert.That(Encoding.UTF8.GetString(Csv), Does.Contain(Row));
            Assert.That(policy.Records, Is.EqualTo(48));
            Assert.That(policy.ReferenceBytes, Is.EqualTo(12288));
            Assert.That(policy.Records, Is.LessThanOrEqualTo(limits.MaximumCollectionRecords / 2), "Validation lag keeps at least as much headroom as the segment uses.");
            Assert.That(SpatialContractSha256.Compute(Export), Is.EqualTo(FineSuccessorRegistry.ManifestSha256),
                "The policy is covered by the pinned manifest digest, so a change of value is a change of recovery context.");
            // Read directly from the exported manifest, exactly as the native coordinator receives it.
            Assert.That(FineRetentionPolicy.Read(Export, limits).Records, Is.EqualTo(policy.Records));
        }

        [Test]
        public void ChangingTheThresholdChangesTheManifestAndItsDigest()
        {
            byte[] variant = FineGeometryAuthoring.Build(Variant(text => text.Replace(Row, "retention.occupied.v1,RetentionPolicy,49,12288,,,,,\n")));
            Assert.That(variant.SequenceEqual(Export), Is.False);
            Assert.That(SpatialContractSha256.Compute(variant), Is.Not.EqualTo(FineSuccessorRegistry.ManifestSha256));
            Assert.That(FineRetentionPolicy.Read(variant, Limits()).Records, Is.EqualTo(49));
        }

        [Test]
        public void DueIsReachedByEitherRecordsOrReferenceBytes()
        {
            var policy = FineRetentionPolicy.Read(Export, Limits());
            Assert.That(policy.IsDue(47, 100), Is.False);
            Assert.That(policy.IsDue(48, 100), Is.True);
            Assert.That(policy.IsDue(0, 12287), Is.False);
            Assert.That(policy.IsDue(0, 12288), Is.True);
        }

        [Test]
        public void MalformedMissingDuplicateOrOutOfBoundPoliciesFailClosed()
        {
            var limits = Limits();
            string cap = (limits.MaximumCollectionRecords / 2 + 1).ToString();
            string[] json = new[] {
                // Missing, wrong identity, wrong shape.
                Encoding.UTF8.GetString(Export).Replace("\"Kind\": \"RetentionPolicy\"", "\"Kind\": \"Other\""),
                Encoding.UTF8.GetString(Export).Replace("\"Id\": \"retention.occupied.v1\"", "\"Id\": \"retention.occupied.v2\""),
                Encoding.UTF8.GetString(Export).Replace("48,\n                12288", "48"),
                Encoding.UTF8.GetString(Export).Replace("48,\n                12288", "48,\n                12288,\n                1"),
                // Out of bound: below the minimum, above half the production record bound, and bad byte thresholds.
                Encoding.UTF8.GetString(Export).Replace("48,\n                12288", "15,\n                12288"),
                Encoding.UTF8.GetString(Export).Replace("48,\n                12288", cap + ",\n                12288"),
                Encoding.UTF8.GetString(Export).Replace("48,\n                12288", "48,\n                0"),
                Encoding.UTF8.GetString(Export).Replace("48,\n                12288", "48,\n                " + (limits.MaximumInputBytes / 2 + 1)),
                // Not JSON.
                "{",
            };
            foreach (string manifest in json)
            {
                Assert.That(manifest, Is.Not.EqualTo(Encoding.UTF8.GetString(Export)), "The variant must differ.");
                Assert.That(Message(() => FineRetentionPolicy.Read(Encoding.UTF8.GetBytes(manifest), limits)), Is.EqualTo(FineRetentionPolicy.Invalid));
            }
            // A second policy row is also refused.
            string duplicate = Encoding.UTF8.GetString(Export).Replace("\"Kind\": \"Trigger\"", "\"Kind\": \"RetentionPolicy\"");
            Assert.That(Message(() => FineRetentionPolicy.Read(Encoding.UTF8.GetBytes(duplicate), limits)), Is.EqualTo(FineRetentionPolicy.Invalid));
            Assert.That(Message(() => FineRetentionPolicy.Read(null, limits)), Is.EqualTo(FineRetentionPolicy.Invalid));
        }

        [Test]
        public void AuthoringRefusesAMissingDuplicateOrMalformedPolicyRow()
        {
            Assert.That(Message(() => FineGeometryAuthoring.Build(Variant(text => text.Replace(Row, "")))), Is.EqualTo("fine.authoring.invalid_retention_policy_count"));
            Assert.That(Message(() => FineGeometryAuthoring.Build(Variant(text => text.Replace(Row, Row + "retention.occupied.v2,RetentionPolicy,48,12288,,,,,\n")))),
                Is.EqualTo("fine.authoring.invalid_retention_policy_count"));
            Assert.That(Message(() => FineGeometryAuthoring.Build(Variant(text => text.Replace(Row, "retention.occupied.v1,RetentionPolicy,48,,,,,,\n")))),
                Is.EqualTo("fine.authoring.invalid_value"));
            Assert.That(Message(() => FineGeometryAuthoring.Build(Variant(text => text.Replace(Row, "retention.occupied.v1,RetentionPolicy,48,12288,1,,,,\n")))),
                Is.EqualTo("fine.authoring.invalid_value"));
            Assert.That(Message(() => FineGeometryAuthoring.Build(Variant(text => text.Replace(Row, "retention.occupied.v1,RetentionPolicy,0,12288,,,,,\n")))),
                Is.EqualTo("fine.authoring.invalid_value"));
            Assert.That(Message(() => FineGeometryAuthoring.Build(Variant(text => text.Replace(Row, "retention.occupied.v2,RetentionPolicy,48,12288,,,,,\n")))),
                Is.EqualTo("fine.authoring.invalid_retention_policy_count"));
        }
    }
}
#endif
