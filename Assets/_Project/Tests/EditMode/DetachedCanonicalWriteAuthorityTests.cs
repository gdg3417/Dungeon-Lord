#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Text;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public class DetachedCanonicalWriteAuthorityTests
    {
        internal sealed class Fixture
        {
            internal ProductionSpatialContentSnapshot Production;
            internal SpatialLayoutCompatibilitySnapshot Compatibility;
            internal RunSimulationConfig Configuration;
            internal SaveSpatialMigrationLimitsProfile Profile;
            internal DetachedCurrentTargetValidationContext Context;
            internal DetachedCanonicalSaveSession Session;
            internal DetachedCanonicalSpatialSaveState State;
            internal StructuralContentRemovalPolicySnapshot RemovalPolicy;
            internal DungeonBuilder.M0.Economy.StructuralEconomySnapshot Economy;
            internal DungeonBuilder.M0.Economy.ContentAcquisitionEconomySnapshot Acquisition;
            internal BasicBranchingResearchSnapshot BranchingResearch;
            internal RoomContentSpatialOccupancySnapshot Occupancy;
            internal SaveData Runtime;
            internal Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem FileSystem;
            internal string ActivePath;
            internal byte[] FrozenSixteen;
            internal DetachedCanonicalWriteAuthority Authority => new DetachedCanonicalWriteAuthority(
                Production, Compatibility, Configuration, Context, Profile, RemovalPolicy, Economy,
                acquisition: Acquisition, branchingResearch: BranchingResearch);

            internal static Fixture Create(string primaryUnknown, string rootUnknown = null,
                SaveSpatialMigrationLimitsProfile workloadProfile = null, byte[][] recoveryInputBytes = null,
                bool productionTrapRules = false)
            {
                Gd66DetachedSpatialMigrationTransactionTests.PreparedFixture source =
                    Gd66DetachedSpatialMigrationTransactionTests.PrepareStart(primaryUnknown, rootUnknown,
                        workloadProfile?.Whole, workloadProfile?.Canonical);
                // Explicit fresh test authorship, never production migration or
                // rebinding of an admitted run. Immutable consumed bytes precede
                // creation of the synthetic current-schema owner.
                const string assets = "Assets/_Project/Resources/";
                byte[] Resource(string name) => productionTrapRules ? File.ReadAllBytes(assets + name + ".json") : null;
                var inputs = new RecoveryRuntimeInputs(recoveryInputBytes ?? H1F4RecoveryContractTests.Inputs(), source.Production,
                    ProductionSpatialContentWorkloadLimitParser.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>(
                        "Assets/_Project/Data/Production/DungeonSpatial/validation_limits.json")).Limits, source.Limits,
                    researchRules: productionTrapRules ? Directory.GetFiles(assets + "ResearchTiming", "*.json").Select(File.ReadAllBytes) : null,
                    researchProjects: Resource("research_projects"), activeMana: Resource("active_mana"),
                    trapRestoration: Resource("trap_restoration"));
                byte[] candidate = PhaseFourTestSupport.SyntheticCurrent(source.FrozenSixteen, source.Limits, inputs.Identity);
                RoomContentSpatialOccupancySnapshot occupancy = inputs.Occupancy;
                var context = new DetachedCurrentTargetValidationContext(inputs.Compatibility,
                    source.Production, LegacyGameplayConfigurationContract.SerializeCanonical(inputs.Configuration),
                    source.Limits, occupancy, monsterRecovery: inputs.Monsters);
                context.BindRecoveryInputs(inputs);
                var profile = workloadProfile ?? new SaveSpatialMigrationLimitsProfile(
                    Gd66DetachedSpatialMigrationTransactionTests.RawLimitsForCoordinator,
                    source.Limits, source.WholeLimits);
                DetachedCompleteSaveValidationResult validation =
                    DetachedCompleteSaveContract.ParseValidateAndRoundTrip(candidate, context);
                Assert.That(validation.IsValid, Is.True, validation.Reason);
                DetachedCanonicalSaveSessionResult opened =
                    DetachedCanonicalSaveSession.Open(candidate, context, profile);
                Assert.That(opened.IsSuccess, Is.True, opened.Reason);
                CanonicalMvpRouteProjection.TryPublishValidated(validation, source.Production,
                    out SaveData runtime, out string reason);
                runtime.structureRuntime.ManaReserve = 1000; // Test-funded Phase 3 regression fixture.
                var fs = new Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem();
                string path = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "gd66-canonical-write-" +
                    Guid.NewGuid().ToString("N") + ".json"));
                fs.Seed(path, candidate);
                Assert.That(StructuralContentRemovalPolicyAuthority.TryParse(File.ReadAllBytes(
                    StructuralContentRemovalPolicyAuthority.ProductionPath), out var removalPolicy), Is.True);
                Assert.That(BasicBranchingResearchAuthority.TryParse(
                    AssetDatabase.LoadAssetAtPath<TextAsset>(
                        "Assets/_Project/Data/Production/Research/Dungeon_Builder_Research_Export_Bundle/architecture/research_nodes.json"),
                    AssetDatabase.LoadAssetAtPath<TextAsset>(
                        "Assets/_Project/Data/Production/Research/Dungeon_Builder_Research_Export_Bundle/architecture/tables.json"),
                    out var branchingResearch), Is.True);
                return new Fixture { Production = source.Production, Compatibility = inputs.Compatibility,
                    Configuration = context.RecoveryInputs.Configuration,
                    Profile = profile, Context = context, Session = opened.Session, State = validation.State,
                    Runtime = runtime, FileSystem = fs, ActivePath = path, RemovalPolicy = removalPolicy,
                    Economy = context.RecoveryInputs.Economy,
                    Acquisition = PhaseFourTestSupport.Acquisition(PhaseFourTestSupport.Economy(source.Production, source.Limits), source.Limits),
                    BranchingResearch = branchingResearch, Occupancy = occupancy,
                    FrozenSixteen = source.FrozenSixteen };
            }

            internal DetachedCanonicalMutationResult Prepare(DetachedCanonicalMutationRequest request) =>
                DetachedCanonicalSpatialMutation.Prepare(State, request, Production, Compatibility,
                    Configuration, Profile.Canonical, null, null, null, null, null, Occupancy);

            internal DetachedCanonicalWriteResult Execute(DetachedCanonicalMutationRequest request) =>
                Authority.Execute(ActivePath, FileSystem, Session, State, Runtime, request);

            internal void Accept(DetachedCanonicalWriteResult result)
            {
                Assert.That(result.IsSuccess, Is.True, result.Reason);
                Session = result.Session; State = result.Validation.State;
                Runtime = result.RuntimeProjection;
            }

            internal void Reopen()
            {
                byte[] bytes = FileSystem.ReadAllBytes(ActivePath);
                DetachedCanonicalSaveSessionResult opened = DetachedCanonicalSaveSession.Open(bytes, Context, Profile);
                Assert.That(opened.IsSuccess, Is.True, opened.Reason);
                DetachedCompleteSaveValidationResult validated = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(bytes, Context);
                Assert.That(validated.IsValid, Is.True, validated.Reason);
                Assert.That(CanonicalMvpRouteProjection.TryPublishValidated(validated, Production,
                    out SaveData runtime, out string reason), Is.True, reason);
                Session = opened.Session; State = validated.State; Runtime = runtime;
                CollectionAssert.AreEqual(bytes, Session.GetCurrentBytes());
            }

            internal void ReopenWithSupportedForegroundProfiles()
            {
                var inputs = Context.RecoveryInputs;
                Assert.That(BootstrapConfigValidationService.TryParseRunSimulationConfig(
                    Encoding.UTF8.GetString(inputs.Identity.GetInput(0)), out var original), Is.True);
                Assert.That(JsonUtility.ToJson(Configuration), Is.EqualTo(JsonUtility.ToJson(original)),
                    "Author test configuration before creating its owner; do not change consumed inputs afterward");
                Assert.That(JsonUtility.ToJson(Configuration.CombatC0), Is.EqualTo(JsonUtility.ToJson(original.CombatC0)));
                Profile = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile;
                Context = new DetachedCurrentTargetValidationContext(inputs.Compatibility, Production,
                    LegacyGameplayConfigurationContract.SerializeCanonical(inputs.Configuration), Profile.Canonical, inputs.Occupancy,
                    livingDungeonProfiles: new[] { inputs.OneFloor.CreateProfile(Profile.Canonical.ForSchema(13).Serialized),
                        inputs.TwoFloor.CreateProfile(Profile.Canonical.ForSchema(13).Serialized) }, monsterRecovery: inputs.Monsters);
                Context.BindRecoveryInputs(inputs);
                Reopen();
            }

            internal Fixture Rebase(DetachedCanonicalSpatialSaveState state)
            {
                DetachedRecognizedSaveStateSnapshotResult snapshot =
                    DetachedRecognizedSaveStateSnapshot.Capture(Runtime, Profile);
                DetachedCanonicalSaveSessionResult update = Session.PrepareLiveReplacement(snapshot, state,
                    StructuralInvestment.Zero(state)); // Test-only synthetic spatial fixture, no paid transaction.
                byte[] bytes = update.Update.GetBytes();
                DetachedCanonicalSaveSessionResult opened = DetachedCanonicalSaveSession.Open(bytes, Context, Profile);
                DetachedCompleteSaveValidationResult validation =
                    DetachedCompleteSaveContract.ParseValidateAndRoundTrip(bytes, Context);
                CanonicalMvpRouteProjection.TryPublishValidated(validation, Production,
                    out SaveData runtime, out string ignored);
                var fs = new Gd66DetachedSpatialMigrationTransactionTests.DeterministicFileSystem();
                string path = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "gd66-rebase-" +
                    Guid.NewGuid().ToString("N") + ".json"));
                fs.Seed(path, bytes);
                return new Fixture { Production = Production, Compatibility = Compatibility,
                    Configuration = Configuration, Profile = Profile, Context = Context,
                    Session = opened.Session, State = validation.State, Runtime = runtime,
                    FileSystem = fs, ActivePath = path, Economy = Economy, RemovalPolicy = RemovalPolicy,
                    Acquisition = Acquisition, Occupancy = Occupancy,
                    BranchingResearch = BranchingResearch };
            }
        }
    }
}
#endif
