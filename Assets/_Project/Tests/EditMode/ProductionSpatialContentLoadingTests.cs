#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public class ProductionSpatialContentLoadingTests
    {
        private const string Root = "Assets/_Project/Data/Production/DungeonSpatial/";
        private TextAsset manifest;
        private TextAsset catalog;
        private TextAsset english;
        private TextAsset limits;

        [SetUp]
        public void SetUp()
        {
            manifest = Asset("content_manifest.json");
            catalog = Asset("dungeon_spatial_content.json");
            english = Asset("string_table_en.json");
            limits = Asset("validation_limits.json");
        }

        [Test]
        public void CommittedProductionSet_LoadsDeterministicallyAndRetainsManifest()
        {
            var service = new ContentService();
            ProductionSpatialContentLoadResult first = Load(service);
            ProductionSpatialContentLoadResult second = Load(service);

            Assert.That(first.Success, Is.True, Join(first));
            Assert.That(second.Success, Is.True, Join(second));
            Assert.That(first.Value.Manifest.contentVersion, Is.EqualTo("0.3.0"));
            Assert.That(first.Value.Catalog.Metadata.ContentVersion, Is.EqualTo("0.3.0"));
            CollectionAssert.AreEqual(new[] { "dungeon_spatial_content", "string_table" },
                first.Value.Manifest.requiredSchemas.Select(value => value.schemaId));
            Assert.That(first.Value.Languages, Has.Count.EqualTo(1));
            Assert.That(first.Value.Languages[0].language, Is.EqualTo("en"));
            Assert.That(JsonUtility.ToJson(first.Value.Catalog),
                Is.EqualTo(JsonUtility.ToJson(second.Value.Catalog)));
        }

        [Test]
        public void SyntheticLanguage_PermutationPublishesOrdinalDetachedCollection()
        {
            StringTable synthetic = JsonUtility.FromJson<StringTable>(english.text);
            synthetic.language = "test-language";
            foreach (StringEntry entry in synthetic.entries) entry.text = "test:" + entry.key;
            var syntheticAsset = new TextAsset(System.Text.Encoding.UTF8.GetString(
                ProductionSpatialGeneratedSetParser.SerializeCanonical(synthetic)));
            var service = new ContentService();

            ProductionSpatialContentLoadResult result = service.LoadProductionSpatialContent(
                manifest, catalog, new[] { syntheticAsset, english }, limits);
            Assert.That(result.Success, Is.True, Join(result));
            CollectionAssert.AreEqual(new[] { "en", "test-language" },
                service.ProductionSpatialContent.Languages.Select(value => value.language));

            StringTable callerCopy = result.Value.Languages[0];
            callerCopy.language = "mutated";
            callerCopy.entries[0].text = "mutated";
            Assert.That(service.ProductionSpatialContent.Languages[0].language, Is.EqualTo("en"));
            Assert.That(service.ProductionSpatialContent.Languages[0].entries[0].text, Is.Not.EqualTo("mutated"));
        }

        [Test]
        public void BothLanguagePermutationsProduceEquivalentCanonicalPublicationWithoutMutatingInputs()
        {
            TextAsset additional = Language("test-language", null);
            TextAsset[] forward = { english, additional };
            TextAsset[] reverse = { additional, english };
            byte[][] before = forward.Select(asset => (byte[])asset.bytes.Clone()).ToArray();
            byte[] manifestBefore = (byte[])manifest.bytes.Clone();
            byte[] catalogBefore = (byte[])catalog.bytes.Clone();
            byte[] limitsBefore = (byte[])limits.bytes.Clone();

            ProductionSpatialContentLoadResult first = LoadWith(manifest, catalog, forward);
            ProductionSpatialContentLoadResult second = LoadWith(manifest, catalog, reverse);

            Assert.That(first.Success, Is.True, Join(first));
            Assert.That(second.Success, Is.True, Join(second));
            Assert.That(Canonical(first.Value), Is.EqualTo(Canonical(second.Value)));
            CollectionAssert.AreEqual(new[] { english, additional }, forward);
            CollectionAssert.AreEqual(new[] { additional, english }, reverse);
            CollectionAssert.AreEqual(before[0], english.bytes);
            CollectionAssert.AreEqual(before[1], additional.bytes);
            CollectionAssert.AreEqual(manifestBefore, manifest.bytes);
            CollectionAssert.AreEqual(catalogBefore, catalog.bytes);
            CollectionAssert.AreEqual(limitsBefore, limits.bytes);
        }

        // Complete perimeter authoring adds 40 openings to the reviewed 47-record English package.
        private const int EnglishPackageRecords = 87;
        private const int BilingualPackageRecords = EnglishPackageRecords + 6;

        [Test]
        public void CompleteLoadUsesOneExactNestedRecordBoundary()
        {
            TextAsset additional = Language("test-language", null);
            Assert.That(LoadWithLimits(new[] { english }, Limits(EnglishPackageRecords, 32768)).Success, Is.True);
            AssertWorkloadFailure(new[] { english, additional }, Limits(EnglishPackageRecords, 32768));
            Assert.That(LoadWithLimits(new[] { english, additional }, Limits(BilingualPackageRecords, 32768)).Success, Is.True);
            AssertWorkloadFailure(new[] { english, additional }, Limits(BilingualPackageRecords - 1, 32768));
        }

        [Test]
        public void CompleteLoadUsesOneExactDerivedStringCharacterBoundary()
        {
            TextAsset additional = Language("test-language", null);
            TextAsset[] languages = { english, additional };
            int exact = FindMinimumStringLimit(languages, BilingualPackageRecords);

            Assert.That(LoadWithLimits(languages, Limits(BilingualPackageRecords, exact)).Success, Is.True);
            AssertWorkloadFailure(languages, Limits(BilingualPackageRecords, exact - 1));

            TextAsset oneMoreCharacter = Language("test-language", table => table.entries[0].text += "x");
            AssertWorkloadFailure(new[] { english, oneMoreCharacter }, Limits(BilingualPackageRecords, exact));
        }

        [Test]
        public void SharedStrictBudgetRejectsMultipleTablesAndStopsBeforeLaterMalformedInput()
        {
            TextAsset first = Language("test-a", null);
            TextAsset second = Language("test-b", null);
            TextAsset third = Language("test-c", null);
            TextAsset constrained = Limits(BilingualPackageRecords, 32768);

            ProductionSpatialContentLoadResult forward = LoadWithLimits(
                new[] { english, first, second, third }, constrained);
            ProductionSpatialContentLoadResult reverse = LoadWithLimits(
                new[] { third, second, first, english }, constrained);
            CollectionAssert.AreEqual(new[] { ProductionSpatialContentLoadingDiagnostic.WorkloadExceeded },
                forward.Diagnostics);
            CollectionAssert.AreEqual(forward.Diagnostics, reverse.Diagnostics);

            int exactEnglishCharacters = FindMinimumStringLimit(new[] { english }, EnglishPackageRecords);
            TextAsset oversized = Language("test-large", table => table.entries[0].text +=
                new string('x', exactEnglishCharacters));
            TextAsset malformed = new TextAsset("{\n");
            ProductionSpatialContentLoadResult stopped = LoadWithLimits(
                new[] { english, oversized, malformed }, Limits(128, exactEnglishCharacters));
            CollectionAssert.AreEqual(new[] { ProductionSpatialContentLoadingDiagnostic.WorkloadExceeded },
                stopped.Diagnostics);
            CollectionAssert.AreEqual(stopped.Diagnostics, LoadWithLimits(
                new[] { english, oversized, malformed }, Limits(128, exactEnglishCharacters)).Diagnostics);
        }

        [Test]
        public void MixedLanguageFailuresReturnIdenticalDiagnosticsForEveryPermutation()
        {
            int exactEnglishCharacters = FindMinimumStringLimit(new[] { english }, EnglishPackageRecords);
            TextAsset constrained = Limits(128, exactEnglishCharacters);
            TextAsset oversized = Language("test-oversized", table => table.entries[0].text +=
                new string('x', exactEnglishCharacters));
            TextAsset malformed = new TextAsset("{\n");
            TextAsset additional = Language("test-noncanonical", null);
            TextAsset noncanonical = new TextAsset(additional.text.TrimEnd());

            AssertEveryPermutationMatches(new[] { english, oversized, malformed }, constrained);
            CollectionAssert.AreEqual(
                new[] { ProductionSpatialContentLoadingDiagnostic.WorkloadExceeded },
                LoadWithLimits(new[] { english, oversized, malformed }, constrained).Diagnostics);
            AssertEveryPermutationMatches(
                new[] { english, oversized, malformed, noncanonical }, constrained);
            AssertEveryPermutationMatches(
                new[] { english, malformed, new TextAsset("{}\n"), noncanonical }, limits);
            CollectionAssert.AreEqual(
                new[] { ProductionSpatialContentLoadingDiagnostic.InvalidLanguageTable },
                LoadWithLimits(new[] { english, malformed, new TextAsset("{}\n"), noncanonical },
                    limits).Diagnostics);
        }

        [Test]
        public void CumulativeDiagnosticLimitIsBoundedAndOrderIndependent()
        {
            TextAsset[] invalid = Enumerable.Range(0, 12)
                .Select(index => new TextAsset(index % 2 == 0 ? "{\n" : "{}\n"))
                .ToArray();
            TextAsset constrained = Limits(512, 32768, 3);

            ProductionSpatialContentLoadResult forward = LoadWithLimits(invalid, constrained);
            TextAsset[] reverse = (TextAsset[])invalid.Clone();
            Array.Reverse(reverse);
            ProductionSpatialContentLoadResult reversed = LoadWithLimits(reverse, constrained);
            CollectionAssert.AreEqual(
                new[] { ProductionSpatialContentLoadingDiagnostic.WorkloadExceeded },
                forward.Diagnostics);
            CollectionAssert.AreEqual(forward.Diagnostics, reversed.Diagnostics);
            CollectionAssert.AreEqual(forward.Diagnostics,
                LoadWithLimits((TextAsset[])invalid.Clone(), constrained).Diagnostics);
        }

        [Test]
        public void RepeatedDiagnosticAttemptsConsumeExactCumulativeIssueCapacity()
        {
            TextAsset repeated = RepeatedMissingRequiredFieldLanguage();
            TextAsset malformed = new TextAsset("{\n");

            CollectionAssert.AreEqual(
                new[] { ProductionSpatialContentLoadingDiagnostic.WorkloadExceeded },
                LoadWithLimits(new[] { repeated }, Limits(512, 32768, 3)).Diagnostics);
            CollectionAssert.AreEqual(
                new[] { ProductionSpatialContentLoadingDiagnostic.InvalidLanguageTable },
                LoadWithLimits(new[] { repeated }, Limits(512, 32768, 4)).Diagnostics);
            CollectionAssert.AreEqual(
                new[] { ProductionSpatialContentLoadingDiagnostic.InvalidLanguageTable },
                LoadWithLimits(new[] { repeated, malformed }, Limits(512, 32768, 5)).Diagnostics);

            TextAsset[] source = { english, repeated, malformed };
            byte[][] before = source.Select(asset => (byte[])asset.bytes.Clone()).ToArray();
            ProductionSpatialContentLoadingDiagnostic[] expected =
                { ProductionSpatialContentLoadingDiagnostic.WorkloadExceeded };
            foreach (TextAsset[] permutation in Permutations(source))
            {
                var service = new ContentService();
                Assert.That(Load(service).Success, Is.True);
                ProductionSpatialContentSnapshot published = service.ProductionSpatialContent;
                ProductionSpatialContentLoadResult result = service.LoadProductionSpatialContent(
                    manifest, catalog, permutation, Limits(512, 32768, 4));
                CollectionAssert.AreEqual(expected, result.Diagnostics);
                Assert.That(result.Value, Is.Null);
                Assert.That(service.ProductionSpatialContent, Is.SameAs(published));
            }

            for (int index = 0; index < source.Length; index++)
                CollectionAssert.AreEqual(before[index], source[index].bytes);
        }

        [Test]
        public void NoncanonicalDiagnosticsConsumeTheCumulativeIssueCapacity()
        {
            TextAsset first = NoncanonicalLanguage("test-noncanonical-a");
            TextAsset second = NoncanonicalLanguage("test-noncanonical-b");
            TextAsset malformed = new TextAsset("{\n");

            ProductionSpatialContentWorkloadLimitParseResult parsedLimits =
                ProductionSpatialContentWorkloadLimitParser.Parse(limits);
            Assert.That(parsedLimits.Success, Is.True);
            StringTable decoded = JsonUtility.FromJson<StringTable>(first.text);
            Assert.That(first.bytes.SequenceEqual(
                ProductionSpatialGeneratedSetParser.SerializeCanonical(decoded)), Is.False);
            ProductionSpatialLanguageResult direct =
                ProductionSpatialGeneratedSetParser.ParseAndValidateLanguage(
                    first.bytes, parsedLimits.Limits);
            Assert.That(direct.Success, Is.False);
            Assert.That(direct.Value, Is.Null);
            CollectionAssert.AreEqual(
                new[] { ProductionSpatialGeneratedSetDiagnostic.NoncanonicalOutput },
                direct.Diagnostics);
            CollectionAssert.DoesNotContain(direct.Diagnostics,
                ProductionSpatialGeneratedSetDiagnostic.InvalidTrailingNewline);
            CollectionAssert.DoesNotContain(direct.Diagnostics,
                ProductionSpatialGeneratedSetDiagnostic.MalformedJson);

            CollectionAssert.AreEqual(
                new[] { ProductionSpatialContentLoadingDiagnostic.InvalidLanguageTable },
                LoadWithLimits(new[] { first }, Limits(512, 32768, 1)).Diagnostics);
            AssertEveryPermutationMatches(new[] { first, second }, Limits(512, 32768, 1));
            CollectionAssert.AreEqual(
                new[] { ProductionSpatialContentLoadingDiagnostic.WorkloadExceeded },
                LoadWithLimits(new[] { first, second }, Limits(512, 32768, 1)).Diagnostics);

            TextAsset[] mixed = { english, first, malformed };
            AssertEveryPermutationMatches(mixed, Limits(512, 32768, 2));
            CollectionAssert.AreEqual(
                new[] { ProductionSpatialContentLoadingDiagnostic.InvalidLanguageTable },
                LoadWithLimits(mixed, Limits(512, 32768, 2)).Diagnostics);
            AssertEveryPermutationMatches(mixed, Limits(512, 32768, 1));
            CollectionAssert.AreEqual(
                new[] { ProductionSpatialContentLoadingDiagnostic.WorkloadExceeded },
                LoadWithLimits(mixed, Limits(512, 32768, 1)).Diagnostics);

            byte[][] before = mixed.Select(asset => (byte[])asset.bytes.Clone()).ToArray();
            foreach (TextAsset[] permutation in Permutations(mixed))
            {
                var service = new ContentService();
                Assert.That(Load(service).Success, Is.True);
                ProductionSpatialContentSnapshot published = service.ProductionSpatialContent;
                ProductionSpatialContentLoadResult failure = service.LoadProductionSpatialContent(
                    manifest, catalog, permutation, Limits(512, 32768, 1));
                CollectionAssert.AreEqual(
                    new[] { ProductionSpatialContentLoadingDiagnostic.WorkloadExceeded },
                    failure.Diagnostics);
                Assert.That(failure.Value, Is.Null);
                Assert.That(service.ProductionSpatialContent, Is.SameAs(published));
            }
            for (int index = 0; index < mixed.Length; index++)
                CollectionAssert.AreEqual(before[index], mixed[index].bytes);
        }

        [Test]
        public void BlankLanguageAndMissingEnglishConsumeTheCumulativeIssueCapacity()
        {
            TextAsset blankA = Language("", null);
            TextAsset blankB = Language("", table => table.entries[0].text += "x");
            TextAsset duplicateA = Language("test-duplicate-budget", null);
            TextAsset duplicateB = Language("test-duplicate-budget", table =>
                table.entries[0].text += "x");

            CollectionAssert.AreEqual(
                new[] { ProductionSpatialContentLoadingDiagnostic.BlankLanguageIdentity },
                LoadWithLimits(new[] { english, blankA }, Limits(512, 32768, 1)).Diagnostics);
            AssertEveryPermutationMatches(
                new[] { english, blankA, blankB }, Limits(512, 32768, 1));
            CollectionAssert.AreEqual(
                new[] { ProductionSpatialContentLoadingDiagnostic.WorkloadExceeded },
                LoadWithLimits(new[] { english, blankA, blankB }, Limits(512, 32768, 1)).Diagnostics);
            CollectionAssert.AreEqual(
                new[] { ProductionSpatialContentLoadingDiagnostic.WorkloadExceeded },
                LoadWithLimits(new[] { blankA }, Limits(512, 32768, 1)).Diagnostics);
            CollectionAssert.AreEqual(
                new[] { ProductionSpatialContentLoadingDiagnostic.DuplicateLanguageIdentity },
                LoadWithLimits(new[] { english, duplicateA, duplicateB },
                    Limits(512, 32768, 1)).Diagnostics);
            AssertEveryPermutationMatches(
                new[] { duplicateA, duplicateB }, Limits(512, 32768, 1));
            CollectionAssert.AreEqual(
                new[] { ProductionSpatialContentLoadingDiagnostic.WorkloadExceeded },
                LoadWithLimits(new[] { duplicateA, duplicateB },
                    Limits(512, 32768, 1)).Diagnostics);
        }

        [Test]
        public void LocalizationCoverageDiagnosticsConsumeTheCumulativeIssueCapacity()
        {
            TextAsset invalidA = Language("test-coverage-a", table =>
                table.entries[table.entries.Length - 1].key = "test.coverage.extra.a");
            TextAsset invalidB = Language("test-coverage-b", table =>
                table.entries[table.entries.Length - 1].key = "test.coverage.extra.b");

            AssertStandaloneLanguageValid(invalidA);
            AssertStandaloneLanguageValid(invalidB);

            CollectionAssert.AreEqual(
                new[] { ProductionSpatialContentLoadingDiagnostic.LocalizationCoverageInvalid },
                LoadWithLimits(new[] { english, invalidA }, Limits(512, 32768, 1)).Diagnostics);
            ProductionSpatialContentLoadingDiagnostic[] expected =
                { ProductionSpatialContentLoadingDiagnostic.WorkloadExceeded };
            CollectionAssert.AreEqual(expected,
                LoadWithLimits(new[] { english, invalidA, invalidB }, Limits(512, 32768, 1)).Diagnostics);
            CollectionAssert.AreEqual(expected,
                LoadWithLimits(new[] { invalidB, english, invalidA }, Limits(512, 32768, 1)).Diagnostics);
        }

        [Test]
        public void DuplicateAndMissingEnglishDiagnosticsArePermutationIndependent()
        {
            TextAsset duplicate = Language("test-duplicate", null);
            TextAsset missingA = Language("test-a", null);
            TextAsset missingB = Language("test-b", null);

            AssertEveryPermutationMatches(new[] { english, duplicate, duplicate }, limits);
            AssertEveryPermutationMatches(new[] { missingA, missingB }, limits);
        }

        [Test]
        public void EveryFailedPermutationPreservesPriorPublicationAndSources()
        {
            int exactEnglishCharacters = FindMinimumStringLimit(new[] { english }, EnglishPackageRecords);
            TextAsset oversized = Language("test-oversized", table => table.entries[0].text +=
                new string('x', exactEnglishCharacters));
            TextAsset malformed = new TextAsset("{\n");
            TextAsset[] source = { english, oversized, malformed };
            byte[][] before = source.Select(asset => (byte[])asset.bytes.Clone()).ToArray();
            ProductionSpatialContentLoadingDiagnostic[] expected = null;

            foreach (TextAsset[] permutation in Permutations(source))
            {
                var service = new ContentService();
                Assert.That(Load(service).Success, Is.True);
                ProductionSpatialContentSnapshot published = service.ProductionSpatialContent;
                ProductionSpatialContentLoadResult result = service.LoadProductionSpatialContent(
                    manifest, catalog, permutation, Limits(128, exactEnglishCharacters));
                Assert.That(result.Success, Is.False);
                Assert.That(result.Value, Is.Null);
                Assert.That(service.ProductionSpatialContent, Is.SameAs(published));
                if (expected == null) expected = result.Diagnostics;
                else CollectionAssert.AreEqual(expected, result.Diagnostics);
            }

            for (int index = 0; index < source.Length; index++)
                CollectionAssert.AreEqual(before[index], source[index].bytes);
        }

        [Test]
        public void CumulativeFailureNeverPartiallyPublishesAndPreservesExactPriorSnapshot()
        {
            var service = new ContentService();
            Assert.That(Load(service).Success, Is.True);
            ProductionSpatialContentSnapshot before = service.ProductionSpatialContent;
            TextAsset additional = Language("test-language", null);

            ProductionSpatialContentLoadResult failure = service.LoadProductionSpatialContent(
                manifest, catalog, new[] { english, additional }, Limits(EnglishPackageRecords, 32768));

            CollectionAssert.AreEqual(new[] { ProductionSpatialContentLoadingDiagnostic.WorkloadExceeded },
                failure.Diagnostics);
            Assert.That(service.ProductionSpatialContent, Is.SameAs(before));
        }

        [TestCase("manifest")]
        [TestCase("catalog")]
        [TestCase("limits")]
        [TestCase("languages")]
        [TestCase("emptyLanguages")]
        [TestCase("nullLanguage")]
        public void MissingInputs_FailWithoutThrowOrPublication(string missing)
        {
            var service = new ContentService();
            TextAsset[] languages = missing == "languages" ? null :
                missing == "emptyLanguages" ? Array.Empty<TextAsset>() :
                missing == "nullLanguage" ? new TextAsset[] { null } : new[] { english };
            Assert.DoesNotThrow(() => service.LoadProductionSpatialContent(
                missing == "manifest" ? null : manifest,
                missing == "catalog" ? null : catalog,
                languages,
                missing == "limits" ? null : limits));
            Assert.That(service.ProductionSpatialContent, Is.Null);
        }

        [Test]
        public void MissingAndDuplicateEnglishAndDuplicateAdditionalLanguage_FailClosed()
        {
            TextAsset test = Language("test-language", null);
            AssertFailure(new[] { test }, ProductionSpatialContentLoadingDiagnostic.MissingEnglish);
            AssertFailure(new[] { english, english }, ProductionSpatialContentLoadingDiagnostic.DuplicateLanguageIdentity);
            AssertFailure(new[] { english, test, test }, ProductionSpatialContentLoadingDiagnostic.DuplicateLanguageIdentity);
        }

        [TestCase("{\n")]
        [TestCase("{}\n")]
        [TestCase(" { }\n")]
        public void MalformedOrNoncanonicalLanguage_Fails(string json)
        {
            AssertFailure(new[] { english, new TextAsset(json) },
                ProductionSpatialContentLoadingDiagnostic.InvalidLanguageTable);
        }

        [Test]
        public void InvalidLimitsAndMalformedBaseInputs_FailClosed()
        {
            var service = new ContentService();
            Assert.That(service.LoadProductionSpatialContent(manifest, catalog, new[] { english },
                new TextAsset("{}" )).Success, Is.False);
            Assert.That(service.LoadProductionSpatialContent(new TextAsset("{}\n"), catalog,
                new[] { english }, limits).Success, Is.False);
            Assert.That(service.LoadProductionSpatialContent(manifest, new TextAsset("{}\n"),
                new[] { english }, limits).Success, Is.False);
            Assert.That(service.ProductionSpatialContent, Is.Null);
        }

        [Test]
        public void CanonicalIdentityVersionRegistrationAndLocalizationDefectsFailClosed()
        {
            ProductionSpatialContentManifest wrongVersion =
                JsonUtility.FromJson<ProductionSpatialContentManifest>(manifest.text);
            wrongVersion.contentVersion = "test.mismatch";
            Assert.That(LoadWith(Asset(wrongVersion), catalog, new[] { english }).Success, Is.False);

            ProductionSpatialContentManifest wrongRegistration =
                JsonUtility.FromJson<ProductionSpatialContentManifest>(manifest.text);
            wrongRegistration.requiredSchemas[0].schemaVersion++;
            Assert.That(LoadWith(Asset(wrongRegistration), catalog, new[] { english }).Success, Is.False);

            SpatialContentCatalog wrongCatalog = JsonUtility.FromJson<SpatialContentCatalog>(catalog.text);
            wrongCatalog.Metadata.SchemaId = "test.wrong";
            Assert.That(LoadWith(manifest, Asset(wrongCatalog), new[] { english }).Success, Is.False);

            AssertFailure(new[] { english, Language("test-language", table =>
                table.entries[1].key = table.entries[0].key) },
                ProductionSpatialContentLoadingDiagnostic.InvalidLanguageTable);
            AssertFailure(new[] { Language("", null) },
                ProductionSpatialContentLoadingDiagnostic.BlankLanguageIdentity);
        }

        [Test]
        public void CoverageSchemaBlankAndNoncanonicalAdditionalLanguage_Fail()
        {
            AssertFailure(new[] { english, Language("test-language", table =>
                table.entries = table.entries.Skip(1).ToArray()) },
                ProductionSpatialContentLoadingDiagnostic.LocalizationCoverageInvalid);
            TextAsset invalidCoverage = Language("test-language", table =>
                table.entries[table.entries.Length - 1].key = "test.extra");
            AssertStandaloneLanguageValid(invalidCoverage);
            AssertFailure(new[] { english, invalidCoverage },
                ProductionSpatialContentLoadingDiagnostic.LocalizationCoverageInvalid);
            AssertFailure(new[] { english, Language("test-language", table =>
                table.entries[0].text = "") },
                ProductionSpatialContentLoadingDiagnostic.InvalidLanguageTable);
            AssertFailure(new[] { english, Language("test-language", table =>
                table.schema = "wrong") },
                ProductionSpatialContentLoadingDiagnostic.InvalidLanguageTable);
            AssertFailure(new[] { english, new TextAsset(english.text.TrimEnd()) },
                ProductionSpatialContentLoadingDiagnostic.InvalidLanguageTable);
        }

        [Test]
        public void EachGeneratedInputRejectsNoncanonicalBytes()
        {
            Assert.That(LoadWith(new TextAsset(manifest.text.TrimEnd()), catalog, new[] { english }).Success, Is.False);
            Assert.That(LoadWith(manifest, new TextAsset(catalog.text.TrimEnd()), new[] { english }).Success, Is.False);
            AssertFailure(new[] { new TextAsset(english.text.TrimEnd()) },
                ProductionSpatialContentLoadingDiagnostic.InvalidLanguageTable);
            TextAsset additional = Language("test-language", null);
            AssertFailure(new[] { english, new TextAsset(additional.text.TrimEnd()) },
                ProductionSpatialContentLoadingDiagnostic.InvalidLanguageTable);
        }

        [Test]
        public void EveryPublishedGraphIsDetachedAndDoesNotBecomeSavePersistenceAuthority()
        {
            ProductionSpatialContentSnapshot snapshot = LoadWith(
                manifest, catalog, new[] { english }).Value;
            ProductionSpatialContentManifest publishedManifest = snapshot.Manifest;
            SpatialContentCatalog publishedCatalog = snapshot.Catalog;
            IReadOnlyList<StringTable> publishedLanguages = snapshot.Languages;
            publishedManifest.requiredSchemas[0].schemaId = "mutated";
            publishedCatalog.Rooms[0].LocalizationKey = "mutated";
            publishedCatalog.Rooms[0].ConnectionPoints[0].ConnectionPointId = "mutated";
            publishedLanguages[0].entries[0].key = "mutated";

            Assert.That(snapshot.Manifest.requiredSchemas[0].schemaId, Is.Not.EqualTo("mutated"));
            Assert.That(snapshot.Catalog.Rooms[0].LocalizationKey, Is.Not.EqualTo("mutated"));
            Assert.That(snapshot.Catalog.Rooms[0].ConnectionPoints[0].ConnectionPointId,
                Is.Not.EqualTo("mutated"));
            Assert.That(snapshot.Languages[0].entries[0].key, Is.Not.EqualTo("mutated"));
            Assert.That(SaveMigration.LatestSchemaVersion, Is.EqualTo(CanonicalSaveSchemaVersions.MonsterInvestmentIntroduction));
            Assert.That(typeof(SaveData).GetFields(BindingFlags.Instance | BindingFlags.Public)
                .Any(field => field.FieldType == typeof(ProductionSpatialContentSnapshot)), Is.False);

            FieldInfo authority = typeof(SaveData).GetField("canonicalSpatialAuthority");
            FieldInfo floors = typeof(SaveData).GetField("spatialFloors");
            FieldInfo validated = typeof(SaveData).GetField("validatedCanonicalSpatialState",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(authority, Is.Not.Null);
            Assert.That(floors, Is.Not.Null);
            Assert.That(validated, Is.Not.Null);
            Assert.That(authority.IsNotSerialized, Is.True);
            Assert.That(floors.IsNotSerialized, Is.True);
            Assert.That(validated.IsNotSerialized, Is.True);

            string schemaSixJson = JsonUtility.ToJson(new SaveRoot
                { schemaVersion = SaveMigration.LegacyCompatibilitySchemaVersion, primary = new SaveData() });
            Assert.That(schemaSixJson, Does.Not.Contain("canonicalSpatialAuthority"));
            Assert.That(schemaSixJson, Does.Not.Contain("spatialFloors"));
        }

        // Inactive delivery (gameplay decision log, 2026-12-15 PR #285 entry): the schema-24 native successor
        // is reachable only through explicit qualification-only entries. Every production reference to an
        // opener, lease, save writer or schema-24 token is pinned here by file and count; a new caller fails until reviewed.
        // Counts change only with an owner decision. 2026-12-22: lowered for the removed saving at every event, and the
        // running dungeon and its saves pinned. 2026-12-23: the approved native preview entry, NativePlay, and its one caller,
        // GameRoot.Native.cs. NativeStartIsOnlyPossibleInThePreview proves that the normal game cannot reach it.
        [Test]
        public void InactiveNativeSuccessorHasNoNewProductionCaller()
        {
            var patterns = new (string Name, string Pattern)[] {
                ("CreateFinePrecise", @"\bCreateFinePrecise\s*\("),
                ("BindFineNative", @"\bBindFineNative\s*\("),
                ("OpenFineBootstrap", @"\bOpenFineBootstrap\s*\("),
                ("PublishFineBootstrapCreation", @"\bPublishFineBootstrapCreation\s*\("),
                ("FineNativeBootstrap.Initial", @"\bFineNativeBootstrap\.Initial\s*\("),
                ("new NativeCutLease", @"\bnew\s+NativeCutLease\s*\("),
                ("NativeFineContinuation assignment", @"\bNativeFineContinuation\s*=(?!=)"),
                ("NativeFineContinuation", @"\bNativeFineContinuation\b"),
                // Every way to start the running dungeon, or to write a native save without it (owner decision 2026-12-22).
                ("BeginLive", @"\bBeginLive\b"),
                ("FineLiveDungeon", @"\bFineLiveDungeon\b"),
                ("RunningDungeon", @"\bRunningDungeon\b"),
                ("Run", @"\.Run\s*\(\s*\)"),
                ("BuildSave", @"\bBuildSave\s*\("),
                ("SavedDungeon", @"\bSavedDungeon\b"),
                ("TimedSaveWriter", @"\bTimedSaveWriter\b"),
                ("CommitFineAction", @"\bCommitFineAction\s*\("),
                ("CreateFine", @"\bCreateFine\s*\("),
                ("TimedSaveSettingsLoader", @"\bTimedSaveSettingsLoader\b"),
                ("AdoptFineForeground", @"\bAdoptFineForeground\s*\("),
                // The preview entry, and the editor that acts through the running dungeon (owner decision 2026-12-23).
                ("NativePlay.Open", @"\bNativePlay\.Open\s*\("),
                ("FineRoomEditor", @"\bnew\s+FineRoomEditor\s*\("),
                ("BeginNativePlay", @"\bBeginNativePlay\s*\("),
                // Deleting a native save, or finishing an interrupted deletion (owner decision 2026-12-22, finding F16).
                ("DeleteFineFolderSet", @"\bDeleteFineFolderSet\b"),
                ("ResumeFineFolderSetDeletion", @"\bResumeFineFolderSetDeletion\b"),
                ("FineGeometryIntroduction", @"\bFineGeometryIntroduction\b"),
                ("RestoreRoot", @"\bRestoreRoot\b"),
                ("CaptureConfirmedRoot", @"\bCaptureConfirmedRoot\b"),
                ("CaptureOccupiedRoot", @"\bCaptureOccupiedRoot\b"),
                ("RestoreOccupiedRoot", @"\bRestoreOccupiedRoot\b"),
                // Native retention (2026-12-16) carried follow-up 1: the controlled foreground opener.
                ("OpenDetachedFineForeground", @"\bOpenDetachedFineForeground\b"),
                ("FineDetachedForeground.Open", @"\bFineDetachedForeground\.Open\s*\("),
            };
                        var expected = new SortedDictionary<string, int>(StringComparer.Ordinal) {
                ["CreateFinePrecise|Assets/_Project/Scripts/Gameplay/DungeonSpatial/NativeCanonicalSaveCreator.cs"] = 1,
                ["CreateFinePrecise|Assets/_Project/Scripts/Gameplay/DungeonSpatial/NativePlay.cs"] = 1,
                ["BindFineNative|Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCompleteSaveContract.cs"] = 1,
                ["BindFineNative|Assets/_Project/Scripts/Gameplay/DungeonSpatial/NativeCanonicalSaveCreator.cs"] = 1,
                ["BindFineNative|Assets/_Project/Scripts/Gameplay/DungeonSpatial/NativePlay.cs"] = 1,
                ["OpenFineBootstrap|Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCanonicalWriteAuthority.cs"] = 2,
                ["OpenFineBootstrap|Assets/_Project/Scripts/Gameplay/DungeonSpatial/NativePlay.cs"] = 2,
                ["PublishFineBootstrapCreation|Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCanonicalWriteAuthority.cs"] = 1,
                ["PublishFineBootstrapCreation|Assets/_Project/Scripts/Gameplay/DungeonSpatial/NativeCanonicalSaveCreator.cs"] = 1,
                ["FineNativeBootstrap.Initial|Assets/_Project/Scripts/Gameplay/DungeonSpatial/NativeCanonicalSaveCreator.cs"] = 1,
                ["new NativeCutLease|Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCanonicalWriteAuthority.cs"] = 1,
                ["NativeFineContinuation assignment|Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCanonicalWriteAuthority.cs"] = 1,
                ["NativeFineContinuation|Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCanonicalSaveSession.cs"] = 1,
                ["NativeFineContinuation|Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCanonicalWriteAuthority.cs"] = 3,
                ["NativeFineContinuation|Assets/_Project/Scripts/Gameplay/DungeonSpatial/NativePlay.cs"] = 2,
                ["BeginLive|Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCanonicalWriteAuthority.cs"] = 1,
                ["BeginLive|Assets/_Project/Scripts/Gameplay/DungeonSpatial/NativePlay.cs"] = 1,
                ["FineLiveDungeon|Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCanonicalWriteAuthority.cs"] = 3,
                ["FineLiveDungeon|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineLiveDungeon.cs"] = 2,
                ["FineLiveDungeon|Assets/_Project/Scripts/Core/GameRoot.Foreground.cs"] = 2,
                ["FineLiveDungeon|Assets/_Project/Scripts/Core/GameRoot.Native.cs"] = 8, // The message about a slow save since step 11b, and two buttons of previews.
                ["FineLiveDungeon|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineRoomEditor.cs"] = 6,
                ["FineLiveDungeon|Assets/_Project/Scripts/Gameplay/DungeonSpatial/NativePlay.cs"] = 7, // Two readers of the picture since step 9.
                ["FineLiveDungeon|Assets/_Project/Scripts/UI/ProductionDungeonNative.cs"] = 13,
                ["FineLiveDungeon|Assets/_Project/Scripts/UI/ProductionDungeonNativeBuilding.cs"] = 1, // Building rooms, approved as step 9.
                ["FineLiveDungeon|Assets/_Project/Scripts/UI/ProductionDungeonNativeFloors.cs"] = 2,
                ["FineLiveDungeon|Assets/_Project/Scripts/UI/ProductionDungeonResearch.cs"] = 2,
                ["FineLiveDungeon|Assets/_Project/Scripts/Core/NativePreviewSpeedCheck.cs"] = 6,
                ["FineLiveDungeon|Assets/_Project/Scripts/Core/NativePreviewCrashCheck.cs"] = 4,
                ["RunningDungeon|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineLiveDungeon.cs"] = 7,
                ["RunningDungeon|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineNativeBootstrap.Timed.cs"] = 7,
                // One of them checks an older copy before it is offered, and throws its dungeon away (step 6).
                ["Run|Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCanonicalWriteAuthority.cs"] = 5,
                ["BuildSave|Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCanonicalWriteAuthority.cs"] = 3,
                ["BuildSave|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineLiveDungeon.cs"] = 2,
                ["BuildSave|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineNativeBootstrap.Timed.cs"] = 1,
                ["SavedDungeon|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineLiveDungeon.cs"] = 1,
                ["SavedDungeon|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineNativeBootstrap.Timed.cs"] = 4,
                ["SavedDungeon|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineTimedSaveWriter.cs"] = 3,
                ["SavedDungeon|Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCanonicalWriteAuthority.cs"] = 1,
                ["TimedSaveWriter|Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCanonicalWriteAuthority.cs"] = 1,
                ["TimedSaveWriter|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineLiveDungeon.cs"] = 2,
                ["TimedSaveWriter|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineTimedSaveWriter.cs"] = 2,
                ["CommitFineAction|Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCanonicalWriteAuthority.cs"] = 1,
                ["CreateFine|Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCanonicalWriteAuthority.cs"] = 1,
                ["CreateFine|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineAcceptedInputReceipt.cs"] = 1,
                ["TimedSaveSettingsLoader|Assets/_Project/Scripts/Gameplay/DungeonSpatial/TimedSaveSettings.cs"] = 1,
                ["TimedSaveSettingsLoader|Assets/_Project/Scripts/Core/GameRoot.Native.cs"] = 1,
                ["AdoptFineForeground|Assets/_Project/Scripts/Services/TimeService.Foreground.cs"] = 1,
                ["NativePlay.Open|Assets/_Project/Scripts/Core/GameRoot.Native.cs"] = 1,
                ["FineRoomEditor|Assets/_Project/Scripts/Gameplay/DungeonSpatial/NativePlay.cs"] = 1,
                ["BeginNativePlay|Assets/_Project/Scripts/Core/GameRoot.cs"] = 1,
                ["BeginNativePlay|Assets/_Project/Scripts/Services/SaveService.Foreground.cs"] = 1,
                ["DeleteFineFolderSet|Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCanonicalWriteAuthority.cs"] = 3,
                ["DeleteFineFolderSet|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineAcceptedInputReceipt.cs"] = 1,
                // Makes room for a new dungeon after a whole save of other rules was copied, only after a question (review 3, K6).
                ["DeleteFineFolderSet|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineSaveCopies.cs"] = 1,
                // The player's reset, only in native play and only after a question (step 6).
                ["DeleteFineFolderSet|Assets/_Project/Scripts/Gameplay/DungeonSpatial/NativePlay.cs"] = 1,
                ["ResumeFineFolderSetDeletion|Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCanonicalWriteAuthority.cs"] = 1,
                ["ResumeFineFolderSetDeletion|Assets/_Project/Scripts/Gameplay/DungeonSpatial/NativePlay.cs"] = 1,
                ["FineGeometryIntroduction|Assets/_Project/Scripts/Gameplay/DungeonSpatial/CanonicalSaveSchemaVersions.cs"] = 4, // The fourth only tells which format holds the monster classes.
                ["FineGeometryIntroduction|Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCanonicalWriteAuthority.cs"] = 1,
                ["FineGeometryIntroduction|Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCompleteSaveContract.cs"] = 4,
                ["FineGeometryIntroduction|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineNativeBootstrap.cs"] = 2,
                ["FineGeometryIntroduction|Assets/_Project/Scripts/Gameplay/DungeonSpatial/NativeCanonicalSaveCreator.cs"] = 1,
                ["FineGeometryIntroduction|Assets/_Project/Scripts/Gameplay/MvpDungeonPlacements/CanonicalMvpRouteProjection.cs"] = 1,
                ["RestoreRoot|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineDetachedForeground.OccupiedRoot.cs"] = 3,
                ["RestoreRoot|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineMotion.cs"] = 1,
                ["RestoreRoot|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineNativeBootstrap.cs"] = 1,
                ["RestoreRoot|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineNativeRoomContent.cs"] = 1,
                ["RestoreRoot|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineTrapContacts.cs"] = 1,
                ["RestoreRoot|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineWithdrawal.cs"] = 1,
                ["RestoreRoot|Assets/_Project/Scripts/Gameplay/RunSimulation/FineActualCombat.cs"] = 1,
                ["CaptureConfirmedRoot|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineDetachedForeground.OccupiedRoot.cs"] = 2,
                ["CaptureConfirmedRoot|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineWithdrawal.cs"] = 2,
                ["CaptureConfirmedRoot|Assets/_Project/Scripts/Gameplay/RunSimulation/FineActualCombat.cs"] = 2,
                ["CaptureOccupiedRoot|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineDetachedForeground.OccupiedRoot.cs"] = 2,
                ["CaptureOccupiedRoot|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineNativeBootstrap.cs"] = 1,
                ["RestoreOccupiedRoot|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineDetachedForeground.OccupiedRoot.cs"] = 1,
                ["RestoreOccupiedRoot|Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineNativeBootstrap.cs"] = 1,
                ["OpenDetachedFineForeground|Assets/_Project/Scripts/Services/SaveService.Foreground.cs"] = 1,
                ["FineDetachedForeground.Open|Assets/_Project/Scripts/Services/SaveService.Foreground.cs"] = 1,
            };
            var actual = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (string root in new[] { "Assets/_Project/Scripts", "Assets/_Project/Editor" })
                foreach (string file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
                {
                    string path = file.Replace('\\', '/');
                    if (path.Contains("/Tests/")) continue;
                    string text = File.ReadAllText(file);
                    foreach (var (name, pattern) in patterns)
                    {
                        int count = Regex.Matches(text, pattern).Count;
                        if (count > 0) actual[name + "|" + path] = count;
                    }
                }
            CollectionAssert.AreEqual(expected.Select(e => e.Key + "=" + e.Value).ToArray(),
                actual.Select(e => e.Key + "=" + e.Value).ToArray(),
                "A production native-successor reference changed; inactive delivery requires review.");
            // The only lease is constructed inside the verified opener, and only the creator binds a fine context.
            string authority = File.ReadAllText("Assets/_Project/Scripts/Gameplay/DungeonSpatial/DetachedCanonicalWriteAuthority.cs");
            Assert.That(authority, Does.Contain("internal static NativeCanonicalSaveResult OpenFineBootstrap("));
            Assert.That(File.ReadAllText("Assets/_Project/Scripts/Gameplay/DungeonSpatial/NativeCanonicalSaveCreator.cs"),
                Does.Contain("internal static NativeCanonicalSaveResult CreateFinePrecise("));
            Assert.That(File.ReadAllText("Assets/_Project/Scripts/Services/SaveService.cs"),
                Does.Not.Match(@"\bCreateFinePrecise\b|\bOpenFineBootstrap\b|\bBindFineNative\b"));
        }

        // Step 13 of activation PR 2, the switch-over: the game only starts the native dungeon, with a new save file, and the save
        // of the system before it is never opened (owner decision D3).
        [Test]
        public void TheGameOnlyStartsTheNativeDungeonWithANewSave()
        {
            string folder = Path.Combine(Path.GetTempPath(), "native-start-names");
            var configured = JsonUtility.FromJson<BuildConfig>(File.ReadAllText("Assets/_Project/Data/Bootstrap/build_config.json")).save;
            Assert.That(configured.fileName, Is.EqualTo(NativePlay.NormalSaveFile), "The old save keeps its name.");
            Assert.That(configured.nativeFileName, Is.EqualTo("dungeon_save.json"));
            Assert.That(configured.endAfterSavedSeconds, Is.InRange(1, 60));
            // No side file of one save can be taken for one of the other.
            foreach (var (one, other) in new[] { (configured.fileName, configured.nativeFileName), (configured.nativeFileName, configured.fileName) })
                Assert.That(one.StartsWith(Path.GetFileNameWithoutExtension(other), StringComparison.OrdinalIgnoreCase), Is.False);

            // The old save is refused for every program. The Editor, and so every test, is refused in the player's folder.
            Assert.That(NativePlay.IsAllowed("Dungeon Lord Preview", Path.Combine(folder, configured.nativeFileName)), Is.True);
            foreach (string product in new[] { "Dungeon Lord", "dungeon lord", " Dungeon Lord ", "", null })
                Assert.That(NativePlay.IsAllowed(product, Path.Combine(folder, configured.nativeFileName)), Is.False, product);
            foreach (string file in new[] { "save_primary.json", "SAVE_PRIMARY.JSON", "save_primary", "", "dungeon_save.txt" })
                Assert.That(NativePlay.IsAllowed("Dungeon Lord Preview", Path.Combine(folder, file)), Is.False, file);
            // Play in the Editor has its own name and its own folder. An automatic run never gets it.
            string player = Path.Combine(folder, NativePlay.NormalProduct), editor = Path.Combine(folder, NativePlay.EditorProduct);
            Assert.That(NativePlay.PlaceInEditor(NativePlay.NormalProduct, player, false), Is.EqualTo((NativePlay.EditorProduct, editor)));
            Assert.That(NativePlay.IsAllowed(NativePlay.EditorProduct, Path.Combine(editor, configured.nativeFileName)), Is.True);
            Assert.That(NativePlay.PlaceInEditor(NativePlay.NormalProduct, player, true), Is.EqualTo((NativePlay.NormalProduct, player)));
            Assert.That(NativePlay.PlaceInEditor("Dungeon Lord Preview", player, false), Is.EqualTo(("Dungeon Lord Preview", player)));
            // Isolated test runs replace the product name with their own, which always starts with this.
            StringAssert.IsMatch("(?m)^  productName: " + NativePlay.NormalProduct + "( B3B2 Smoke .+)?\r?$",
                File.ReadAllText("ProjectSettings/ProjectSettings.asset"));
            var preview = NativePreviewSettings.Load(AssetDatabase.LoadAssetAtPath<TextAsset>(NativePreviewSettings.ProductionPath));
            Assert.That(preview, Is.Not.Null);
            foreach (string file in new[] { preview.SaveFileName, preview.SpeedCheck.SaveFileName, preview.CrashCheck.SaveFileName, preview.PictureCheck.SaveFileName })
                Assert.That(NativePlay.IsAllowed(preview.ProductName, Path.Combine(folder, file)), Is.True, file);

            const string symbol = "DUNGEON_LORD_NATIVE_PREVIEW", developer = "UNITY_EDITOR || DEVELOPMENT_BUILD";
            Assert.That(File.ReadAllText("ProjectSettings/ProjectSettings.asset"), Does.Not.Contain(symbol));
            string entry = File.ReadAllText("Assets/_Project/Scripts/Gameplay/DungeonSpatial/NativePlay.cs").Replace("\r\n", "\n");
            string start = File.ReadAllText("Assets/_Project/Scripts/Core/GameRoot.Native.cs").Replace("\r\n", "\n");
            string root = File.ReadAllText("Assets/_Project/Scripts/Core/GameRoot.cs").Replace("\r\n", "\n");

            // Nothing in the game opens the old save, in any build.
            foreach (string gone in new[] { "SaveService.LoadOrCreate(", "StartOldPlay(", "StartsNative", "B3B2 Smoke\")" })
                Assert.That(root + start, Does.Not.Contain(gone));
            Assert.That(Directory.GetFiles("Assets/_Project/Scripts", "*.cs", SearchOption.AllDirectories)
                .Count(path => Regex.IsMatch(File.ReadAllText(path), @"\bSaveService\.LoadOrCreate\s*\(")), Is.Zero);

            // The test unlock (owner decision 2026-12-23): also not in a development build of the game, which is what the build menu makes.
            const string testBuilds = "UNITY_EDITOR || " + symbol;
            Assert.That(LinesOnlyIn(entry, testBuilds, "UnlockedResearch") + LinesOnlyIn(start, testBuilds, "UnlockedResearch"), Is.GreaterThan(0));
            foreach (string file in Directory.GetFiles("Assets/_Project/Scripts", "*.cs", SearchOption.AllDirectories).Where(path => File.ReadAllText(path).Contains("UnlockedResearch")))
                Assert.That(Path.GetFileName(file), Is.EqualTo("NativePlay.cs").Or.EqualTo("GameRoot.Native.cs").Or.EqualTo("NativePreviewSettings.cs"));
            // The same for the button that refills the mana (owner decision 2026-12-28).
            foreach (string file in Directory.GetFiles("Assets/_Project/Scripts", "*.cs", SearchOption.AllDirectories).Where(path => !path.EndsWith("NativePreviewSettings.cs")))
                LinesOnlyIn(File.ReadAllText(file).Replace("\r\n", "\n"), testBuilds, "RefillPreviewMana", "AddPreviewTools", "RefillMana", "ui.native.preview.",
                    "FigureScales", "TryFigureScale", "previewScale", "CheckPictures", "PreviewReports", "KnownReports");
            Assert.That(LinesOnlyIn(start, testBuilds, "RefillMana"), Is.GreaterThan(0));
            Assert.That(preview.RefillMana, Is.EqualTo(1000));
            Assert.That(preview.FigureScales, Is.EqualTo(new[] { 1, 1.1f, 1.2f }));
            // The classes, the Zombie that two of them need, all levels and all recovery research are there to be compared without waiting (owner decision 2026-12-29).
            CollectionAssert.AreEqual(new[] { FloorConstructionResearchAuthority.ResearchId, BasicBranchingResearchAuthority.ResearchId },
                preview.UnlockedResearch.Where(id => !id.StartsWith("research.project.")));
            var catalog = JsonUtility.FromJson<UnlockCatalog>(File.ReadAllText("Assets/_Project/Resources/research_projects.json"));
            CollectionAssert.AreEquivalent(catalog.projects.Where(project => project.unlocksOptionId.Length > 0 || project.monsterLevelLimit > 0 ||
                    project.healsFully || project.healingDiscountPercent > 0 || project.trapRepairDiscountPercent > 0).Select(project => project.projectId),
                preview.UnlockedResearch.Where(id => id.StartsWith("research.project.")));
            CollectionAssert.AreEquivalent(new[] { "Assets/_Project/Editor/NativePreviewBuild.cs", "Assets/_Project/Scripts/Core/GameRoot.Native.cs",
                    "Assets/_Project/Scripts/Core/NativePreviewSpeedCheck.cs", "Assets/_Project/Scripts/Core/NativePreviewCrashCheck.cs",
                    "Assets/_Project/Scripts/Core/NativePreviewPictureCheck.cs", "Assets/_Project/Scripts/UI/DungeonPictureCheck.cs",
                    "Assets/_Project/Scripts/UI/DungeonFloorWorldFigures.cs", "Assets/_Project/Scripts/UI/ProductionDungeonController.cs",
                    "Assets/_Project/Scripts/Gameplay/DungeonSpatial/NativePlay.cs", "Assets/_Project/Scripts/UI/ProductionDungeonNative.cs",
                    "Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineDetachedForeground.Reports.cs",
                    "Assets/_Project/Scripts/Gameplay/DungeonSpatial/FineNativeBootstrap.Timed.cs" },
                new[] { "Assets/_Project/Scripts", "Assets/_Project/Editor" }
                    .SelectMany(place => Directory.GetFiles(place, "*.*", SearchOption.AllDirectories))
                    .Where(path => path.EndsWith(".cs") || path.EndsWith(".asmdef") || path.EndsWith(".rsp"))
                    .Select(path => path.Replace('\\', '/')).Where(path => !path.Contains("/Tests/"))
                    .Where(path => File.ReadAllText(path).Contains(symbol)));
        }

        [System.Serializable] private sealed class UnlockCatalog { public UnlockProject[] projects; }
        [System.Serializable] private sealed class UnlockProject { public string projectId, unlocksOptionId; public int monsterLevelLimit; public bool healsFully; public int healingDiscountPercent, trapRepairDiscountPercent; }

        // Counts the lines with one of these words and makes sure that each of them is only compiled under this condition.
        private static int LinesOnlyIn(string source, string condition, params string[] words)
        {
            var open = new Stack<bool>();
            int found = 0;
            foreach (string line in source.Split('\n'))
            {
                string directive = line.Trim();
                if (directive.StartsWith("#if", StringComparison.Ordinal)) open.Push(directive == "#if " + condition);
                else if (directive.StartsWith("#el", StringComparison.Ordinal)) { open.Pop(); open.Push(false); }
                else if (directive.StartsWith("#endif", StringComparison.Ordinal)) open.Pop();
                if (!words.Any(line.Contains)) continue;
                Assert.That(open.Contains(true), Is.True, line);
                found++;
            }
            return found;
        }

        // The old writer and the old clock stay in the code for the tests of shared rules. This shows that every place where they
        // can begin is known, so that a new one is noticed. NativeSwitchSceneTests shows that the known ones stay closed in play.
        [Test]
        public void EveryPlaceWhereTheOldWriterOrClockBeginsIsKnown()
        {
            var files = Directory.GetFiles("Assets/_Project/Scripts", "*.cs", SearchOption.AllDirectories)
                .Where(path => !path.Replace('\\', '/').Contains("/BuildTools/")).ToDictionary(path => path.Replace('\\', '/'), path => File.ReadAllText(path).Replace("\r\n", "\n"));
            string Places(string pattern) => string.Join(", ", files.Select(file => (Path.GetFileName(file.Key), Regex.Matches(file.Value, pattern).Count))
                .Where(item => item.Count > 0).OrderBy(item => item.Item1, StringComparer.Ordinal).Select(item => item.Item1 + " " + item.Count));
            Assert.That(Places(@"\bnew TimeService\s*\("), Is.Empty, "The game never makes the old clock.");
            StringAssert.Contains("private set => _timeService = value == null || !IsNativePlay ? value : throw", files.Single(file => file.Key.EndsWith("/GameRoot.cs", StringComparison.Ordinal)).Value);
            Assert.That(Places(@"\b_timeService = "), Is.EqualTo("GameRoot.cs 1"), "The clock is only set through this lock.");
            Assert.That(Places(@"(?<!\.)\bnew DetachedCanonicalWriteAuthority\s*\((?!\s*\))"), Does.Contain("SaveService.cs 1"));
            string service = files.Single(file => file.Key.EndsWith("/SaveService.cs", StringComparison.Ordinal)).Value;
            foreach (string method in new[] { "CreateWriteAuthority()", "ReplaceFile(string tempPath, string finalPath)", "MaintainBackups()", "ArchiveCorruptSave()" })
                StringAssert.Contains(method + "\n        {\n            RefuseInNativePlay();\n", service);
            // The service writes files itself only in these methods. The way into each of them is closed first of all.
            foreach (string method in new[] { "public SaveData LoadOrCreate(", "public bool DeleteSave(" })
            {
                string body = service.Substring(service.IndexOf(method, StringComparison.Ordinal), 500);
                Assert.That(body.IndexOf("if (NativePlay)", StringComparison.Ordinal), Is.InRange(1, 330), method);
            }
            StringAssert.Contains("public bool Save(SaveData data, SaveReason reason)\n        {\n            if (!PrepareForegroundAction(ref data)) return false;", service);
            // Every file that is written without the shared file system, which only the native store and the authority above use.
            Assert.That(Places(@"\bFile\.(Write|Delete|Move|Copy|Replace|Create|Append|Open)\w*\s*\(|\bnew (FileStream|StreamWriter|FileInfo)\b"), Is.EqualTo(
                "DetachedSpatialMigrationTransaction.cs 4, FileDungeonDraftStore.cs 1, NativePreviewCrashCheck.cs 1, NativePreviewPictureCheck.cs 2, NativePreviewSpeedCheck.cs 1, SaveService.cs 9, WindowsSpatialMigrationFileSystem.cs 2"));
        }

        [Test]
        public void ProductionPublicationHasOnlyApprovedCanonicalRuntimeConsumers()
        {
            const string compositionPath = "Assets/_Project/Scripts/Core/GameRoot.cs";
            const string recoveryCompositionPath = "Assets/_Project/Scripts/Core/GameRoot.Recovery.cs";
            const string nativeCompositionPath = "Assets/_Project/Scripts/Core/GameRoot.Native.cs";
            const string overlayPath = "Assets/_Project/Scripts/UI/BootstrapOverlay.cs";
            const string productionUiPath = "Assets/_Project/Scripts/UI/ProductionDungeonController.cs";
            const string constructionUiPath = "Assets/_Project/Scripts/UI/ProductionDungeonConstruction.cs";
            const string routesUiPath = "Assets/_Project/Scripts/UI/ProductionDungeonRouteAuthoring.cs";
            const string renovationUiPath = "Assets/_Project/Scripts/UI/ProductionDungeonRenovation.cs";
            const string replayUiPath = "Assets/_Project/Scripts/UI/ProductionDungeonReplay.cs";
            string[] consumers = Directory.GetFiles("Assets/_Project/Scripts", "*.cs", SearchOption.AllDirectories)
                .Where(path => Regex.IsMatch(File.ReadAllText(path), @"\.ProductionSpatialContent\b"))
                .Select(path => path.Replace('\\', '/'))
                .ToArray();
            // Construction, route authoring and replay are partials of the production controller,
            // not another runtime publisher or composition root.
            Assert.That(File.ReadAllText(recoveryCompositionPath), Does.Contain("partial class GameRoot"));
            CollectionAssert.AreEquivalent(new[] { compositionPath, recoveryCompositionPath, nativeCompositionPath, overlayPath, productionUiPath, constructionUiPath, routesUiPath, renovationUiPath, replayUiPath }, consumers);
            foreach (string path in new[] { productionUiPath, constructionUiPath, routesUiPath, renovationUiPath, replayUiPath })
            {
                string productionUi = File.ReadAllText(path);
                Assert.That(productionUi, Does.Contain("sealed partial class ProductionDungeonController"));
                Assert.That(productionUi, Does.Not.Contain("LoadProductionSpatialContent("));
                Assert.That(productionUi, Does.Not.Contain("ConfigureCanonical("));
            }
            Assert.That(File.ReadAllText(nativeCompositionPath), Does.Contain("partial class GameRoot"));
            // A native save has no detailed playback, and the controller answers whether play is native. Any persistence
            // member, write authority or save mutation fails here.
            string replayUi = File.ReadAllText(replayUiPath);
            Assert.That(replayUi, Does.Not.Contain("SaveService"), "Replay cannot invoke gameplay persistence");
            Assert.That(replayUi, Does.Not.Contain("DetachedCanonicalWriteAuthority"), "Replay has no write authority");
            Assert.That(Regex.IsMatch(replayUi, @"\b(?:Commit|Write|Persist|Delete|TrySave|Save)\w*\s*\("), Is.False,
                "Replay cannot call a write path");
            Assert.That(Regex.IsMatch(replayUi, @"\broot\.Save\.[\w.]+\s*(?:=(?!=)|\+=|-=|\+\+|--)"), Is.False,
                "Replay cannot mutate the gameplay save");
            string composition = File.ReadAllText(compositionPath);
            Assert.That(Regex.IsMatch(composition,
                @"Content\.LoadSpatialLayoutCompatibilityProfiles[\s\S]{0,200}Content\.ProductionSpatialContent"),
                Is.True);
            Assert.That(Regex.IsMatch(composition,
                @"SaveService\.ConfigureCanonical[\s\S]{0,200}Content\.ProductionSpatialContent"),
                Is.True);
            Assert.That(Regex.IsMatch(composition,
                @"CanonicalMvpRouteProjection\.InspectWithProductionContent\([\s\S]{0,200}Content\?\.ProductionSpatialContent"),
                Is.True);
            Assert.That(Regex.IsMatch(composition,
                @"ResolveCanonicalMutationTargetRoomId\([\s\S]{0,200}Content\?\.ProductionSpatialContent"),
                Is.True);
        }

        [Test]
        public void FailurePreservesPriorPublicationAndDiagnosticsAreStableOrderedAndMirrored()
        {
            var service = new ContentService();
            Assert.That(Load(service).Success, Is.True);
            ProductionSpatialContentSnapshot before = service.ProductionSpatialContent;
            ProductionSpatialContentLoadingDiagnostic[] sink = null;
            var received = new System.Collections.Generic.List<ProductionSpatialContentLoadingDiagnostic>();
            ProductionSpatialContentLoadResult first = service.LoadProductionSpatialContent(
                null, null, null, null, received.Add);
            ProductionSpatialContentLoadResult repeated = service.LoadProductionSpatialContent(
                null, null, null, null);
            sink = received.ToArray();

            Assert.That(service.ProductionSpatialContent, Is.SameAs(before));
            CollectionAssert.AreEqual(first.Diagnostics.OrderBy(value => (int)value), first.Diagnostics);
            CollectionAssert.AreEqual(first.Diagnostics, repeated.Diagnostics);
            CollectionAssert.AreEqual(first.Diagnostics, sink);
        }

        [Test]
        public void BootstrapSceneContainsOnlyExplicitProductionAssignments()
        {
            string scene = File.ReadAllText("Assets/_Project/Scenes/Bootstrap.unity")
                .Replace("\r\n", "\n").Replace("\r", "\n");
            StringAssert.Contains("productionSpatialManifest: {fileID: 4900000, guid: 65b3b00000000000000000000000000c", scene);
            StringAssert.Contains("productionSpatialCatalog: {fileID: 4900000, guid: 65b3b00000000000000000000000000d", scene);
            StringAssert.Contains("productionSpatialLanguageTables:\n  - {fileID: 4900000, guid: 65b3b00000000000000000000000000e", scene);
            Assert.That(scene.Split(new[] { "productionSpatialLanguageTables:" }, StringSplitOptions.None),
                Has.Length.EqualTo(2));
            StringAssert.Contains("productionSpatialValidationLimits: {fileID: 4900000, guid: 10fce78ef6ec499d93fdfc87c97030d6", scene);
            StringAssert.Contains("architectureResearchNodesJson: {fileID: 4900000, guid: 90fa64b896933b647b6a3b14e3af21f0", scene);
            StringAssert.Contains("architectureResearchTablesJson: {fileID: 4900000, guid: cf675348a1a02f847890956aad63bddb", scene);
            string source = System.IO.File.ReadAllText("Assets/_Project/Scripts/Core/GameRoot.cs");
            string fallback = source.Substring(source.IndexOf("private void EnsureContentAssetsAssigned", StringComparison.Ordinal),
                source.IndexOf("public bool InitializeServicesAndData", StringComparison.Ordinal) -
                source.IndexOf("private void EnsureContentAssetsAssigned", StringComparison.Ordinal));
            StringAssert.DoesNotContain("productionSpatial", fallback);
            string initialization = source.Substring(
                source.IndexOf("public bool InitializeServicesAndData", StringComparison.Ordinal),
                source.IndexOf("internal void AttachSaveServiceForTests", StringComparison.Ordinal) -
                source.IndexOf("public bool InitializeServicesAndData", StringComparison.Ordinal));
            StringAssert.DoesNotContain("diagnostic.ToString", initialization);
            StringAssert.DoesNotContain("Logger?.Warn", initialization);
            StringAssert.DoesNotContain("Application.streamingAssetsPath", initialization);
            StringAssert.DoesNotContain("File.ReadAllText", initialization);
        }

        [Test]
        public void BasicBranchingResearchLoadsFromExplicitProductionTextAssets()
        {
            const string researchRoot =
                "Assets/_Project/Data/Production/Research/Dungeon_Builder_Research_Export_Bundle/architecture/";
            TextAsset nodes = AssetDatabase.LoadAssetAtPath<TextAsset>(researchRoot + "research_nodes.json");
            TextAsset tables = AssetDatabase.LoadAssetAtPath<TextAsset>(researchRoot + "tables.json");

            Assert.That(nodes, Is.Not.Null);
            Assert.That(tables, Is.Not.Null);
            Assert.That(BasicBranchingResearchAuthority.TryParse(nodes, tables,
                out BasicBranchingResearchSnapshot snapshot), Is.True);
            Assert.That(snapshot, Is.Not.Null);
            Assert.That(snapshot.AllowanceContribution, Is.EqualTo(1));
            Assert.That(BasicBranchingResearchAuthority.TryParse(null, tables, out _), Is.False);
            Assert.That(BasicBranchingResearchAuthority.TryParse(nodes, null, out _), Is.False);
        }

        private ProductionSpatialContentLoadResult Load(ContentService service) =>
            service.LoadProductionSpatialContent(manifest, catalog, new[] { english }, limits);

        private ProductionSpatialContentLoadResult LoadWith(TextAsset suppliedManifest,
            TextAsset suppliedCatalog, TextAsset[] languages) =>
            new ContentService().LoadProductionSpatialContent(
                suppliedManifest, suppliedCatalog, languages, limits);

        private ProductionSpatialContentLoadResult LoadWithLimits(TextAsset[] languages,
            TextAsset suppliedLimits) => new ContentService().LoadProductionSpatialContent(
                manifest, catalog, languages, suppliedLimits);

        private void AssertWorkloadFailure(TextAsset[] languages, TextAsset suppliedLimits)
        {
            ProductionSpatialContentLoadResult result = LoadWithLimits(languages, suppliedLimits);
            CollectionAssert.AreEqual(new[] { ProductionSpatialContentLoadingDiagnostic.WorkloadExceeded },
                result.Diagnostics);
            Assert.That(result.Value, Is.Null);
        }

        private void AssertEveryPermutationMatches(TextAsset[] source, TextAsset suppliedLimits)
        {
            byte[][] before = source.Select(asset => (byte[])asset.bytes.Clone()).ToArray();
            ProductionSpatialContentLoadingDiagnostic[] expected = null;
            int executions = 0;
            foreach (TextAsset[] permutation in Permutations(source))
            {
                ProductionSpatialContentLoadResult result = LoadWithLimits(permutation, suppliedLimits);
                Assert.That(result.Success, Is.False);
                Assert.That(result.Value, Is.Null);
                if (expected == null) expected = result.Diagnostics;
                else CollectionAssert.AreEqual(expected, result.Diagnostics);
                executions++;
            }

            Assert.That(executions, Is.GreaterThan(1));
            CollectionAssert.AreEqual(expected,
                LoadWithLimits((TextAsset[])source.Clone(), suppliedLimits).Diagnostics);
            for (int index = 0; index < source.Length; index++)
                CollectionAssert.AreEqual(before[index], source[index].bytes);
        }

        private static IEnumerable<TextAsset[]> Permutations(TextAsset[] source)
        {
            var working = (TextAsset[])source.Clone();
            foreach (TextAsset[] permutation in Permutations(working, 0)) yield return permutation;
        }

        private static IEnumerable<TextAsset[]> Permutations(TextAsset[] working, int index)
        {
            if (index == working.Length)
            {
                yield return (TextAsset[])working.Clone();
                yield break;
            }

            for (int swapIndex = index; swapIndex < working.Length; swapIndex++)
            {
                TextAsset temporary = working[index];
                working[index] = working[swapIndex];
                working[swapIndex] = temporary;
                foreach (TextAsset[] permutation in Permutations(working, index + 1))
                    yield return permutation;
                temporary = working[index];
                working[index] = working[swapIndex];
                working[swapIndex] = temporary;
            }
        }

        private int FindMinimumStringLimit(TextAsset[] languages, int nested)
        {
            int low = 1;
            int high = 32768;
            while (low < high)
            {
                int middle = low + ((high - low) / 2);
                if (LoadWithLimits(languages, Limits(nested, middle)).Success) high = middle;
                else low = middle + 1;
            }
            Assert.That(LoadWithLimits(languages, Limits(nested, low)).Success, Is.True);
            return low;
        }

        private static TextAsset Limits(int nested, int characters, int issues = 256) => new TextAsset(
            "{\n" +
            "  \"MaximumTopLevelRecords\": 128,\n" +
            "  \"MaximumNestedRecords\": " + nested + ",\n" +
            "  \"MaximumMaterializedTiles\": 4096,\n" +
            "  \"MaximumIssues\": " + issues + ",\n" +
            "  \"MaximumStringCharacters\": " + characters + "\n" +
            "}");

        private static string Canonical(ProductionSpatialContentSnapshot snapshot) =>
            Convert.ToBase64String(ProductionSpatialGeneratedSetParser.SerializeCanonical(snapshot.Manifest)) + "|" +
            Convert.ToBase64String(ProductionSpatialGeneratedSetParser.SerializeCanonical(snapshot.Catalog)) + "|" +
            string.Join("|", snapshot.Languages.Select(table => Convert.ToBase64String(
                ProductionSpatialGeneratedSetParser.SerializeCanonical(table))));

        private TextAsset Language(string identity, Action<StringTable> mutate)
        {
            StringTable table = JsonUtility.FromJson<StringTable>(english.text);
            table.language = identity;
            foreach (StringEntry entry in table.entries) entry.text = "test:" + entry.key;
            mutate?.Invoke(table);
            return new TextAsset(System.Text.Encoding.UTF8.GetString(
                ProductionSpatialGeneratedSetParser.SerializeCanonical(table)));
        }

        private static TextAsset RepeatedMissingRequiredFieldLanguage() => new TextAsset(
            "{\n" +
            "  \"schema\": \"string_table\",\n" +
            "  \"schemaVersion\": 1,\n" +
            "  \"language\": \"test-repeated-diagnostics\",\n" +
            "  \"entries\": [\n" +
            "    {},\n" +
            "    {}\n" +
            "  ]\n" +
            "}\n");

        private TextAsset NoncanonicalLanguage(string identity)
        {
            StringTable table = JsonUtility.FromJson<StringTable>(english.text);
            table.language = identity;
            foreach (StringEntry entry in table.entries) entry.text = "test:" + entry.key;
            return new TextAsset(JsonUtility.ToJson(table, false) + "\n");
        }

        private void AssertFailure(TextAsset[] languages,
            ProductionSpatialContentLoadingDiagnostic diagnostic)
        {
            ProductionSpatialContentLoadResult result = new ContentService().LoadProductionSpatialContent(
                manifest, catalog, languages, limits);
            Assert.That(result.Success, Is.False);
            CollectionAssert.Contains(result.Diagnostics, diagnostic);
        }

        private void AssertStandaloneLanguageValid(TextAsset asset)
        {
            ProductionSpatialContentWorkloadLimitParseResult parsedLimits =
                ProductionSpatialContentWorkloadLimitParser.Parse(limits);
            Assert.That(parsedLimits.Success, Is.True);
            ProductionSpatialLanguageResult parsed =
                ProductionSpatialGeneratedSetParser.ParseAndValidateLanguage(
                    asset.bytes, parsedLimits.Limits);
            Assert.That(parsed.Success, Is.True);
            Assert.That(parsed.Value, Is.Not.Null);
            Assert.That(parsed.Diagnostics, Is.Empty);
        }

        [Test]
        public void ProductionRunConfigurationHasWhitespaceIndependentCanonicalPinBytes()
        {
            TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/_Project/Data/Bootstrap/run_simulation_config.json");
            Assert.That(asset, Is.Not.Null);
            Assert.That(BootstrapConfigValidationService.TryParseRunSimulationConfig(asset.text,
                out RunSimulationConfig parsed), Is.True);
            byte[] canonical = LegacyGameplayConfigurationContract.SerializeCanonical(parsed);
            Assert.That(LegacyGameplayConfigurationContract.Parse(canonical), Is.Not.Null);
            string reformatted = JsonUtility.ToJson(parsed, true);
            Assert.That(BootstrapConfigValidationService.TryParseRunSimulationConfig(reformatted,
                out RunSimulationConfig alternate), Is.True);
            byte[] alternateCanonical = LegacyGameplayConfigurationContract.SerializeCanonical(alternate);
            Assert.That(alternateCanonical, Is.EqualTo(canonical));
            Assert.That(SpatialContractSha256.Compute(alternateCanonical),
                Is.EqualTo(SpatialContractSha256.Compute(canonical)));
        }

        [Test]
        public void BootTransitionsHomeOnlyAfterSuccessfulInitialization()
        {
            string source = File.ReadAllText(
                "Assets/_Project/Scripts/States/BootState.cs");
            Assert.That(source, Does.Contain("if (_root.InitializeServicesAndData())"));
            Assert.That(source.IndexOf("if (_root.InitializeServicesAndData())",
                StringComparison.Ordinal), Is.LessThan(source.IndexOf("_root.GoHomeStub();",
                    StringComparison.Ordinal)));
        }

        [Test]
        public void LiveSaveAuthorityChecksRecoveryEvidenceBeforeNativeCreation()
        {
            string source = File.ReadAllText(
                "Assets/_Project/Scripts/Services/SaveService.cs");
            int evidence = source.IndexOf("HasOwnedRecoveryEvidence()", StringComparison.Ordinal);
            int creation = source.IndexOf("NativeCanonicalSaveCreator.Create", StringComparison.Ordinal);
            Assert.That(evidence, Is.GreaterThanOrEqualTo(0));
            Assert.That(evidence, Is.LessThan(creation));
        }

        private static TextAsset Asset(string name)
        {
            TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(Root + name);
            Assert.That(asset, Is.Not.Null, name);
            return asset;
        }

        private static TextAsset Asset(object value) => new TextAsset(
            System.Text.Encoding.UTF8.GetString(
                ProductionSpatialGeneratedSetParser.SerializeCanonical(value)));

        private static string Join(ProductionSpatialContentLoadResult result) =>
            string.Join(",", result.Diagnostics.Select(value => value.ToString()));
    }
}
#endif
