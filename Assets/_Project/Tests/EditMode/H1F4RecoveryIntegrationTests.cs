#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using System.Text.RegularExpressions;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;
using UnityEngine;
using Fixture = DungeonBuilder.M0.Tests.EditMode.DetachedCanonicalWriteAuthorityTests.Fixture;
using Faults = DungeonBuilder.M0.Tests.EditMode.Gd66DetachedSpatialMigrationTransactionTests;

namespace DungeonBuilder.M0.Tests.EditMode
{
    public partial class H1F4RecoveryIntegrationTests : H1F4RecoveryClockTests
    {
        sealed class Clock : IPreciseTimeSource
        {
            internal long Seconds = 100;
            internal int Fraction;
            public UnixTimePoint UtcNow() => new UnixTimePoint(Seconds, Fraction);
            public long UtcNowUnixSeconds() => Seconds;
        }
        sealed class Harness
        {
            internal readonly Fixture F;
            internal readonly RecoveryRuntimeInputs Inputs;
            internal readonly Clock Wall = new Clock();
            internal readonly TimeService Time;
            internal readonly SaveService Service;
            internal readonly CanonicalOfflinePassiveManaService Mana;
            internal SaveData Current;
            internal Harness(bool paidResearch = false, bool native = false, bool starterRoute = false,
                bool offlineResearch = false, bool projectCatalog = false, bool activeMana = false, bool traps = false,
                Fixture preparedFixture = null, long startingWall = 100, bool monsterology = false, byte[] revival = null, byte[][] boundInputs = null)
            {
                var profile = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile;
                F = preparedFixture ?? Fixture.Create("\"researchPending\":null,\"researchProgress\":null", workloadProfile: profile);
                if (starterRoute) {
                    F.Accept(F.Execute(DetachedCanonicalMutationRequest.Place(
                        MvpDungeonPlacementIds.RoomCategoryId, MvpDungeonPlacementIds.BasicRoomOptionId)));
                    PhaseSixA4Tests.AddContent(F, 0, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId);
                    PhaseSixA4Tests.AddContent(F, 0, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.HiddenCacheOptionId);
                }
                if (native) F.FileSystem.DeleteFile(F.ActivePath);
                if ((activeMana || traps) && !native && preparedFixture == null)
                {
                    string prior = Encoding.UTF8.GetString(F.FileSystem.ReadAllBytes(F.ActivePath));
                    prior = prior.Replace("\"schemaVersion\":" + CanonicalSaveSchemaVersions.TrapApparatusIntroduction + ",",
                        "\"schemaVersion\":20,").Replace(",\"trapApparatus\":[]", string.Empty);
                    F.FileSystem.Seed(F.ActivePath, Encoding.UTF8.GetBytes(prior));
                }
                Inputs = activeMana || traps ? WithActiveMana(F, traps, monsterology, revival, boundInputs: boundInputs) : projectCatalog ? CatalogBundle(F) :
                    offlineResearch ? OfflinePaidBundle(F) : paidResearch ? PaidBundle(F) : Bundle(F);
                Wall.Seconds = startingWall;
                Time = new TimeService(new SimpleLogger(false), Inputs.Bootstrap.tickSeconds, Inputs.Bootstrap.timeRules.detectClockSkewSeconds,
                    Wall, () => Wall.Seconds - (double)startingWall + Wall.Fraction / 10000000d);
                Time.BeginRecoveryForeground(Inputs.TwoFloor.UnitsPerSecond);
                Service = CreateService(F, Inputs, Time);
                Current = Service.LoadOrCreate("h1f4-owned-test", out var banner);
                Assert.That(Current, Is.Not.Null, banner);
                Time.BindLoadedForegroundHorizon(Current.livingDungeon.Scheduler?.AcceptedThrough ?? -1);
                Time.AttachSave(Current);
                Service.CanonicalRuntimePublished += value => { Current = value; Time.AttachSave(value); };
                Mana = CreateRecoveryMana(F, Inputs);
            }
            internal void Start() => Service.BeginCanonicalRecovery(Current);
            internal DetachedCanonicalWriteResult Step(long seconds)
            {
                Wall.Seconds = seconds;
                return Service.AdvanceCanonicalRecovery(Current, Mana, (_, __) => Assert.Fail("Dormant fixture has no accepted ticks"));
            }
            internal void Accept(long seconds)
            { var result = Step(seconds); Assert.That(result.IsSuccess, Is.True, result.Reason); }
        }
        private static RecoveryRuntimeInputs WithActiveMana(Fixture fixture, bool traps = false, bool monsterology = false,
            byte[] revival = null, byte[] trapRules = null, byte[][] boundInputs = null) =>
            new RecoveryRuntimeInputs(boundInputs ?? Inputs(), fixture.Production,
                ProductionSpatialContentWorkloadLimitParser.Parse(UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.TextAsset>(
                    "Assets/_Project/Data/Production/DungeonSpatial/validation_limits.json")).Limits,
                fixture.Profile.Canonical,
                researchRules: traps ? Directory.GetFiles(Path.GetDirectoryName(ResearchRulePath), "*.json").Select(File.ReadAllBytes) : null,
                researchProjects: traps ? File.ReadAllBytes("Assets/_Project/Resources/research_projects.json") : null,
                activeMana: File.ReadAllBytes("Assets/_Project/Resources/active_mana.json"),
                trapRestoration: traps ? trapRules ?? File.ReadAllBytes("Assets/_Project/Resources/trap_restoration.json") : null,
                progression: monsterology ? File.ReadAllBytes("Assets/_Project/Resources/monster_progression.json") : null,
                actualCombat: monsterology ? File.ReadAllBytes("Assets/_Project/Resources/actual_level_combat.json") : null,
                revivalRestoration: revival);

        [TestCase(19, MvpDungeonPlacementIds.GoblinOptionId, 5, true)]
        [TestCase(20, MvpDungeonPlacementIds.SkeletonOptionId, 10, false)]
        [TestCase(21, MvpDungeonPlacementIds.SkeletonOptionId, 6, true)]
        [TestCase(22, MvpDungeonPlacementIds.GoblinOptionId, 0, true)]
        public void MonsterologyMigrationPreservesHistoricalIdentityAndCondition(int schema, string option, int hp, bool revival)
        {
            var profile = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile;
            var f = Fixture.Create("\"lastSavedUtcUnix\":100", workloadProfile: profile, productionTrapRules: true);
            f.Accept(f.Execute(DetachedCanonicalMutationRequest.Place(
                MvpDungeonPlacementIds.RoomCategoryId, MvpDungeonPlacementIds.BasicRoomOptionId)));
            PhaseSixA4Tests.AddContent(f, 0, MvpDungeonPlacementIds.MonsterCategoryId, option);
            var original = f.Runtime.monsterContinuity.Records.Single();
            CombatC2Tests.SetState(f, hp, revival, 20.5);
            var authored = WithActiveMana(f, traps: true, monsterology: true, revival: RevivalConfiguration(false));
            var previous = f.Session.GetCurrentBytes();
            if (schema != 22)
            {
                string digest = schema == 21 ? authored.Identity.ActiveManaDigest : authored.Identity.LegacyDigest;
                string source = Encoding.UTF8.GetString(previous).Replace("\"schemaVersion\":22,", $"\"schemaVersion\":{schema},")
                    .Replace(authored.Identity.TrapApparatusDigest, digest).Replace(",\"trapApparatus\":[]", string.Empty);
                if (schema == 19) source = source.Replace(",\"researchBlueprint\":null", string.Empty);
                f.FileSystem.Seed(f.ActivePath, Encoding.UTF8.GetBytes(source));
            }
            var service = CreateService(f, authored, new TimeService(new SimpleLogger(false), authored.Bootstrap.tickSeconds,
                authored.Bootstrap.timeRules.detectClockSkewSeconds, new Clock(), () => 0));
            var migrated = service.LoadOrCreate("monsterology-migration", out var banner);
            Assert.That(migrated, Is.Not.Null, banner);
            var condition = migrated.monsterContinuity.Records.Single();
            Assert.That(condition.AssignmentId, Is.EqualTo(original.AssignmentId));
            Assert.That(condition.Level, Is.EqualTo(1));
            Assert.That(condition.Health, Is.EqualTo(hp));
            Assert.That(condition.RevivalRequired, Is.EqualTo(revival));
            Assert.That(condition.AwaitingFullRestoration, Is.False);
            Assert.That(migrated.monsterContinuity.HasRevivalRestoration, Is.True);
            Assert.That(condition.Investment.BaseMana, Is.Null);
            Assert.That(condition.Investment.MarginalMana, Is.Empty);
            Assert.That(authored.Monsters.MaximumHealth(option, condition), Is.EqualTo(authored.Monsters.MaximumHealth(option)));
            Assert.That(migrated.structureRuntime.ManaReserve, Is.EqualTo(20.5));
            var exact = f.FileSystem.ReadAllBytes(f.ActivePath);
            Assert.That(Encoding.UTF8.GetString(exact), Does.Contain("\"schemaVersion\":23,"));
            Assert.That(service.LoadOrCreate("monsterology-migration", out banner), Is.Not.Null, banner);
            CollectionAssert.AreEqual(exact, f.FileSystem.ReadAllBytes(f.ActivePath));
        }

        [Test]
        public void MonsterologyMigratesQualifiedSchemaTwentyTwoTrapRulesAcrossLineEndings()
        {
            var f = MonsterologyStarterRoom();
            f.Accept(PhaseSixA4Tests.Writer(f).SaveQaMana(f.ActivePath, f.FileSystem, f.Session, f.Runtime, true));
            PhaseSixA4Tests.AddContent(f, 0, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId);
            PhaseSixA4Tests.AddContent(f, 0, MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SnareTrapOptionId);
            string trap = TrapApparatusState.Deployed(f.State, f.Runtime.corridorContent).Single().AssignmentId;
            Assert.That(f.Runtime.trapApparatus.RefundBasis(trap), Is.EqualTo(15));
            Assert.That(f.Runtime.trapApparatus.IsReady(trap), Is.True);
            CombatC2Tests.SetState(f, 5, true, 20.5);
            var originalMonster = f.Runtime.monsterContinuity.Records.Single();
            var originalTime = f.Runtime.timeProvenance.AccountedBoundary;
            string lf = File.ReadAllText("Assets/_Project/Resources/trap_restoration.json").Replace("\r\n", "\n");
            var qualified = WithActiveMana(f, traps: true, trapRules: Encoding.UTF8.GetBytes(lf));
            var unrecognized = WithActiveMana(f, traps: true, trapRules: Encoding.UTF8.GetBytes(lf + "\n"));
            var destination = WithActiveMana(f, traps: true, monsterology: true, revival: RevivalConfiguration(false),
                trapRules: Encoding.UTF8.GetBytes(lf.Replace("\n", "\r\n")));
            Assert.That(qualified.Identity.TrapApparatusDigest, Is.Not.EqualTo(destination.Identity.TrapApparatusDigest));
            string original = Encoding.UTF8.GetString(f.Session.GetCurrentBytes());
            byte[] Source(RecoveryRuntimeInputs predecessor) => Encoding.UTF8.GetBytes(original.Replace(
                f.Context.RecoveryContext.TrapApparatusDigest, predecessor.Identity.TrapApparatusDigest));

            byte[] invalid = Source(unrecognized);
            f.FileSystem.Seed(f.ActivePath, invalid);
            Assert.That(OpenMonsterology(f, destination).LoadOrCreate("monsterology-unrecognized-schema22", out var banner), Is.Null);
            Assert.That(banner, Is.EqualTo("ui.save.obsolete_development_version"));
            CollectionAssert.AreEqual(invalid, f.FileSystem.ReadAllBytes(f.ActivePath));

            f.FileSystem.Seed(f.ActivePath, Source(qualified));
            var migrated = OpenMonsterology(f, destination).LoadOrCreate("monsterology-qualified-schema22", out banner);
            Assert.That(migrated, Is.Not.Null, banner);
            Assert.That(migrated.timeProvenance.RecoveryContextSha256, Is.EqualTo(destination.Identity.Digest));
            Assert.That(migrated.trapApparatus.Contains(trap), Is.True);
            Assert.That(migrated.trapApparatus.RefundBasis(trap), Is.EqualTo(15));
            Assert.That(migrated.trapApparatus.IsReady(trap), Is.True);
            var retained = migrated.monsterContinuity.Records.Single();
            Assert.That(retained.AssignmentId, Is.EqualTo(originalMonster.AssignmentId));
            Assert.That(retained.Level, Is.EqualTo(1));
            Assert.That(retained.Health, Is.EqualTo(5));
            Assert.That(retained.RevivalRequired, Is.True);
            Assert.That(retained.AwaitingFullRestoration, Is.False);
            Assert.That(retained.Investment.BaseMana, Is.Null);
            Assert.That(retained.Investment.MarginalMana, Is.Empty);
            Assert.That(migrated.structureRuntime.ManaReserve, Is.EqualTo(20.5));
            Assert.That(migrated.timeProvenance.AccountedBoundary, Is.EqualTo(originalTime));
            Assert.That(migrated.timeProvenance.Episode, Is.Null);
            Assert.That(migrated.livingDungeon.IsClosed, Is.True);
            Assert.That(migrated.livingDungeon.Parties, Is.Empty);
            var bytes = f.FileSystem.ReadAllBytes(f.ActivePath);
            var reopened = OpenMonsterology(f, destination).LoadOrCreate("monsterology-qualified-schema22", out banner);
            Assert.That(reopened, Is.Not.Null, banner);
            Assert.That(reopened.timeProvenance.SameAs(migrated.timeProvenance), Is.True);
            Assert.That(reopened.structureRuntime.ManaReserve, Is.EqualTo(20.5));
            CollectionAssert.AreEqual(bytes, f.FileSystem.ReadAllBytes(f.ActivePath));
        }

        [Test]
        public void MonsterologyMigrationPreservesAnAcknowledgedHistoricalDraft()
        {
            var profile = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile;
            var f = Fixture.Create("\"lastSavedUtcUnix\":100", workloadProfile: profile, productionTrapRules: true);
            f.Accept(f.Execute(DetachedCanonicalMutationRequest.Place(
                MvpDungeonPlacementIds.RoomCategoryId, MvpDungeonPlacementIds.BasicRoomOptionId)));
            PhaseSixA4Tests.AddContent(f, 0, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.SkeletonOptionId);
            var store = new FileDungeonDraftStore(f.ActivePath + ".editor-draft", f.FileSystem, f.Profile);
            var draft = TransactionalDungeonDraft.Create(f.State, PhaseSevenA4TransactionalEditorTests.Context(f), store);
            Assert.That(PhaseSevenA4TransactionalEditorTests.Move(draft, f, 2, 1), Is.True, draft.Reason);
            Assert.That(draft.FlushNext(), Is.True, draft.Reason);
            Assert.That(draft.AcknowledgedSequence, Is.EqualTo(1));
            var before = f.FileSystem.Paths.ToDictionary(path => path, path => f.FileSystem.ReadAllBytes(path));

            var authored = WithActiveMana(f, traps: true, monsterology: true);
            var service = CreateService(f, authored, new TimeService(new SimpleLogger(false), authored.Bootstrap.tickSeconds,
                authored.Bootstrap.timeRules.detectClockSkewSeconds, new Clock(), () => 0));
            Assert.That(service.LoadOrCreate("monsterology-historical-draft", out var banner), Is.Null, banner);
            CollectionAssert.AreEquivalent(before.Keys, f.FileSystem.Paths);
            foreach (var file in before)
                CollectionAssert.AreEqual(file.Value, f.FileSystem.ReadAllBytes(file.Key), file.Key);
            Assert.That(draft.Discard(), Is.True, draft.Reason);
            Assert.That(service.LoadOrCreate("monsterology-historical-draft", out banner), Is.Not.Null, banner);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MonsterologyDraftPublishesLevelInvestmentAndRefundExactlyOnce(bool replace)
        {
            var profile = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile;
            var f = Fixture.Create("\"lastSavedUtcUnix\":100", workloadProfile: profile, productionTrapRules: true);
            f.Accept(f.Execute(DetachedCanonicalMutationRequest.Place(
                MvpDungeonPlacementIds.RoomCategoryId, MvpDungeonPlacementIds.BasicRoomOptionId)));
            var authored = WithActiveMana(f, traps: true, monsterology: true);
            var service = CreateService(f, authored, new TimeService(new SimpleLogger(false), authored.Bootstrap.tickSeconds,
                authored.Bootstrap.timeRules.detectClockSkewSeconds, new Clock(), () => 0));
            var live = service.LoadOrCreate("monsterology-draft", out var banner);
            Assert.That(live, Is.Not.Null, banner);
            var floor = live.validatedCanonicalSpatialState.Floors.Single();
            var room = floor.Layout.Rooms.Single();
            var purchase = new GateEvaluationInput(RestrictedActionType.Purchase, true, false);
            TransactionalDungeonDraft Open() =>
                TransactionalDungeonDraft.Create(live.validatedCanonicalSpatialState, service.DungeonDraftContext, service.CreateDungeonDraftStore());
            void Flush(TransactionalDungeonDraft draft)
            {
                while (draft.Durability == DraftDurability.Pending)
                    Assert.That(draft.FlushNext(), Is.True, draft.Reason);
            }
            var draft = Open();
            var recruit = new MonsterDraftIntent { Operation = MonsterDraftOperation.Recruit, FloorId = floor.FloorInstanceId,
                RoomId = room.RoomInstanceId, NewOptionId = MvpDungeonPlacementIds.GoblinOptionId, TargetLevel = 5,
                Position = new TileCoordinate(2, 2) };
            double wallet = live.structureRuntime.ManaReserve;
            Assert.That(service.AcceptMonsterDraft(live, draft, recruit, out var reason), Is.True, reason);
            Flush(draft);
            Assert.That(live.structureRuntime.ManaReserve, Is.EqualTo(wallet));
            var paid = service.CommitDungeonDraft(live, draft, purchase);
            Assert.That(paid.IsSuccess, Is.True, paid.Reason);
            live = paid.RuntimeProjection;
            Assert.That(live.structureRuntime.ManaReserve, Is.EqualTo(wallet - 34d));
            Assert.That(service.ResearchProtectedReserve(live), Is.EqualTo(8));
            var record = live.monsterContinuity.Records.Single();
            Assert.That(record.AssignmentId, Is.EqualTo(recruit.AcquiredId));
            Assert.That(record.Level, Is.EqualTo(5));
            Assert.That(record.Health, Is.EqualTo(11));
            Assert.That(record.Investment.BaseMana, Is.EqualTo(20));
            CollectionAssert.AreEqual(new[] { 2d, 3d, 4d, 5d }, record.Investment.MarginalMana);
            var malformed = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(paid.GetPersistedBytes()).Replace(
                "\"VerifiedBaseMana\":20,", "\"VerifiedBaseMana\":1001,"));
            Assert.That(malformed.SequenceEqual(paid.GetPersistedBytes()), Is.False);
            Assert.That(DetachedCompleteSaveContract.ParseValidateAndRoundTrip(malformed, ResearchContext(f, authored)).IsValid, Is.False);
            Assert.That(service.CommitDungeonDraft(live, draft, purchase).IsSuccess, Is.False);
            CollectionAssert.AreEqual(paid.GetPersistedBytes(), f.FileSystem.ReadAllBytes(f.ActivePath));

            live = service.LoadOrCreate("monsterology-draft", out banner);
            Assert.That(live, Is.Not.Null, banner);
            var disposition = new MonsterDraftIntent { Operation = replace ? MonsterDraftOperation.Replace : MonsterDraftOperation.Retire,
                FloorId = floor.FloorInstanceId,
                RoomId = room.RoomInstanceId, AssignmentId = record.AssignmentId, ExpectedOptionId = recruit.NewOptionId,
                ExpectedLevel = record.Level };
            if (replace)
            {
                disposition.NewOptionId = MvpDungeonPlacementIds.SkeletonOptionId;
                disposition.TargetLevel = 3;
                disposition.Position = recruit.Position;
            }
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var cancelled = Open();
                Assert.That(service.AcceptMonsterDraft(live, cancelled, disposition, out reason), Is.True, reason);
                Flush(cancelled);
                Assert.That(cancelled.Discard(), Is.True, cancelled.Reason);
                CollectionAssert.AreEqual(paid.GetPersistedBytes(), f.FileSystem.ReadAllBytes(f.ActivePath));
            }

            draft = Open();
            Assert.That(service.AcceptMonsterDraft(live, draft, disposition, out reason), Is.True, reason);
            Flush(draft);
            var retired = service.CommitDungeonDraft(live, draft, replace ? purchase : (GateEvaluationInput?)null);
            Assert.That(retired.IsSuccess, Is.True, retired.Reason);
            if (replace)
            {
                var recruited = retired.RuntimeProjection.monsterContinuity.Records.Single();
                Assert.That(recruited.AssignmentId, Is.EqualTo(disposition.AcquiredId).And.Not.EqualTo(record.AssignmentId));
                Assert.That(recruited.Level, Is.EqualTo(3));
                Assert.That(recruited.Investment.BaseMana, Is.EqualTo(25));
                CollectionAssert.AreEqual(new[] { 2d, 3d }, recruited.Investment.MarginalMana);
            }
            else Assert.That(retired.RuntimeProjection.monsterContinuity.Records, Is.Empty);
            Assert.That(retired.RuntimeProjection.structureRuntime.ManaReserve,
                Is.EqualTo(wallet - 34d + 31.2d - (replace ? 30d : 0d)).Within(1e-9));
            Assert.That(service.CommitDungeonDraft(retired.RuntimeProjection, draft).IsSuccess, Is.False);
            CollectionAssert.AreEqual(retired.GetPersistedBytes(), f.FileSystem.ReadAllBytes(f.ActivePath));
        }

        [Test]
        public void MonsterologyCreatesNativeSchemaTwentyThree()
        {
            var h = new Harness(native: true, traps: true, monsterology: true);
            Assert.That(h.Service.LastLoadCreatedNative, Is.True);
            var bytes = h.Service.CanonicalSession.GetCurrentBytes();
            Assert.That(Encoding.UTF8.GetString(bytes), Does.Contain("\"schemaVersion\":23,"));
            Assert.That(h.Current.monsterContinuity.HasInvestment, Is.True);
            Assert.That(h.Current.monsterContinuity.Records, Is.Empty);
            Assert.That(CanonicalSaveSchemaVersions.SpatialRegistration(23), Is.EqualTo(19));
            var reopened = h.Service.LoadOrCreate("monsterology-native", out string reason);
            Assert.That(reopened, Is.Not.Null, reason);
            CollectionAssert.AreEqual(bytes, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MonsterologyRefusesUnsupportedPaymentHistoriesAndPreservesTheirBytes(bool verifiedFree)
        {
            const string goblin = MvpDungeonPlacementIds.GoblinOptionId;
            var f = MonsterologyStarterRoom();
            if (verifiedFree)
            {
                // This isolated acquisition catalog explicitly authorizes a free Goblin.
                var prices = f.Acquisition.OrderedOptionIds.Select(option =>
                {
                    Assert.That(MvpDungeonPlacementIds.TryGetCategoryForOption(option, out string category), Is.True);
                    Assert.That(f.Acquisition.TryPrice(category, option, out double mana), Is.True);
                    return new ContentAcquisitionPrice { CategoryId = category, OptionId = option, Mana = option == goblin ? 0 : mana };
                }).ToArray();
                Assert.That(ContentAcquisitionEconomySnapshot.TryCreate(new ContentAcquisitionEconomyConfiguration
                    { StartingMana = f.Acquisition.StartingMana, Prices = prices }, f.Economy, f.Profile.Canonical, out f.Acquisition), Is.True);
            }
            else PhaseSixA4Tests.AddContent(f, 0, MvpDungeonPlacementIds.MonsterCategoryId, goblin);
            var authored = WithActiveMana(f, traps: true, monsterology: true);
            var service = OpenMonsterology(f, authored);
            var live = service.LoadOrCreate("monsterology-payment", out var reason);
            Assert.That(live, Is.Not.Null, reason);
            var floor = live.validatedCanonicalSpatialState.Floors.Single();
            var room = floor.Layout.Rooms.Single();
            var purchase = new GateEvaluationInput(RestrictedActionType.Purchase, true, false);
            double wallet = live.structureRuntime.ManaReserve;
            if (verifiedFree)
            {
                var recruit = NewMonsterologyDraft(service, live);
                Assert.That(service.AcceptMonsterDraft(live, recruit, new MonsterDraftIntent { Operation = MonsterDraftOperation.Recruit,
                    NewOptionId = goblin, TargetLevel = 3, FloorId = floor.FloorInstanceId, RoomId = room.RoomInstanceId,
                    Position = new TileCoordinate(1, 1) }, out reason), Is.True, reason);
                TransactionalRoomConstructionTests.Flush(recruit);
                var acquired = service.CommitDungeonDraft(live, recruit, purchase);
                Assert.That(acquired.IsSuccess, Is.True, acquired.Reason);
                live = acquired.RuntimeProjection;
                Assert.That(live.monsterContinuity.Records.Single().Investment.BaseMana, Is.EqualTo(0d));
            }
            else
            {
                var before = live.monsterContinuity.Records.Single();
                Assert.That(before.Level, Is.EqualTo(1));
                Assert.That(before.Investment.BaseMana, Is.Null);
                Assert.That(before.Investment.MarginalMana, Is.Empty);
                var advance = NewMonsterologyDraft(service, live);
                Assert.That(service.AcceptMonsterDraft(live, advance, MonsterologyAdvance(live, 3), out reason), Is.True, reason);
                TransactionalRoomConstructionTests.Flush(advance);
                var advanced = service.CommitDungeonDraft(live, advance, purchase);
                Assert.That(advanced.IsSuccess, Is.True, advanced.Reason);
                live = advanced.RuntimeProjection;
                Assert.That(live.monsterContinuity.Records.Single().AssignmentId, Is.EqualTo(before.AssignmentId));
                Assert.That(live.monsterContinuity.Records.Single().Investment.BaseMana, Is.Null);
            }
            Assert.That(live.structureRuntime.ManaReserve, Is.EqualTo(wallet - 5));
            var paid = live.monsterContinuity.Records.Single();
            Assert.That(paid.Level, Is.EqualTo(3));
            CollectionAssert.AreEqual(new[] { 2d, 3d }, paid.Investment.MarginalMana);
            var original = service.CanonicalSession.GetCurrentBytes();
            string json = Encoding.UTF8.GetString(original);
            string ledger = (verifiedFree ? "\"VerifiedBaseMana\":0," : "\"VerifiedBaseMana\":null,") +
                "\"ProvenFromLevel\":1,\"MarginalMana\":[2,3]";
            foreach (string forged in new[] { "\"ProvenFromLevel\":3,\"MarginalMana\":[]",
                "\"ProvenFromLevel\":2,\"MarginalMana\":[3]", "\"ProvenFromLevel\":1,\"MarginalMana\":[3]" })
            {
                byte[] malformed = Encoding.UTF8.GetBytes(json.Replace(ledger, "\"VerifiedBaseMana\":null," + forged));
                Assert.That(malformed.SequenceEqual(original), Is.False);
                Assert.That(DetachedCompleteSaveContract.ParseValidateAndRoundTrip(malformed, ResearchContext(f, authored)).IsValid, Is.False, forged);
                f.FileSystem.Seed(f.ActivePath, malformed);
                var before = MonsterologyOwnedBytes(f);
                Assert.That(OpenMonsterology(f, authored).LoadOrCreate("monsterology-forged-payment", out reason), Is.Null, forged);
                AssertMonsterologyOwnedBytes(f, before);
            }

            f.FileSystem.Seed(f.ActivePath, original);
            live = service.LoadOrCreate("monsterology-payment-control", out reason);
            Assert.That(live, Is.Not.Null, reason);
            Assert.That(live.monsterContinuity.Records.Single().Investment.BaseMana, Is.EqualTo(verifiedFree ? (double?)0 : null));
            var retirement = NewMonsterologyDraft(service, live);
            Assert.That(service.AcceptMonsterDraft(live, retirement, new MonsterDraftIntent { Operation = MonsterDraftOperation.Retire,
                FloorId = floor.FloorInstanceId, RoomId = room.RoomInstanceId, AssignmentId = paid.AssignmentId,
                ExpectedOptionId = goblin, ExpectedLevel = 3 }, out reason), Is.True, reason);
            TransactionalRoomConstructionTests.Flush(retirement);
            var retired = service.CommitDungeonDraft(live, retirement);
            Assert.That(retired.IsSuccess, Is.True, retired.Reason);
            Assert.That(retired.RuntimeProjection.structureRuntime.ManaReserve, Is.EqualTo(wallet - 1));
            Assert.That(retired.RuntimeProjection.monsterContinuity.Records, Is.Empty);
        }

        [TestCase(MvpDungeonPlacementIds.GoblinOptionId, 1, 5, 8, 9, false)]
        [TestCase(MvpDungeonPlacementIds.SkeletonOptionId, 2, 7, 11, 12, false)]
        [TestCase(MvpDungeonPlacementIds.GoblinOptionId, 1, 5, 8, 9, true)]
        [TestCase(MvpDungeonPlacementIds.SkeletonOptionId, 2, 7, 11, 12, true)]
        public void MonsterologyRevivalRoundingRespectsSameDraftRefundAndExactRejection(string option, int level,
            int collisionHp, int maximum, int nextMaximum, bool neighbor)
        {
            var f = MonsterologyStarterRoom();
            PhaseSixA4Tests.AddContent(f, 0, MvpDungeonPlacementIds.MonsterCategoryId, option);
            var authored = WithActiveMana(f, traps: true, monsterology: true);
            var service = OpenMonsterology(f, authored);
            var live = service.LoadOrCreate("monsterology-refund", out var reason);
            Assert.That(live, Is.Not.Null, reason);
            var purchase = new GateEvaluationInput(RestrictedActionType.Purchase, true, false);
            if (level > 1) PublishAdvancement(level);
            var floor = live.validatedCanonicalSpatialState.Floors.Single();
            var room = floor.Layout.Rooms.Single();
            var installed = service.ExecuteCanonicalMutation(live, DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.TrapCategoryId,
                MvpDungeonPlacementIds.SnareTrapOptionId, room.RoomInstanceId, floor.FloorInstanceId, new TileCoordinate(2, 2)));
            Assert.That(installed.IsSuccess, Is.True, installed.Reason);
            live = installed.RuntimeProjection;
            var snare = live.validatedCanonicalSpatialState.Floors.Single().RoomContents.Assignments.Single(item => item.CategoryId == MvpDungeonPlacementIds.TrapCategoryId);
            Assert.That(live.trapApparatus.RefundBasis(snare.AssignmentId), Is.EqualTo(15));
            Assert.That(authored.Monsters.MaximumHealth(option, live.monsterContinuity.Records.Single()), Is.EqualTo(maximum));
            Assert.That(authored.Progression.TryGetStats(option, level + 1, out var destination), Is.True);
            Assert.That(destination.MaxHealth, Is.EqualTo(nextMaximum));

            SeedCondition(neighbor ? collisionHp - 1 : collisionHp);
            var advance = MonsterologyAdvance(live, level + 1);
            var combined = RefundDraft();
            var refund = service.PreviewDungeonDraft(live, combined);
            Assert.That(refund.IsAffordable, Is.True, refund.Reason);
            Assert.That(refund.ResultingMana, Is.EqualTo(15.5));
            Assert.That(refund.ResultingMana - (level + 1), Is.GreaterThanOrEqualTo(authored.Monsters.ReadinessForMaximum(nextMaximum)));
            if (!neighbor)
            {
                var refundOnly = MonsterologyOwnedBytes(f);
                Assert.That(service.AcceptMonsterDraft(live, combined, advance, out reason), Is.False);
                Assert.That(reason, Is.EqualTo(MonsterProgressionRules.RevivalRounding));
                AssertMonsterologyOwnedBytes(f, refundOnly);
                SeedCondition(collisionHp - 1);
            }
            Assert.That(service.AcceptMonsterDraft(live, combined, advance, out reason), Is.True, reason);
            TransactionalRoomConstructionTests.Flush(combined);
            Assert.That(combined.AcknowledgedSequence, Is.EqualTo(2));
            var affordable = service.PreviewDungeonDraft(live, combined);
            Assert.That(affordable.IsAffordable, Is.True, affordable.Reason);
            Assert.That(affordable.ResultingMana, Is.EqualTo(15.5 - (level + 1)));

            if (neighbor)
            {
                var allowed = service.CommitDungeonDraft(live, combined, purchase);
                Assert.That(allowed.IsSuccess, Is.True, allowed.Reason);
                Assert.That(allowed.RuntimeProjection.monsterContinuity.Records.Single().Level, Is.EqualTo(level + 1));
                Assert.That(allowed.RuntimeProjection.trapApparatus.Contains(snare.AssignmentId), Is.False);
                return;
            }

            SeedCondition(collisionHp);
            var before = MonsterologyOwnedBytes(f);
            var rejected = service.CommitDungeonDraft(live, combined, purchase);
            Assert.That(rejected.IsSuccess, Is.False);
            Assert.That(rejected.Reason, Is.EqualTo(MonsterProgressionRules.RevivalRounding));
            Assert.That(combined.AcknowledgedSequence, Is.EqualTo(2));
            Assert.That(combined.Durability, Is.EqualTo(DraftDurability.Acknowledged));
            AssertMonsterologyOwnedBytes(f, before);
            Assert.That(combined.Discard(), Is.True, combined.Reason);

            var recovered = service.CommitDungeonDraft(live, RefundDraft());
            Assert.That(recovered.IsSuccess, Is.True, recovered.Reason);
            Assert.That(recovered.RecoveryManaSpent, Is.EqualTo(1));
            live = recovered.RuntimeProjection;
            Assert.That(live.structureRuntime.ManaReserve, Is.EqualTo(14.5));
            Assert.That(live.monsterContinuity.Records.Single().RevivalRequired, Is.False);
            Assert.That(live.monsterContinuity.Records.Single().Health, Is.EqualTo(collisionHp + 1));
            PublishAdvancement(level + 1);
            var after = live.monsterContinuity.Records.Single();
            Assert.That(after.Level, Is.EqualTo(level + 1));
            Assert.That(after.AssignmentId, Is.EqualTo(advance.AssignmentId));
            Assert.That(after.Investment.BaseMana, Is.Null);
            CollectionAssert.AreEqual(level == 1 ? new[] { 2d } : new[] { 2d, 3d }, after.Investment.MarginalMana);

            TransactionalDungeonDraft RefundDraft()
            {
                var draft = NewMonsterologyDraft(service, live);
                Assert.That(draft.ChangeContent(service.DungeonDraftContext.ContentIntent(DungeonDraftContentOperation.RetireTrap,
                    floor.FloorInstanceId, assignmentId: snare.AssignmentId)), Is.True, draft.Reason);
                TransactionalRoomConstructionTests.Flush(draft);
                return draft;
            }

            void SeedCondition(int health)
            {
                // Establish the lawful boundary deterministically. Every quote, debit, recovery and commit uses production authorities.
                var continuity = live.monsterContinuity.Copy();
                continuity.Records.Single().Health = health;
                continuity.Records.Single().RevivalRequired = true;
                var snapshot = DetachedRecognizedSaveStateSnapshot.CaptureWithMana(live, .5, f.Profile);
                var prepared = service.CanonicalSession.PrepareLiveReplacement(snapshot, live.validatedCanonicalSpatialState, monsterContinuity: continuity);
                Assert.That(prepared.IsSuccess, Is.True, prepared.Reason);
                f.FileSystem.Seed(f.ActivePath, prepared.Update.GetBytes());
                live = service.LoadOrCreate("monsterology-revival-condition", out string banner);
                Assert.That(live, Is.Not.Null, banner);
                Assert.That(live.structureRuntime.ManaReserve, Is.EqualTo(.5));
                Assert.That(live.monsterContinuity.Records.Single().Health, Is.EqualTo(health));
            }

            void PublishAdvancement(int destinationLevel)
            {
                var draft = NewMonsterologyDraft(service, live);
                Assert.That(service.AcceptMonsterDraft(live, draft, MonsterologyAdvance(live, destinationLevel), out string rejectedReason), Is.True, rejectedReason);
                TransactionalRoomConstructionTests.Flush(draft);
                var result = service.CommitDungeonDraft(live, draft, purchase);
                Assert.That(result.IsSuccess, Is.True, result.Reason);
                live = result.RuntimeProjection;
            }
        }

        private static Fixture MonsterologyStarterRoom()
        {
            var profile = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile;
            var fixture = Fixture.Create("\"lastSavedUtcUnix\":100", workloadProfile: profile, productionTrapRules: true);
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Place(
                MvpDungeonPlacementIds.RoomCategoryId, MvpDungeonPlacementIds.BasicRoomOptionId)));
            return fixture;
        }

        private static SaveService OpenMonsterology(Fixture fixture, RecoveryRuntimeInputs inputs) => CreateService(fixture, inputs,
            new TimeService(new SimpleLogger(false), inputs.Bootstrap.tickSeconds, inputs.Bootstrap.timeRules.detectClockSkewSeconds, new Clock(), () => 0));

        private static TransactionalDungeonDraft NewMonsterologyDraft(SaveService service, SaveData live) =>
            TransactionalDungeonDraft.Create(live.validatedCanonicalSpatialState, service.DungeonDraftContext, service.CreateDungeonDraftStore());

        private static MonsterDraftIntent MonsterologyAdvance(SaveData live, int target)
        {
            var floor = live.validatedCanonicalSpatialState.Floors.Single();
            var item = floor.RoomContents.Assignments.Single(row => row.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId);
            return new MonsterDraftIntent { Operation = MonsterDraftOperation.Advance, FloorId = floor.FloorInstanceId,
                RoomId = item.RoomInstanceId, AssignmentId = item.AssignmentId, ExpectedOptionId = item.OptionId,
                ExpectedLevel = live.monsterContinuity.Records.Single().Level, TargetLevel = target };
        }

        private static Dictionary<string, byte[]> MonsterologyOwnedBytes(Fixture fixture) =>
            fixture.FileSystem.Paths.ToDictionary(path => path, path => fixture.FileSystem.ReadAllBytes(path));

        private static void AssertMonsterologyOwnedBytes(Fixture fixture, Dictionary<string, byte[]> expected)
        {
            CollectionAssert.AreEquivalent(expected.Keys, fixture.FileSystem.Paths);
            foreach (var file in expected) CollectionAssert.AreEqual(file.Value, fixture.FileSystem.ReadAllBytes(file.Key), file.Key);
        }

        [Test]
        public void MonsterologyNativeWindowsMigrationPreservesAnInterruptedPublicationAndReopens()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("Windows qualification only");
            var profile = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile;
            var f = Fixture.Create("\"lastSavedUtcUnix\":100", workloadProfile: profile, productionTrapRules: true);
            f.Accept(f.Execute(DetachedCanonicalMutationRequest.Place(
                MvpDungeonPlacementIds.RoomCategoryId, MvpDungeonPlacementIds.BasicRoomOptionId)));
            PhaseSixA4Tests.AddContent(f, 0, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId);
            CombatC2Tests.SetState(f, hp: 5, revival: true, mana: 20.5);
            byte[] original = f.Session.GetCurrentBytes();
            var historical = f.Runtime.monsterContinuity.Records.Single();
            string evidence = Path.Combine(Application.persistentDataPath, "monsterology-windows-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(evidence);
            f.ActivePath = Path.Combine(evidence, "recovery.json");
            using (var initial = new FileStream(f.ActivePath, FileMode.CreateNew, FileAccess.Write))
            {
                initial.Write(original, 0, original.Length);
                initial.Flush(true);
            }
            TestContext.WriteLine($"Native Monsterology evidence retained at {evidence}");
            var preflight = SpatialMigrationFileSystemSelector.Evaluate(f.ActivePath);
            Assert.That(preflight.IsSupported, Is.True, preflight.Reason);
            Assert.That(preflight.Platform, Is.EqualTo(SpatialMigrationPlatform.WindowsEditor));
            var authored = WithActiveMana(f, traps: true, monsterology: true);
            SaveService Open() => CreateService(f, authored, new TimeService(new SimpleLogger(false), authored.Bootstrap.tickSeconds,
                authored.Bootstrap.timeRules.detectClockSkewSeconds, new Clock(), () => 0), preflight.FileSystem);

            using (var held = new FileStream(f.ActivePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.That(Open().LoadOrCreate("monsterology-native-interruption", out var warning), Is.Null, warning);
                CollectionAssert.AreEqual(original, File.ReadAllBytes(f.ActivePath));
            }

            var service = Open();
            var migrated = service.LoadOrCreate("monsterology-native-resume", out var reason);
            Assert.That(migrated, Is.Not.Null, reason);
            var condition = migrated.monsterContinuity.Records.Single();
            Assert.That(condition.AssignmentId, Is.EqualTo(historical.AssignmentId));
            Assert.That(condition.Health, Is.EqualTo(historical.Health));
            Assert.That(condition.RevivalRequired, Is.EqualTo(historical.RevivalRequired));
            Assert.That(condition.Investment.BaseMana, Is.Null);
            byte[] published = File.ReadAllBytes(f.ActivePath);
            Assert.That(Encoding.UTF8.GetString(published), Does.Contain("\"schemaVersion\":23,"));
            Assert.That(Open().LoadOrCreate("monsterology-native-reopen", out reason), Is.Not.Null, reason);
            CollectionAssert.AreEqual(published, File.ReadAllBytes(f.ActivePath));
        }

        [Test]
        public void MonsterologyAdvancementWaitsForItsCapturedDebitObligation()
        {
            var h = new Harness(starterRoute: true, traps: true, monsterology: true);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            using var scope = new RootScope(h);
            int wall = 100;
            scope.Pulse(wall);
            Assert.That(h.Current.livingDungeon.Parties, Is.Empty);
            var draft = NewMonsterologyDraft(h.Service, h.Current);
            var upgrade = MonsterologyAdvance(h.Current, 3);
            Assert.That(h.Service.AcceptMonsterDraft(h.Current, draft, upgrade, out string reason), Is.True, reason);
            TransactionalRoomConstructionTests.Flush(draft);
            var purchase = new GateEvaluationInput(RestrictedActionType.Purchase, true, false);
            long arrival = h.Current.livingDungeon.Scheduler.NextOpportunityTime.Value;
            wall += (int)Math.Ceiling(arrival / (double)h.Inputs.TwoFloor.UnitsPerSecond);
            h.Wall.Seconds = wall;
            var original = MonsterologyOwnedBytes(h.F);
            Dictionary<string, byte[]> afterBarrier = null;
            var barrier = h.Service.BeforeForegroundAction;
            h.Service.BeforeForegroundAction = () =>
            {
                bool flushed = barrier();
                afterBarrier = MonsterologyOwnedBytes(h.F);
                return flushed;
            };
            try
            {
                var rejected = h.Service.CommitDungeonDraft(h.Current, draft, purchase);
                Assert.That(rejected.IsSuccess, Is.False);
                Assert.That(rejected.Reason, Is.EqualTo(MonsterCapturedObligations.Blocked));
            }
            finally { h.Service.BeforeForegroundAction = barrier; }
            Assert.That(h.Current.livingDungeon.Parties.Count, Is.EqualTo(1));
            Assert.That(afterBarrier[h.Service.SavePath].SequenceEqual(original[h.Service.SavePath]), Is.False);
            foreach (var file in original.Where(item => item.Key != h.Service.SavePath))
                CollectionAssert.AreEqual(file.Value, afterBarrier[file.Key], file.Key);
            Assert.That(draft.AcknowledgedSequence, Is.EqualTo(1));
            AssertMonsterologyOwnedBytes(h.F, afterBarrier);

            while ((h.Current.livingDungeon.Parties.Count != 0 || !RunHistoryState.HasCompletedAdventurerRun(h.Current.runHistory)) && wall < 330)
                scope.Pulse(++wall);
            Assert.That(h.Current.livingDungeon.Parties.Count, Is.Zero);
            Assert.That(RunHistoryState.HasCompletedAdventurerRun(h.Current.runHistory), Is.True);
            var published = h.Service.CommitDungeonDraft(h.Current, draft, purchase);
            Assert.That(published.IsSuccess, Is.True, published.Reason);
            var advanced = published.RuntimeProjection.monsterContinuity.Records.Single();
            Assert.That(advanced.AssignmentId, Is.EqualTo(upgrade.AssignmentId));
            Assert.That(advanced.Level, Is.EqualTo(3));
            CollectionAssert.AreEqual(new[] { 2d, 3d }, advanced.Investment.MarginalMana);
        }

        [Test]
        public void ImmediateMonsterAdvancementRevalidatesQuoteAndPublishesAtomically()
        {
            var f = MonsterologyStarterRoom();
            PhaseSixA4Tests.AddContent(f, 0, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId);
            var authored = WithActiveMana(f, traps: true, monsterology: true);
            var service = OpenMonsterology(f, authored);
            var live = service.LoadOrCreate("monsterology-immediate", out var reason);
            Assert.That(live, Is.Not.Null, reason);
            var advance = MonsterologyAdvance(live, 2);
            var quote = service.PreviewImmediateMonsterAdvancement(live, advance);
            Assert.That(quote.IsAffordable, Is.True, quote.Reason);
            Assert.That(quote.MonsterProgressionCost, Is.EqualTo(2));
            var draft = NewMonsterologyDraft(service, live);
            Assert.That(service.AcceptMonsterDraft(live, draft, advance, out reason), Is.True, reason);
            TransactionalRoomConstructionTests.Flush(draft);
            Reject("ui.dungeon.monster.finish_edit");
            Assert.That(draft.AcknowledgedSequence, Is.EqualTo(1));
            Assert.That(draft.Discard(), Is.True);
            Reject("ui.dungeon.monster.quote_changed", reserve: quote.RequiredReserveAfter + 1);
            Reject("gate.error.offline_required", online: false);
            byte[] predecessor = f.FileSystem.ReadAllBytes(service.SavePath);
            f.FileSystem.EnableTargetedFailure(Faults.OperationType.Write,
                paths => paths[0].EndsWith(".candidate", StringComparison.Ordinal), 1, false);
            var failed = Purchase(quote.RequiredReserveAfter);
            Assert.That(failed.IsSuccess, Is.False);
            Assert.That(failed.Reason, Is.EqualTo(DetachedCanonicalWriteAuthority.AtomicSaveFailedReason));
            CollectionAssert.AreEqual(predecessor, f.FileSystem.ReadAllBytes(service.SavePath));
            CollectionAssert.AreEqual(predecessor, service.CanonicalSession.GetCurrentBytes());
            string rollback = f.FileSystem.Paths.Single(path => path != service.SavePath);
            Assert.That(rollback, Does.EndWith(".rollback"));
            CollectionAssert.AreEqual(predecessor, f.FileSystem.ReadAllBytes(rollback));
            Assert.That(service.CreateDungeonDraftStore().Read(), Is.Null);
            f.FileSystem.DisableFailure();

            double wallet = live.structureRuntime.ManaReserve;
            var persisted = Purchase(quote.RequiredReserveAfter);
            Assert.That(persisted.IsSuccess, Is.True, persisted.Reason);
            live = persisted.RuntimeProjection;
            Assert.That(live.structureRuntime.ManaReserve, Is.EqualTo(wallet - 2));
            Assert.That(service.CreateDungeonDraftStore().Read(), Is.Null);
            Reject(TransactionalDungeonDraft.StaleReason);
            byte[] published = f.FileSystem.ReadAllBytes(service.SavePath);
            var reopened = OpenMonsterology(f, authored).LoadOrCreate("monsterology-immediate-reopen", out reason);
            Assert.That(reopened, Is.Not.Null, reason);
            var record = reopened.monsterContinuity.Records.Single();
            Assert.That(record.AssignmentId, Is.EqualTo(advance.AssignmentId));
            Assert.That(record.Level, Is.EqualTo(2));
            Assert.That(record.Health, Is.EqualTo(9));
            Assert.That(record.Investment.BaseMana, Is.Null);
            CollectionAssert.AreEqual(new[] { 2d }, record.Investment.MarginalMana);
            CollectionAssert.AreEqual(published, f.FileSystem.ReadAllBytes(service.SavePath));

            DetachedCanonicalWriteResult Purchase(long reserve, bool online = true) =>
                service.AdvanceMonsterImmediately(live, advance, quote.MonsterProgressionCost, reserve,
                    () => new GateEvaluationInput(RestrictedActionType.Purchase, online, false));
            void Reject(string expected, long? reserve = null, bool online = true)
            {
                var original = MonsterologyOwnedBytes(f);
                var rejected = Purchase(reserve ?? quote.RequiredReserveAfter, online);
                Assert.That(rejected.IsSuccess, Is.False);
                Assert.That(rejected.Reason, Is.EqualTo(expected));
                AssertMonsterologyOwnedBytes(f, original);
            }
        }

        [Test]
        public void ImmediateMonsterAdvancementRechecksCapturedObligationAtForegroundBarrier()
        {
            var h = new Harness(starterRoute: true, traps: true, monsterology: true);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            using var scope = new RootScope(h);
            scope.Pulse(100);
            var advance = MonsterologyAdvance(h.Current, 3);
            var quote = h.Service.PreviewImmediateMonsterAdvancement(h.Current, advance);
            Assert.That(quote.IsAffordable, Is.True, quote.Reason);
            long arrival = h.Current.livingDungeon.Scheduler.NextOpportunityTime.Value;
            h.Wall.Seconds = 100 + (int)Math.Ceiling(arrival / (double)h.Inputs.TwoFloor.UnitsPerSecond);
            Dictionary<string, byte[]> afterBarrier = null;
            var barrier = h.Service.BeforeForegroundAction;
            h.Service.BeforeForegroundAction = () =>
            {
                bool flushed = barrier();
                afterBarrier = MonsterologyOwnedBytes(h.F);
                return flushed;
            };
            try
            {
                var rejected = h.Service.AdvanceMonsterImmediately(h.Current, advance, quote.MonsterProgressionCost,
                    quote.RequiredReserveAfter, () => new GateEvaluationInput(RestrictedActionType.Purchase, true, false));
                Assert.That(rejected.IsSuccess, Is.False);
                Assert.That(rejected.Reason, Is.EqualTo(MonsterCapturedObligations.Blocked));
            }
            finally { h.Service.BeforeForegroundAction = barrier; }
            Assert.That(h.Current.livingDungeon.Parties.Count, Is.EqualTo(1));
            Assert.That(h.Current.monsterContinuity.Records.Single().Level, Is.EqualTo(advance.ExpectedLevel));
            Assert.That(h.Service.CreateDungeonDraftStore().Read(), Is.Null);
            AssertMonsterologyOwnedBytes(h.F, afterBarrier);
        }

        [Test]
        public void MonsterologyAuthenticatesAZeroDebitAfterAFormerlyDefeatedDefenderAdvances()
        {
            var profile = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile;
            var f = Fixture.Create("\"lastSavedUtcUnix\":100", workloadProfile: profile, productionTrapRules: true);
            f.Accept(f.Execute(DetachedCanonicalMutationRequest.Place(
                MvpDungeonPlacementIds.RoomCategoryId, MvpDungeonPlacementIds.BasicRoomOptionId)));
            PhaseSixA4Tests.AddContent(f, 0, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId);
            PhaseSixA4Tests.AddContent(f, 0, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.HiddenCacheOptionId);
            CombatC2Tests.SetState(f, hp: 0, revival: true, mana: 0);
            var h = new Harness(traps: true, monsterology: true, preparedFixture: f);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            int wall = 100;
            while (h.Current.livingDungeon.Parties.Count == 0 && wall < 250) Pulse(++wall);
            Assert.That(h.Current.livingDungeon.Parties.Count, Is.EqualTo(1));
            Assert.That(h.Current.monsterContinuity.Records.Single().Health, Is.Zero);
            var visit = h.Current.livingDungeon.Parties.Single();
            var funded = h.Service.SetQaMana(h.Current, true);
            Assert.That(funded.IsSuccess, Is.True, funded.Reason);
            Assert.That(h.Current.monsterContinuity.Records.Single().Health, Is.Zero, "An occupied floor cannot recover.");

            var floor = h.Current.validatedCanonicalSpatialState.Floors.Single();
            var assignment = floor.RoomContents.Assignments.Single(item => item.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId);
            var draft = TransactionalDungeonDraft.Create(h.Current.validatedCanonicalSpatialState,
                h.Service.DungeonDraftContext, h.Service.CreateDungeonDraftStore());
            var upgrade = new MonsterDraftIntent { Operation = MonsterDraftOperation.Advance, FloorId = floor.FloorInstanceId,
                RoomId = assignment.RoomInstanceId, AssignmentId = assignment.AssignmentId, ExpectedOptionId = assignment.OptionId,
                ExpectedLevel = 1, TargetLevel = 3 };
            Assert.That(h.Service.AcceptMonsterDraft(h.Current, draft, upgrade, out var reason), Is.True, reason);
            TransactionalRoomConstructionTests.Flush(draft);
            var advanced = h.Service.CommitDungeonDraft(h.Current, draft, new GateEvaluationInput(RestrictedActionType.Purchase, true, false));
            Assert.That(advanced.IsSuccess, Is.True, advanced.Reason);
            Assert.That(h.Current.monsterContinuity.Records.Single().RevivalRequired, Is.True);
            Assert.That(h.Current.livingDungeon.Parties.Single().CheckpointIdentity, Is.EqualTo(visit.CheckpointIdentity));

            while (!RunHistoryState.HasCompletedAdventurerRun(h.Current.runHistory) && wall < 330) Pulse(++wall);
            var outcome = h.Current.runHistory.LatestOutcome;
            Assert.That(outcome?.CombatExecutable, Is.EqualTo(ActualLevelCombatRules.Executable));
            var debit = outcome.CombatMonsters.Single(monster => monster.AssignmentId == assignment.AssignmentId);
            Assert.That(debit.InitialHealth, Is.Zero);
            Assert.That(debit.Health, Is.Zero);
            var retained = h.Current.monsterContinuity.Records.Single();
            Assert.That(retained.AssignmentId, Is.EqualTo(assignment.AssignmentId));
            Assert.That(retained.Level, Is.EqualTo(3));
            CollectionAssert.AreEqual(new[] { 2d, 3d }, retained.Investment.MarginalMana);

            void Pulse(int seconds)
            {
                h.Wall.Seconds = seconds;
                var published = h.Service.AdvanceForeground(h.Current, h.Time.CaptureForegroundObservation(h.Service.CanonicalSession),
                    h.Inputs.Bootstrap.tickSeconds, (_, __) => { });
                Assert.That(published.IsSuccess, Is.True, published.Reason);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MonsterologyProductionCombatDispatchesAndSettlesActualManaOnce(bool automatic)
        {
            var h = new Harness(starterRoute: true, traps: true, monsterology: true);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            var floor = h.Current.validatedCanonicalSpatialState.Floors.Single();
            var placement = floor.RoomContents.Assignments.Single(item => item.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId);
            var draft = TransactionalDungeonDraft.Create(h.Current.validatedCanonicalSpatialState,
                h.Service.DungeonDraftContext, h.Service.CreateDungeonDraftStore());
            var level = new MonsterDraftIntent { Operation = MonsterDraftOperation.Advance, AssignmentId = placement.AssignmentId,
                FloorId = floor.FloorInstanceId, RoomId = placement.RoomInstanceId, ExpectedLevel = 1, TargetLevel = 5,
                ExpectedOptionId = placement.OptionId };
            Assert.That(h.Service.AcceptMonsterDraft(h.Current, draft, level, out string rejected), Is.True, rejected);
            TransactionalRoomConstructionTests.Flush(draft);
            var advancement = h.Service.CommitDungeonDraft(h.Current, draft, new GateEvaluationInput(RestrictedActionType.Purchase, true, false));
            Assert.That(advancement.IsSuccess, Is.True, advancement.Reason);
            Assert.That(h.Current.monsterContinuity.Records.Single().Level, Is.EqualTo(5));
            Assert.That(h.Current.monsterContinuity.Records.Single().Investment.BaseMana, Is.Null);
            using var scope = new RootScope(h);
            double recoveryExpense, trapExpense;
            if (automatic)
            {
                for (int wall = 110; wall <= 330 && !RunHistoryState.HasCompletedAdventurerRun(h.Current.runHistory); wall += 10)
                    scope.Pulse(wall);
                Assert.That(RunHistoryState.HasCompletedAdventurerRun(h.Current.runHistory), Is.True,
                    $"{scope.Root.ForegroundActivity?.StateKey}: accepted {h.Current.livingDungeon.Scheduler?.AcceptedThrough}, " +
                    $"opportunity {h.Current.livingDungeon.Scheduler?.LastOpportunityTime}, parties {h.Current.livingDungeon.Parties.Count}");
                recoveryExpense = scope.Root.LatestMonsterRecoveryMana;
                trapExpense = scope.Root.LatestTrapRestorationMana;
            }
            else
            {
                var result = h.Service.CommitPhaseFiveBRun(h.Current, new RunSimulationService(h.Inputs.Configuration, h.Inputs.Loot),
                    RunPostureResolver.BalancedId);
                Assert.That(result.IsSuccess, Is.True, result.Reason);
                recoveryExpense = result.RecoveryManaSpent;
                trapExpense = result.TrapRestorationManaSpent;
            }
            var outcome = h.Current.runHistory.LatestOutcome;
            Assert.That(outcome?.CombatExecutable, Is.EqualTo(ActualLevelCombatRules.Executable));
            var captured = outcome.CombatMonsters.Single(item => item.AssignmentId == placement.AssignmentId);
            Assert.That(captured.MaxHealth, Is.EqualTo(11));
            Assert.That(captured.InitialHealth, Is.EqualTo(11));
            Assert.That(outcome.ActiveMana?.Credited, Is.Positive);
            Assert.That(outcome.ActiveMana.AdventurerSpillMana, Is.Positive);
            Assert.That(outcome.CombatEvents.Any(item => item.TypedAttack != null), Is.True);
            Assert.That(h.Current.runHistory.RecentOutcomes.Count(item => item.RunId == outcome.RunId), Is.EqualTo(1));
            var report = outcome.ActiveMana;
            TestContext.WriteLine(FormattableString.Invariant($"{outcome.RunId} actual combat work {outcome.CombatWork}, HP loss {captured.InitialHealth - captured.Health}, adventurer deaths {outcome.Party.Members.Count(member => !member.IsActive)}, gross mana {report.DamageMana + report.DeathMana:R}, credited {report.Credited:R}, recovery {recoveryExpense:R}, trap restoration {trapExpense:R}, net active mana {report.Credited - recoveryExpense - trapExpense:R}"));
            byte[] bytes = h.Service.CanonicalSession.GetCurrentBytes();
            var reopened = h.Service.LoadOrCreate("monsterology-run", out string reason);
            Assert.That(reopened, Is.Not.Null, reason);
            Assert.That(reopened.structureRuntime.ManaReserve, Is.EqualTo(h.Current.structureRuntime.ManaReserve));
            CollectionAssert.AreEqual(bytes, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
        }

        private static byte[] RevivalConfiguration(bool totalMana)
        {
            var production = File.ReadAllBytes("Assets/_Project/Resources/revival_restoration.json");
            return totalMana ? Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(production)
                .Replace("usable_mana_only", "total_remaining_mana")) : production;
        }

        private static Fixture RevivalStarterRoom(bool trap = false)
        {
            var fixture = MonsterologyStarterRoom();
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.SkeletonOptionId);
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.SkeletonOptionId);
            if (trap) PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SnareTrapOptionId);
            return fixture;
        }

        [Test]
        public void RevivalRestorationBindsFundingAndRefusesOldSchemaTwentyThreeExactly()
        {
            var fixture = RevivalStarterRoom();
            var previous = WithActiveMana(fixture, traps: true, monsterology: true);
            Assert.That(OpenMonsterology(fixture, previous).LoadOrCreate("revival-old-schema23", out var banner), Is.Not.Null, banner);
            var original = MonsterologyOwnedBytes(fixture);
            var usable = WithActiveMana(fixture, traps: true, monsterology: true, revival: RevivalConfiguration(false));
            var total = WithActiveMana(fixture, traps: true, monsterology: true, revival: RevivalConfiguration(true));
            Assert.That(usable.Identity.PriorMonsterInvestmentDigest, Is.EqualTo(previous.Identity.Digest));
            Assert.That(usable.Identity.Digest, Is.Not.EqualTo(previous.Identity.Digest));
            Assert.That(total.Identity.Digest, Is.Not.EqualTo(usable.Identity.Digest));
            Assert.That(usable.Monsters.OptionalFunding, Is.EqualTo(OptionalRevivalFunding.UsableManaOnly));
            Assert.That(total.Monsters.OptionalFunding, Is.EqualTo(OptionalRevivalFunding.TotalRemainingMana));
            foreach (string malformed in new[] { "{}", "{\"FormatVersion\":1,\"OptionalFunding\":0}",
                "{\"FormatVersion\":1,\"OptionalFunding\":\"unprotected_mana\"}",
                "{\"FormatVersion\":2,\"OptionalFunding\":\"usable_mana_only\"}" })
                Assert.Throws<ArgumentException>(() => WithActiveMana(fixture, traps: true, monsterology: true,
                    revival: Encoding.UTF8.GetBytes(malformed)));
            Assert.That(OpenMonsterology(fixture, usable).LoadOrCreate("revival-obsolete-schema23", out banner), Is.Null);
            Assert.That(banner, Is.EqualTo("ui.save.obsolete_development_version"));
            AssertMonsterologyOwnedBytes(fixture, original);
            TestContext.WriteLine($"Recovery contexts old {previous.Identity.Digest} usable {usable.Identity.Digest} total {total.Identity.Digest}");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RevivalRestorationPrioritizesFunctionalHealthThenAppliesConfiguredFunding(bool totalMana)
        {
            var fixture = RevivalStarterRoom();
            var inputs = WithActiveMana(fixture, traps: true, monsterology: true, revival: RevivalConfiguration(totalMana));
            var live = OpenMonsterology(fixture, inputs).LoadOrCreate("revival-order", out var banner);
            Assert.That(live, Is.Not.Null, banner);
            var spatial = live.validatedCanonicalSpatialState;
            var defeated = live.monsterContinuity.Copy();
            var vacant = new HashSet<string>(StringComparer.Ordinal);
            foreach (var individual in defeated.Records)
            {
                Assert.That(inputs.Monsters.MaximumHealth(MvpDungeonPlacementIds.SkeletonOptionId, individual), Is.EqualTo(10));
                individual.Health = 0; individual.RevivalRequired = true;
            }
            Assert.That(MonsterContinuity.RequiredReserve(spatial, inputs.Monsters, defeated), Is.EqualTo(14));

            var once = defeated.Copy();
            var functional = Restore(once, 14);
            Assert.That(functional.MandatoryHealing, Is.EqualTo(14));
            Assert.That(functional.OptionalHealing, Is.Zero);
            Assert.That(functional.Wallet, Is.Zero);
            CollectionAssert.AreEqual(new[] { 7, 7 }, once.Records.Select(row => row.Health));
            Assert.That(once.Records.All(row => !row.RevivalRequired && row.AwaitingFullRestoration), Is.True);

            var split = defeated.Copy();
            var partial = Restore(split, 6.5);
            Assert.That(partial.Wallet, Is.EqualTo(.5));
            Assert.That(split.Records.First(row => row.Health == 6).RevivalRequired, Is.True);
            var completed = Restore(split, partial.Wallet + 7.5);
            Assert.That(partial.MandatoryHealing + completed.MandatoryHealing, Is.EqualTo(functional.MandatoryHealing));
            Assert.That(completed.Wallet, Is.EqualTo(functional.Wallet));
            CollectionAssert.AreEqual(once.Records.Select(row => row.Health), split.Records.Select(row => row.Health));
            Assert.That(split.Records.All(row => row.AwaitingFullRestoration), Is.True);

            var topUp = Restore(once, 17.5);
            Assert.That(topUp.MandatoryHealing, Is.Zero);
            Assert.That(topUp.OptionalHealing, Is.EqualTo(totalMana ? 6 : 3));
            Assert.That(topUp.Wallet, Is.EqualTo(totalMana ? 11.5 : 14.5));
            Assert.That(once.Records.Count(row => row.AwaitingFullRestoration), Is.EqualTo(totalMana ? 0 : 1));
            Assert.That(MonsterContinuity.RequiredReserve(spatial, inputs.Monsters, once), Is.EqualTo(14));

            DungeonRestorationResult Restore(MonsterContinuityState value, double wallet) =>
                MonsterContinuity.RestoreVacant(value, spatial, inputs.Monsters, wallet, vacant,
                    inputs.TrapRestoration, live.trapApparatus, live.corridorContent);
        }

        [Test]
        public void RevivalRestorationHonorsSurvivorsTrapsAndVacancyAheadOfOptionalHealing()
        {
            var fixture = RevivalStarterRoom(trap: true);
            var inputs = WithActiveMana(fixture, traps: true, monsterology: true, revival: RevivalConfiguration(true));
            var live = OpenMonsterology(fixture, inputs).LoadOrCreate("revival-pending-trap", out var banner);
            Assert.That(live, Is.Not.Null, banner);
            var spatial = live.validatedCanonicalSpatialState;
            var floor = spatial.Floors.Single();
            var trap = floor.RoomContents.Assignments.Single(row => row.CategoryId == MvpDungeonPlacementIds.TrapCategoryId);
            Assert.That(inputs.TrapRestoration.TryRule(trap.OptionId, out var rules), Is.True);
            var spentTrap = live.trapApparatus.SetReady(trap.AssignmentId, false);
            var empty = new HashSet<string>(StringComparer.Ordinal);
            var state = live.monsterContinuity.Copy();
            state.Records[0].Health = 0; state.Records[0].RevivalRequired = true;
            state.Records[1].Health = 5;
            var survivor = Restore(1.5, empty);
            Assert.That(survivor.MandatoryHealing, Is.EqualTo(1));
            Assert.That(state.Records[0].Health, Is.Zero);
            Assert.That(state.Records[1].Health, Is.EqualTo(6));
            Assert.That(survivor.OptionalHealing, Is.Zero);

            state.Records[0].Health = 7; state.Records[0].RevivalRequired = false; state.Records[0].AwaitingFullRestoration = true;
            state.Records[1].Health = 7;
            var underfunded = Restore(14 + rules.Cost - .5, empty);
            Assert.That(underfunded.TrapRestoration, Is.Zero);
            Assert.That(underfunded.OptionalHealing, Is.Zero);
            Assert.That(state.Records[0].Health, Is.EqualTo(7));
            var occupied = Restore(14 + rules.Cost, new HashSet<string> { floor.FloorInstanceId });
            Assert.That(occupied.Wallet, Is.EqualTo(14 + rules.Cost));
            Assert.That(occupied.Traps.IsReady(trap.AssignmentId), Is.False);
            var active = floor.ActivationState;
            floor.ActivationState = FloorActivationState.Inactive;
            var inactive = Restore(14 + rules.Cost, empty);
            Assert.That(inactive.Wallet, Is.EqualTo(14 + rules.Cost));
            Assert.That(inactive.Traps.IsReady(trap.AssignmentId), Is.False);
            floor.ActivationState = active;
            var restored = Restore(14 + rules.Cost, empty);
            Assert.That(restored.Traps.IsReady(trap.AssignmentId), Is.True);
            Assert.That(restored.TrapRestoration, Is.EqualTo(rules.Cost));
            Assert.That(restored.OptionalHealing, Is.EqualTo(3));
            Assert.That(restored.Wallet, Is.EqualTo(11));

            DungeonRestorationResult Restore(double wallet, ISet<string> occupiedFloors) =>
                MonsterContinuity.RestoreVacant(state, spatial, inputs.Monsters, wallet, occupiedFloors,
                    inputs.TrapRestoration, spentTrap, live.corridorContent);
        }

        [Test]
        public void RevivalRestorationPublishesPartialReadinessAndOptionalHealingAtomically()
        {
            var fixture = RevivalStarterRoom();
            var inputs = WithActiveMana(fixture, traps: true, monsterology: true, revival: RevivalConfiguration(false));
            var service = OpenMonsterology(fixture, inputs);
            var live = service.LoadOrCreate("revival-atomic", out var banner);
            Assert.That(live, Is.Not.Null, banner);
            var defeated = live.monsterContinuity.Copy();
            foreach (var row in defeated.Records) { row.Health = 0; row.RevivalRequired = true; }
            var prepared = service.CanonicalSession.PrepareLiveReplacement(
                DetachedRecognizedSaveStateSnapshot.CaptureWithMana(live, 0, fixture.Profile),
                live.validatedCanonicalSpatialState, monsterContinuity: defeated);
            Assert.That(prepared.IsSuccess, Is.True, prepared.Reason);
            fixture.FileSystem.Seed(fixture.ActivePath, prepared.Update.GetBytes());
            Reopen();
            live.structureRuntime.ManaReserve = 6.5;
            Assert.That(service.Save(live, SaveReason.StateChange), Is.True);
            Reopen();
            CollectionAssert.AreEquivalent(new[] { 0, 6 }, live.monsterContinuity.Records.Select(row => row.Health));
            Assert.That(live.structureRuntime.ManaReserve, Is.EqualTo(.5));

            byte[] predecessor = service.CanonicalSession.GetCurrentBytes();
            fixture.FileSystem.EnableTargetedFailure(Faults.OperationType.Write,
                paths => paths[0].EndsWith(".candidate", StringComparison.Ordinal), 1, false);
            live.structureRuntime.ManaReserve = 8;
            Assert.That(service.Save(live, SaveReason.StateChange), Is.False);
            CollectionAssert.AreEqual(predecessor, fixture.FileSystem.ReadAllBytes(fixture.ActivePath));
            CollectionAssert.AreEqual(predecessor, service.CanonicalSession.GetCurrentBytes());
            fixture.FileSystem.DisableFailure();
            Assert.That(service.Save(live, SaveReason.StateChange), Is.True);
            Reopen();
            Assert.That(live.structureRuntime.ManaReserve, Is.Zero);
            CollectionAssert.AreEqual(new[] { 7, 7 }, live.monsterContinuity.Records.Select(row => row.Health));
            Assert.That(live.monsterContinuity.Records.All(row => row.AwaitingFullRestoration), Is.True);

            live.structureRuntime.ManaReserve = 16.5;
            Assert.That(service.Save(live, SaveReason.StateChange), Is.True);
            Reopen();
            Assert.That(live.structureRuntime.ManaReserve, Is.EqualTo(14.5));
            CollectionAssert.AreEquivalent(new[] { 7, 9 }, live.monsterContinuity.Records.Select(row => row.Health));
            byte[] partial = service.CanonicalSession.GetCurrentBytes();
            Assert.That(service.Save(live, SaveReason.StateChange), Is.True);
            CollectionAssert.AreEqual(partial, service.CanonicalSession.GetCurrentBytes());

            void Reopen()
            {
                byte[] durable = fixture.FileSystem.ReadAllBytes(fixture.ActivePath);
                live = service.LoadOrCreate("revival-atomic-reopen", out string reason);
                Assert.That(live, Is.Not.Null, reason);
                CollectionAssert.AreEqual(durable, service.CanonicalSession.GetCurrentBytes());
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RevivalRestorationPreservesEligibilityThroughAdvancementMoveAndCustody(bool replace)
        {
            var fixture = MonsterologyStarterRoom();
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.SkeletonOptionId);
            var inputs = WithActiveMana(fixture, traps: true, monsterology: true, revival: RevivalConfiguration(false));
            var service = OpenMonsterology(fixture, inputs);
            service.ConfigureStructuralRemovalPolicy(fixture.RemovalPolicy);
            var live = service.LoadOrCreate("revival-lifecycle", out var banner);
            Assert.That(live, Is.Not.Null, banner);
            var original = live.monsterContinuity.Records.Single();
            var floor = live.validatedCanonicalSpatialState.Floors.Single();
            var room = floor.Layout.Rooms.Single();
            var placement = floor.RoomContents.Assignments.Single();
            SeedAwaiting(7, 10);

            var advance = MonsterologyAdvance(live, 2);
            var quote = service.PreviewImmediateMonsterAdvancement(live, advance);
            Assert.That(quote.IsAffordable, Is.True, quote.Reason);
            Accept(service.AdvanceMonsterImmediately(live, advance, quote.MonsterProgressionCost,
                quote.RequiredReserveAfter, () => new GateEvaluationInput(RestrictedActionType.Purchase, true, false)));
            Check(8);
            Assert.That(live.monsterContinuity.Records.Single().Level, Is.EqualTo(2));

            var move = NewMonsterologyDraft(service, live);
            var order = service.DungeonDraftContext.ContentIntent(DungeonDraftContentOperation.Reposition,
                floor.FloorInstanceId, room.RoomInstanceId, placement.AssignmentId);
            order.RoomLocalPosition = new TileCoordinate(2, 1);
            Assert.That(move.ChangeContent(order), Is.True, move.Reason);
            TransactionalRoomConstructionTests.Flush(move);
            Accept(service.CommitDungeonDraft(live, move));
            Check(8);

            Accept(service.ExecuteCanonicalMutation(live,
                DetachedCanonicalMutationRequest.Unassign(placement.AssignmentId, floor.FloorInstanceId)));
            Check(8);
            Assert.That(live.validatedCanonicalSpatialState.LifecycleAndOwnership.ReturnedContents.Single().AssignmentId,
                Is.EqualTo(placement.AssignmentId));
            var held = live.monsterContinuity.Copy();
            var vacancy = MonsterContinuity.RestoreVacant(held, live.validatedCanonicalSpatialState, inputs.Monsters, 100,
                new HashSet<string>(), inputs.TrapRestoration, live.trapApparatus, live.corridorContent);
            Assert.That(vacancy.Wallet, Is.EqualTo(100));
            Assert.That(held.Records.Single().AwaitingFullRestoration, Is.True);
            Accept(service.ExecuteCanonicalMutation(live, DetachedCanonicalMutationRequest.Redeploy(
                placement.AssignmentId, room.RoomInstanceId, floor.FloorInstanceId, new TileCoordinate(2, 1))));
            Check(8);
            SeedAwaiting(8, 100);

            var final = NewMonsterologyDraft(service, live);
            var retirement = new MonsterDraftIntent { Operation = replace ? MonsterDraftOperation.Replace : MonsterDraftOperation.Retire,
                AssignmentId = placement.AssignmentId, ExpectedOptionId = placement.OptionId, ExpectedLevel = 2,
                FloorId = floor.FloorInstanceId, RoomId = room.RoomInstanceId };
            if (replace)
            {
                retirement.NewOptionId = MvpDungeonPlacementIds.GoblinOptionId;
                retirement.TargetLevel = 1;
                retirement.Position = new TileCoordinate(2, 1);
            }
            Assert.That(service.AcceptMonsterDraft(live, final, retirement, out var reason), Is.True, reason);
            TransactionalRoomConstructionTests.Flush(final);
            Accept(service.CommitDungeonDraft(live, final, new GateEvaluationInput(RestrictedActionType.Purchase, true, false)));
            Assert.That(live.monsterContinuity.Records.Any(row => row.AssignmentId == placement.AssignmentId), Is.False);
            if (replace)
            {
                var independent = live.monsterContinuity.Records.Single();
                Assert.That(independent.Health, Is.EqualTo(8));
                Assert.That(independent.AwaitingFullRestoration, Is.False);
                Assert.That(independent.Investment.BaseMana, Is.EqualTo(20));
            }
            else Assert.That(live.monsterContinuity.Records, Is.Empty);

            void Accept(DetachedCanonicalWriteResult result)
            {
                Assert.That(result.IsSuccess, Is.True, result.Reason);
                live = result.RuntimeProjection;
            }
            void Check(int health)
            {
                var individual = live.monsterContinuity.Records.Single();
                Assert.That(individual.AssignmentId, Is.EqualTo(original.AssignmentId));
                Assert.That(individual.Health, Is.EqualTo(health));
                Assert.That(individual.AwaitingFullRestoration, Is.True);
            }
            void SeedAwaiting(int health, double wallet)
            {
                var copy = live.monsterContinuity.Copy();
                var individual = copy.Records.Single();
                individual.Health = health; individual.AwaitingFullRestoration = true;
                var staged = service.CanonicalSession.PrepareLiveReplacement(
                    DetachedRecognizedSaveStateSnapshot.CaptureWithMana(live, wallet, fixture.Profile),
                    live.validatedCanonicalSpatialState, monsterContinuity: copy);
                Assert.That(staged.IsSuccess, Is.True, staged.Reason);
                fixture.FileSystem.Seed(fixture.ActivePath, staged.Update.GetBytes());
                live = service.LoadOrCreate("revival-lifecycle", out var reason);
                Assert.That(live, Is.Not.Null, reason);
            }
        }

        [Test]
        public void RevivalRestorationUsesLaterPassiveManaAtForegroundBoundaries()
        {
            var h = new Harness(traps: true, monsterology: true, preparedFixture: RevivalStarterRoom(), revival: RevivalConfiguration(false));
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            var pending = h.Current.monsterContinuity.Copy();
            foreach (var row in pending.Records) { row.Health = 7; row.AwaitingFullRestoration = true; }
            var seeded = h.Service.CanonicalSession.PrepareLiveReplacement(
                DetachedRecognizedSaveStateSnapshot.CaptureWithMana(h.Current, 14, h.F.Profile),
                h.Current.validatedCanonicalSpatialState, monsterContinuity: pending);
            Assert.That(seeded.IsSuccess, Is.True, seeded.Reason);
            h.F.FileSystem.Seed(h.F.ActivePath, seeded.Update.GetBytes());
            h.Current = h.Service.LoadOrCreate("revival-passive", out var banner);
            Assert.That(h.Current, Is.Not.Null, banner);
            h.Time.AttachSave(h.Current);
            using var scope = new RootScope(h);
            scope.Pulse(100);
            Assert.That(h.Current.monsterContinuity.Records.All(row => row.AwaitingFullRestoration), Is.True);
            for (int wall = 110; wall <= 300 && h.Current.monsterContinuity.Records.Any(row => row.AwaitingFullRestoration); wall += 10)
                scope.Pulse(wall);
            Assert.That(h.Current.monsterContinuity.Records.All(row => row.Health == 10 && !row.AwaitingFullRestoration), Is.True);
            Assert.That(h.Current.structureRuntime.ManaReserve, Is.GreaterThanOrEqualTo(14));
            Assert.That(h.Current.livingDungeon.Parties, Is.Empty);
        }

        [Test]
        public void RevivalRestorationReconcilesAuthenticatedCombatAndReportsSplitOperatingCosts()
        {
            var fixture = RevivalStarterRoom(trap: true);
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.HiddenCacheOptionId);
            var h = new Harness(traps: true, monsterology: true, preparedFixture: fixture, revival: RevivalConfiguration(false));
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            var pending = h.Current.monsterContinuity.Copy();
            foreach (var row in pending.Records) { row.Health = 9; row.AwaitingFullRestoration = true; }
            var seeded = h.Service.CanonicalSession.PrepareLiveReplacement(
                DetachedRecognizedSaveStateSnapshot.CaptureWithMana(h.Current, 100, fixture.Profile),
                h.Current.validatedCanonicalSpatialState, monsterContinuity: pending);
            Assert.That(seeded.IsSuccess, Is.True, seeded.Reason);
            fixture.FileSystem.Seed(fixture.ActivePath, seeded.Update.GetBytes());
            h.Current = h.Service.LoadOrCreate("revival-combat", out var banner);
            Assert.That(h.Current, Is.Not.Null, banner);
            h.Time.AttachSave(h.Current);
            var result = h.Service.CommitPhaseFiveBRun(h.Current, new RunSimulationService(h.Inputs.Configuration, h.Inputs.Loot),
                RunPostureResolver.BalancedId);
            Assert.That(result.IsSuccess, Is.True, result.Reason);
            var outcome = h.Current.runHistory.LatestOutcome;
            Assert.That(outcome.CombatExecutable, Is.EqualTo(ActualLevelCombatRules.Executable));
            var survivors = outcome.CombatMonsters.Where(monster => monster.Health > 0).ToArray();
            foreach (var survivor in survivors)
                Assert.That(h.Current.monsterContinuity.Records.Single(row => row.AssignmentId == survivor.AssignmentId)
                    .AwaitingFullRestoration, Is.False);
            Assert.That(outcome.CombatEvents.Any(row => row.Kind == CombatC0EventKind.Attack), Is.True);
            var income = outcome.ActiveMana;
            TestContext.WriteLine(FormattableString.Invariant(
                $"gross active {income.DeathMana + income.DamageMana:R}, credited {income.Credited:R}, mandatory healing {result.MandatoryHealingManaSpent:R}, optional healing {result.OptionalHealingManaSpent:R}, traps {result.TrapRestorationManaSpent:R}, operating margin {income.Credited - result.RecoveryManaSpent - result.TrapRestorationManaSpent:R}"));
            // Model a later live condition at terminal settlement. The actual
            // executable captures 1 HP, so its authenticated debit is at most 1.
            // A retained individual can have recovered after relocating while
            // the visit remained settleable. Establish that state as a fixture.
            var retainedFixture = RevivalStarterRoom();
            PhaseSixA4Tests.AddContent(retainedFixture, 0, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.HiddenCacheOptionId);
            var retainedInputs = WithActiveMana(retainedFixture, traps: true, monsterology: true, revival: RevivalConfiguration(false));
            var retainedService = OpenMonsterology(retainedFixture, retainedInputs);
            var ready = retainedService.LoadOrCreate("revival-retained-visit", out var retainedReason);
            Assert.That(ready, Is.Not.Null, retainedReason);
            var admitted = ready.monsterContinuity.Copy();
            foreach (var row in admitted.Records) row.Health = 1;
            var candidate = retainedService.CanonicalSession.PrepareLiveReplacement(
                DetachedRecognizedSaveStateSnapshot.CaptureWithMana(ready, 0, retainedFixture.Profile),
                ready.validatedCanonicalSpatialState, monsterContinuity: admitted);
            Assert.That(candidate.IsSuccess, Is.True, candidate.Reason);
            var owned = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(candidate.Update.GetBytes(),
                ResearchContext(retainedFixture, retainedInputs));
            Assert.That(owned.CurrentTargetValidated, Is.True);
            Assert.That(CanonicalMvpRouteProjection.TryPublishValidated(owned, retainedFixture.Production, out var runData, out _), Is.True);
            var snapshot = ActiveFloorRunSnapshot.Create(owned, retainedFixture.Production, retainedInputs.Configuration,
                retainedFixture.Profile.Canonical, retainedInputs.Loot, null, runData, RunPostureResolver.BalancedId,
                retainedInputs.TrapPermission(owned.CompletedResearch), owned.MonsterContinuity);
            var actual = retainedInputs.Progression.Combat;
            snapshot.BindActiveMana(actual.Identity);
            var policy = retainedInputs.TwoFloor;
            var profile = policy.CreateProfile(retainedFixture.Profile.Canonical.ForSchema(13).Serialized);
            var execution = new RunSimulationService(retainedInputs.Configuration, retainedInputs.Loot)
                .AdmitActualCombat(1, snapshot, policy.Timing, actual, profile, policy.MaximumBoundaryEvents, out _);
            try
            {
                execution.PresentationSteps = new List<RunStep>();
                while (!execution.IsTerminal)
                {
                    long due = execution.NextDueTime().Value;
                    Assert.That(execution.AnnouncedTrap, Is.Null);
                    execution.AdvanceThrough(due, 1, execution.NextOrdinal);
                }
                var authentic = execution.TakeOutcome();
                var late = admitted.Copy();
                foreach (var row in late.Records) { row.Health = 9; row.AwaitingFullRestoration = true; }
                var settled = LivingDungeonForegroundReconciliation.Apply(execution, authentic, late, owned.State, retainedInputs.Monsters);
                var attacks = authentic.CombatEvents.Where(row => row.Kind == CombatC0EventKind.Attack).ToArray();
                int fighters = 0;
                foreach (var row in settled.Records)
                {
                    string actor = CombatC0Kernel.MonsterId(authentic.Party, row.AssignmentId);
                    bool fought = attacks.Any(attack => attack.ActorId == actor || attack.TargetId == actor);
                    if (fought)
                    {
                        fighters++;
                        Assert.That(row.Health, Is.InRange(8, 9));
                        Assert.That(row.RevivalRequired, Is.False);
                    }
                    Assert.That(row.AwaitingFullRestoration, Is.EqualTo(!fought));
                }
                Assert.That(fighters, Is.Positive);
                TestContext.WriteLine($"Authenticated surviving fighters {fighters}, retained capture work {authentic.CombatWork}");
            }
            finally { execution.Abandon(); }
        }

        public static void ExportStarterMonsterologyRevivalRetest()
        {
            string output = PhaseEightOwnerScenarioDestination();
            long wall = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var profile = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile;
            var fixture = Fixture.Create("\"lastSavedUtcUnix\":" + wall, workloadProfile: profile, productionTrapRules: true);
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Place(
                MvpDungeonPlacementIds.RoomCategoryId, MvpDungeonPlacementIds.BasicRoomOptionId)));
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.SkeletonOptionId);
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.SkeletonOptionId);
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SnareTrapOptionId);
            var h = new Harness(traps: true, monsterology: true, preparedFixture: fixture, startingWall: wall,
                revival: RevivalConfiguration(false));
            h.Start(); h.Accept(wall); h.Accept(wall); h.Accept(wall);
            var owned = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(h.Service.CanonicalSession.GetCurrentBytes(),
                ResearchContext(fixture, h.Inputs));
            var state = h.Current.monsterContinuity.Copy();
            foreach (var individual in state.Records) { individual.Health = 0; individual.RevivalRequired = true; }
            var trap = owned.State.Floors.Single().RoomContents.Assignments.Single(row => row.CategoryId == MvpDungeonPlacementIds.TrapCategoryId);
            var apparatus = h.Current.trapApparatus.SetReady(trap.AssignmentId, false);
            var prepared = h.Service.CanonicalSession.PrepareVacantRestorationReplacement(
                DetachedRecognizedSaveStateSnapshot.CaptureWithMana(h.Current, 32, fixture.Profile), owned, state, apparatus);
            Assert.That(prepared.IsSuccess, Is.True, prepared.Reason);
            byte[] bytes = prepared.Update.GetBytes();
            var closed = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(bytes, ResearchContext(fixture, h.Inputs));
            Assert.That(closed.CurrentTargetValidated, Is.True);
            Assert.That(closed.LivingDungeon.Parties, Is.Empty);
            string target = Path.Combine(output, "revival-restoration.json");
            using var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(bytes, 0, bytes.Length);
        }

        static CanonicalOfflinePassiveManaService CreateRecoveryMana(Fixture fixture, RecoveryRuntimeInputs inputs)
        {
            var online = new CanonicalPassiveManaService(inputs.Passive, inputs.Economy, new FormulaEngine(),
                fixture.Profile.Canonical.Spatial, inputs.Bootstrap.tickSeconds);
            return new CanonicalOfflinePassiveManaService(inputs.Passive, online);
        }
        static SaveService CreateService(Fixture f, RecoveryRuntimeInputs inputs, TimeService time,
            ISpatialMigrationFileSystem fileSystem = null, ITimeSource source = null)
        {
            var service = new SaveService(new SimpleLogger(false, (_, __) => { }),
                new SaveConfig { fileName = Path.GetFileName(f.ActivePath), useAtomicWrites = true }, Path.GetDirectoryName(f.ActivePath));
            service.ConfigureCanonical(f.Profile, f.Production, inputs.Compatibility, inputs.Configuration,
                LegacyGameplayConfigurationContract.SerializeCanonical(inputs.Configuration), f.PositionProfiles, inputs.Occupancy);
            service.ConfigureStructuralEconomy(inputs.Economy); service.ConfigureContentAcquisitionEconomy(f.Acquisition);
            service.SetPreflightEvaluatorForTests(path => new SpatialMigrationActivationPreflight(true,
                SpatialMigrationCapabilityReason.Ready, SpatialMigrationPlatform.WindowsEditor, fileSystem ?? f.FileSystem, path));
            if (source != null) service.SetTimeSourceForTests(source);
            service.ConfigureRecovery(inputs, time); return service;
        }
        static void Expected(Harness h, double wallet) => Assert.That(h.Current.structureRuntime.ManaReserve, Is.EqualTo(wallet));

        // Editor-only owner handoff producer. The qualification supervisor owns
        // the destination and records exact test inputs and resulting file hashes.
        private static string PhaseEightOwnerScenarioDestination()
        {
            string requested = Environment.GetEnvironmentVariable("DUNGEON_PHASE8_UAT_EXPORT_ROOT");
            string campaignRoot = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "../TestResults/qualification-supervisor"));
            if (string.IsNullOrEmpty(requested) || !Path.IsPathRooted(requested))
                throw new InvalidOperationException("phase8.uat.export_root_missing");
            string output = Path.GetFullPath(requested);
            if (!output.StartsWith(campaignRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(Path.Combine(output, "ownership.json")))
                throw new InvalidOperationException("phase8.uat.export_root_unowned");
            return output;
        }

        public static void ExportStarterMonsterologyOwnerScenarios()
        {
            string output = PhaseEightOwnerScenarioDestination();
            long wall = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var profile = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile;
            const string goblin = MvpDungeonPlacementIds.GoblinOptionId;
            const string skeleton = MvpDungeonPlacementIds.SkeletonOptionId;

            Export(Ready(Seed()), "starter-recruitment");
            var numerous = Ready(Seed(cache: true));
            Recruit(numerous, goblin, 1, 1, 1);
            Recruit(numerous, goblin, 1, 2, 1);
            Export(numerous, "investment-two-goblins");
            var concentrated = Ready(Seed(cache: true));
            Recruit(concentrated, skeleton, 5, 1, 1);
            Export(concentrated, "investment-level-five-skeleton");

            var injuredSeed = Seed();
            PhaseSixA4Tests.AddContent(injuredSeed, 0, MvpDungeonPlacementIds.MonsterCategoryId, goblin);
            CombatC2Tests.SetState(injuredSeed, hp: 4, revival: true, mana: 0);
            var injured = Ready(injuredSeed);
            injured.Service.ConfigureStructuralRemovalPolicy(injured.F.RemovalPolicy);
            var wounded = injured.Current.monsterContinuity.Records.Single();
            var injuryFloor = injured.Current.validatedCanonicalSpatialState.Floors.Single();
            var returned = injured.Service.ExecuteCanonicalMutation(injured.Current,
                DetachedCanonicalMutationRequest.Unassign(wounded.AssignmentId, injuryFloor.FloorInstanceId));
            Assert.That(returned.IsSuccess, Is.True, returned.Reason);
            var funded = injured.Service.SetQaMana(injured.Current, true);
            Assert.That(funded.IsSuccess, Is.True, funded.Reason);
            Recruit(injured, skeleton, 4, 1, 1);
            Recruit(injured, goblin, 4, 2, 1);
            var depleted = injured.Service.SetQaMana(injured.Current, false);
            Assert.That(depleted.IsSuccess, Is.True, depleted.Reason);
            var held = injured.Current.monsterContinuity.Records.Single(record => record.AssignmentId == wounded.AssignmentId);
            Assert.That(held.Health, Is.EqualTo(4));
            Assert.That(held.RevivalRequired, Is.True);
            Assert.That(injured.Current.structureRuntime.ManaReserve, Is.Zero);
            Export(injured, "injury-and-reserve");

            var ownership = Ready(Seed());
            Recruit(ownership, goblin, 5, 1, 1);
            Export(ownership, "retirement-and-replacement");

            var automatic = Ready(Seed(cache: true));
            Recruit(automatic, skeleton, 4, 2, 1);
            Export(automatic, "automatic-expedition");

            var persistence = Ready(Seed());
            Recruit(persistence, skeleton, 3, 1, 1);
            Recruit(persistence, goblin, 2, 2, 1);
            Export(persistence, "progress-and-reopen");

            Fixture Seed(bool cache = false)
            {
                string timestamp = wall.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var fixture = Fixture.Create("\"lastSavedUtcUnix\":" + timestamp, workloadProfile: profile, productionTrapRules: true);
                fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Place(
                    MvpDungeonPlacementIds.RoomCategoryId, MvpDungeonPlacementIds.BasicRoomOptionId)));
                if (cache) PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.HiddenCacheOptionId);
                return fixture;
            }

            Harness Ready(Fixture fixture)
            {
                var harness = new Harness(traps: true, monsterology: true, preparedFixture: fixture, startingWall: wall);
                harness.Start(); harness.Accept(wall); harness.Accept(wall); harness.Accept(wall);
                return harness;
            }

            void Recruit(Harness harness, string option, int level, int x, int y)
            {
                var service = harness.Service;
                var spatial = harness.Current.validatedCanonicalSpatialState;
                var floor = spatial.Floors.Single();
                var draft = TransactionalDungeonDraft.Create(spatial, service.DungeonDraftContext, service.CreateDungeonDraftStore());
                var intent = new MonsterDraftIntent { Operation = MonsterDraftOperation.Recruit, NewOptionId = option,
                    FloorId = floor.FloorInstanceId, RoomId = floor.Layout.Rooms.Single().RoomInstanceId, TargetLevel = level,
                    Position = new TileCoordinate(x, y) };
                Assert.That(service.AcceptMonsterDraft(harness.Current, draft, intent, out var reason), Is.True, reason);
                TransactionalRoomConstructionTests.Flush(draft);
                var committed = service.CommitDungeonDraft(harness.Current, draft,
                    new GateEvaluationInput(RestrictedActionType.Purchase, true, false));
                Assert.That(committed.IsSuccess, Is.True, committed.Reason);
                var individual = harness.Current.monsterContinuity.Records.Single(record => record.AssignmentId == intent.AcquiredId);
                Assert.That(individual.Level, Is.EqualTo(level));
                Assert.That(individual.Investment.BaseMana, Is.Not.Null);
            }

            void Export(Harness harness, string name)
            {
                var current = harness.Current;
                Assert.That(current.timeProvenance.Episode, Is.Null);
                Assert.That(current.livingDungeon.IsClosed, Is.True);
                Assert.That(current.livingDungeon.Parties, Is.Empty);
                Assert.That(harness.Service.CreateDungeonDraftStore().Read(), Is.Null);
                byte[] bytes = harness.Service.CanonicalSession.GetCurrentBytes();
                CollectionAssert.AreEqual(bytes, harness.F.FileSystem.ReadAllBytes(harness.Service.SavePath));
                var validated = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(bytes, ResearchContext(harness.F, harness.Inputs));
                Assert.That(validated.IsValid && validated.CurrentTargetValidated && validated.MonsterContinuity.HasInvestment, Is.True, validated.Reason);
                using var file = new FileStream(Path.Combine(output, name + ".json"), FileMode.CreateNew, FileAccess.Write);
                file.Write(bytes, 0, bytes.Length);
            }
        }

        public static void ExportPhaseEightOwnerUatScenarios()
        {
            string output = PhaseEightOwnerScenarioDestination();
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long start = now - 1600;
            var f = CreateTrapWorkshopGeometry(start);
            var first = f.State.Floors.Single(floor => floor.FloorIndex == 0);
            var h = new Harness(traps: true, preparedFixture: f, startingWall: start);
            h.Start(); h.Accept(start); h.Accept(start); h.Accept(start);
            h.Service.ConfigureStructuralRemovalPolicy(f.RemovalPolicy);
            var completed = h.Service.CommitPhaseFiveBRun(h.Current, new RunSimulationService(h.Inputs.Configuration, h.Inputs.Loot),
                RunPostureResolver.BalancedId);
            Assert.That(completed.IsSuccess, Is.True, completed.Reason);
            Assert.That(RunHistoryState.HasCompletedAdventurerRun(h.Current.runHistory), Is.True);
            Export("analysis-available");
            var monster = h.Current.validatedCanonicalSpatialState.Floors[0].RoomContents.Assignments.Single(row =>
                row.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId);
            Apply(DetachedCanonicalMutationRequest.Unassign(monster.AssignmentId, first.FloorInstanceId));
            using var scope = new RootScope(h);
            scope.Pulse(start);
            long wall = start;
            string analysis = h.Inputs.Configuration.MvpFirstSessionObjective.AnalysisResearchProjectId;
            Earn(analysis);
            Assert.That(scope.Root.ClaimProductionResearch(analysis).Succeeded, Is.True);
            Earn(CapacityI);
            Assert.That(h.Inputs.ResearchProjects.CorridorTrapCapacity(6, h.Current.completedResearch), Is.EqualTo(1));
            Export("capacity-i-ready");
            Assert.That(scope.Root.ClaimProductionResearch(CapacityI).Succeeded, Is.True);
            Earn(CapacityII);
            Apply(DetachedCanonicalMutationRequest.Redeploy(monster.AssignmentId, monster.RoomInstanceId,
                first.FloorInstanceId, monster.RoomLocalPosition));
            Assert.That(h.Inputs.ResearchProjects.CorridorTrapCapacity(6, h.Current.completedResearch), Is.EqualTo(2));
            Export("capacity-ii-ready");
            Assert.That(scope.Root.ClaimProductionResearch(CapacityII).Succeeded, Is.True);
            Assert.That(h.Inputs.ResearchProjects.CorridorTrapCapacity(6, h.Current.completedResearch), Is.EqualTo(3));
            Export("trap-workshop");

            void Apply(DetachedCanonicalMutationRequest request)
            {
                var result = h.Service.ExecuteCanonicalMutation(h.Current, request);
                Assert.That(result.IsSuccess, Is.True, result.Reason);
            }
            void Earn(string project)
            {
                var started = scope.Root.StartProductionResearch(project);
                Assert.That(started.Succeeded, Is.True, started.FeedbackLocalizationKey);
                Assert.That(h.Inputs.ResearchProjects.TryProject(project, out var definition), Is.True);
                long seconds = definition.Timing.RequiredUnits / h.Inputs.ResearchProjects.UnitsPerSecond;
                long end = wall + seconds + h.Inputs.Bootstrap.tickSeconds;
                while (wall < end)
                {
                    wall = Math.Min(wall + 200, end);
                    scope.Pulse(wall);
                }
                Assert.That(h.Current.researchProgress.ProjectId, Is.EqualTo(project));
                Assert.That(h.Current.researchProgress.CompletionPending, Is.True);
            }
            void Export(string name)
            {
                Assert.That(h.Current.timeProvenance.Episode, Is.Null);
                Assert.That(h.Current.livingDungeon.IsClosed, Is.True);
                Assert.That(h.Current.livingDungeon.Parties, Is.Empty);
                var bytes = h.Service.CanonicalSession.GetCurrentBytes();
                CollectionAssert.AreEqual(bytes, f.FileSystem.ReadAllBytes(h.Service.SavePath));
                var validated = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(bytes, ResearchContext(f, h.Inputs));
                Assert.That(validated.IsValid, Is.True, validated.Reason);
                using var file = new FileStream(Path.Combine(output, name + ".json"), FileMode.CreateNew, FileAccess.Write);
                file.Write(bytes, 0, bytes.Length);
            }
        }

        private static Fixture CreateTrapWorkshopGeometry(long start)
        {
            var f = LivingDungeonTwoFloorTests.CreateAmendmentAOwnerFloorTwo(start, productionTrapRules: true);
            var first = f.State.Floors.Single(floor => floor.FloorIndex == 0);
            var room = first.Layout.Nodes.Single(node => node.Kind == FloorRouteNodeKind.Room);
            f.Runtime.completedResearch.ProjectIds = f.Runtime.completedResearch.ProjectIds.Append(BasicBranchingResearchAuthority.ResearchId)
                .Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal).ToArray();
            var branch = OptionalBranchStructuralEditService.PreviewConstruction(f.State,
                new OptionalBranchConstructionRequest { FloorInstanceId = first.FloorInstanceId, OriginNodeId = room.NodeId,
                    OriginConnectionPointId = "east", CorridorLength = 3 }, f.Runtime.completedResearch, f.BranchingResearch,
                f.Production, f.Configuration, f.Profile.Canonical);
            Assert.That(branch.IsValid, Is.True, string.Join(", ", branch.ReasonCodes));
            f.Accept(f.Execute(DetachedCanonicalMutationRequest.ConstructBranch(branch)));
            var optional = f.State.Floors[0].Layout.Edges.Single(edge => edge.Classification == RouteClassification.Optional);
            var tile = optional.CorridorTiles.OrderBy(cell => cell.X).First();
            TileCoordinate At(int x, int y) => new TileCoordinate(tile.X + x, tile.Y + y);
            var passage = new[] { tile, At(1, 0), At(2, 0), At(2, 1), At(3, 1), At(4, 1) };
            var draft = TransactionalDungeonDraft.Create(f.State, TransactionalRoomConstructionTests.Context(f),
                new FileDungeonDraftStore(f.ActivePath + ".editor-draft", f.FileSystem, f.Profile));
            Assert.That(draft.AcceptRenovation(new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.ConnectBranch,
                FloorInstanceId = first.FloorInstanceId, SourceNodeId = optional.SourceNodeId, TargetId = optional.EdgeId,
                Connections = new[] { new AuthoredRouteGeometry { SourcePointId = "east", DestinationPointId = "", Passage = passage } } }),
                Is.True, draft.Reason);
            TransactionalRoomConstructionTests.Flush(draft);
            f.Accept(PhaseSixA4Tests.Writer(f).CommitDungeonDraft(f.ActivePath, f.FileSystem, f.Session, f.Runtime, draft));
            f.Accept(f.Execute(DetachedCanonicalMutationRequest.PlaceCorridor(MvpDungeonPlacementIds.LootNodeCategoryId,
                MvpDungeonPlacementIds.HiddenCacheOptionId, first.FloorInstanceId, optional.OptionalBranchId, passage.Last())));
            return f;
        }

        [Test]
        public void WorkshopForegroundRoomTrapFollowsTheRouteAndItsRenderedPositions()
        {
            var corner = new TileCoordinate(3, 3);
            var baseline = Visit(null);
            TestContext.WriteLine("Workshop steps: " + string.Join(" | ", baseline.Outcome.PresentationSteps
                .Where(step => step.FloorIndex == 0 && step.PositionSpace != RunPositionSpace.None)
                .Select(step => $"{step.Kind} {step.PositionSpace} ({step.Position.X},{step.Position.Y}) {step.ContinueChosen}")));
            var offPath = Visit(corner);
            var crossed = baseline.Outcome.PresentationSteps.First(step => step.Kind == RunStepKind.Movement &&
                step.PositionSpace == RunPositionSpace.RoomLocal && step.FloorIndex == 0 &&
                !step.Position.Equals(new TileCoordinate(1, 1)) && !step.Position.Equals(new TileCoordinate(0, 0))).Position;
            var onPath = Visit(crossed);
            Assert.That(baseline.Outcome.PresentationSteps.Count(step => step.Kind == RunStepKind.BranchDecision), Is.GreaterThanOrEqualTo(1));
            Assert.That(baseline.Traps, Is.Empty);
            Assert.That(offPath.Traps, Is.Empty);
            Assert.That(offPath.Outcome.SpatialEvents.Any(step =>
                step.Kind == RunSpatialEventKind.TrapTriggered || step.Kind == RunSpatialEventKind.TrapSuppressed), Is.False);
            Assert.That(offPath.Restoration, Is.Zero);
            Assert.That(offPath.Spent, Is.False);
            Assert.That(offPath.Outcome.EncounterEvents.Any(step => step.OptionId == MvpDungeonPlacementIds.SpikeTrapOptionId), Is.False);
            CollectionAssert.AreEqual(Roster(baseline.Outcome), Roster(offPath.Outcome));
            CollectionAssert.AreEqual(Roster(baseline.Outcome), Roster(onPath.Outcome));
            CollectionAssert.AreEqual(Movement(baseline.Outcome), Movement(offPath.Outcome));
            CollectionAssert.AreEqual(baseline.Outcome.PresentationSteps.Where(step => step.Kind == RunStepKind.BranchDecision).Select(step => step.ContinueChosen),
                offPath.Outcome.PresentationSteps.Where(step => step.Kind == RunStepKind.BranchDecision).Select(step => step.ContinueChosen));
            Assert.That(Movement(offPath.Outcome).Any(step => step.FloorIndex == 0 &&
                step.PositionSpace == RunPositionSpace.RoomLocal && step.Position.Equals(corner)), Is.False);
            var activation = onPath.Traps.Single();
            Assert.That(activation.Position, Is.EqualTo(crossed));
            Assert.That(activation.Encounter, Is.Not.Null);
            Assert.That(activation.Encounter.Damage, Is.Positive);
            Assert.That(activation.TrapAuthorizationReason, Is.EqualTo("run.trap.activated"));
            Assert.That(onPath.Spent, Is.True);
            Assert.That(onPath.Restoration, Is.EqualTo(4));
            CollectionAssert.AreEqual(Movement(baseline.Outcome).Take(Movement(onPath.Outcome, activation.Ordinal).Count()),
                Movement(onPath.Outcome, activation.Ordinal));
            TestContext.WriteLine($"Off-path Spike ({corner.X},{corner.Y}): no decision, no restoration. Crossed Spike ({crossed.X},{crossed.Y}): damage {activation.Encounter.Damage}, restoration {onPath.Restoration}.");

            static IEnumerable<(int FloorIndex, RunPositionSpace PositionSpace, TileCoordinate Position)> Movement(RunOutcomeRecord outcome, long before = long.MaxValue) =>
                outcome.PresentationSteps.Where(step => step.Kind == RunStepKind.Movement && step.Ordinal < before)
                    .Select(step => (step.FloorIndex, step.PositionSpace, step.Position));
            static IEnumerable<(int Ordinal, string ClassId, int MaxHealth)> Roster(RunOutcomeRecord outcome) =>
                outcome.Party.Members.Select(member => (member.MemberOrdinal, member.ClassId, member.MaxHealth));

            (RunOutcomeRecord Outcome, RunStep[] Traps, double Restoration, bool Spent) Visit(TileCoordinate? trap)
            {
                var f = CreateTrapWorkshopGeometry(100);
                var h = new Harness(traps: true, preparedFixture: f);
                h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
                var floor = h.Current.validatedCanonicalSpatialState.Floors[0];
                var room = floor.Layout.Rooms.Single();
                string assignment = null;
                if (trap.HasValue)
                {
                    var added = h.Service.ExecuteCanonicalMutation(h.Current, DetachedCanonicalMutationRequest.Place(
                        MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId,
                        room.RoomInstanceId, floor.FloorInstanceId, trap.Value));
                    Assert.That(added.IsSuccess, Is.True, added.Reason);
                    floor = h.Current.validatedCanonicalSpatialState.Floors[0];
                    assignment = floor.RoomContents.Assignments.Single(row => row.CategoryId == MvpDungeonPlacementIds.TrapCategoryId).AssignmentId;
                }
                var funded = h.Service.SetQaMana(h.Current, true);
                Assert.That(funded.IsSuccess, Is.True, funded.Reason);
                string run = "run-" + h.Current.runHistory.NextRunSequence;
                var online = new CanonicalPassiveManaService(h.Inputs.Passive, h.Inputs.Economy, new FormulaEngine(),
                    f.Profile.Canonical.Spatial, h.Inputs.Bootstrap.tickSeconds);
                var worldObject = new GameObject("Workshop foreground coordinate verification");
                var policy = ScriptableObject.CreateInstance<DungeonPresentationPolicy>();
                try
                {
                    var world = worldObject.AddComponent<DungeonFloorWorldView>();
                    world.Initialize(policy);
                    int maximumTiles = f.Profile.Canonical.Spatial.MaximumMaterializedTiles;
                    var presentationLimits = ProductionSpatialContentWorkloadLimitParser.Parse(UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(
                        "Assets/_Project/Data/Production/DungeonSpatial/validation_limits.json"));
                    Assert.That(presentationLimits.Success, Is.True);
                    world.Render(floor, f.Production, h.Inputs.Occupancy, maximumTiles,
                        presentationLimits.Limits.MaximumMaterializedTiles, false);
                    var seen = new HashSet<long>();
                    double restoration = 0;
                    bool spent = false;
                    for (int wall = 100; wall <= 240; wall++)
                    {
                        h.Wall.Seconds = wall;
                        var result = h.Service.AdvanceForeground(h.Current, h.Time.CaptureForegroundObservation(h.Service.CanonicalSession),
                            h.Inputs.Bootstrap.tickSeconds, (data, tick) => online.ApplyTick(data, h.Inputs.Configuration, tick));
                        Assert.That(result.IsSuccess, Is.True, result.Reason);
                        Assert.That(result.ForegroundAdmissionReason, Is.Null);
                        restoration += result.TrapRestorationManaSpent;
                        spent |= assignment != null && !h.Current.trapApparatus.IsReady(assignment);
                        var view = h.Service.InspectForeground(h.Current, h.Inputs.Bootstrap.tickSeconds).Parties
                            .SingleOrDefault(value => value.RunId == run && value.FloorId == floor.FloorInstanceId);
                        if (view?.PositionStep is RunStep step && view.Members.Any(member => member.Health > 0) && seen.Add(step.Ordinal))
                        {
                            world.PresentForeground(view, false);
                            Vector2 offset = step.PositionSpace == RunPositionSpace.RoomLocal ? new Vector2(room.Anchor.X, room.Anchor.Y) : Vector2.zero;
                            Assert.That(world.ForegroundPartyVisible, Is.True);
                            Assert.That(world.ForegroundPartyPosition, Is.EqualTo(offset + new Vector2(step.Position.X + .5f, step.Position.Y + .5f)));
                        }
                        var outcome = h.Current.runHistory.RecentOutcomes.FirstOrDefault(row => row.RunId == run);
                        if (outcome == null) continue;
                        Assert.That(seen.Count, Is.GreaterThan(3));
                        Assert.That(assignment == null || h.Current.trapApparatus.IsReady(assignment), Is.True);
                        return (outcome, outcome.PresentationSteps.Where(step => step.Kind == RunStepKind.TrapTrigger).ToArray(),
                            restoration, spent);
                    }
                    throw new InvalidOperationException("The first workshop visit did not complete.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(worldObject);
                    UnityEngine.Object.DestroyImmediate(policy);
                }
            }
        }

        private const string ResearchRulePath = "Assets/_Project/Resources/ResearchTiming/adventurer_analysis_v1.json";
        private const string StarterSelectionPath = "Assets/_Project/Resources/research_starter_selection.json";
        private const string ReleaseKey = "research.timing.adventurer_analysis.v1";

        [Test]
        public void RecoveryBootstrapAllowsMissingStarterSelection()
        {
            const string scenePath = "Assets/_Project/Scenes/Bootstrap.unity";
            const string resourceName = "research_starter_selection";
            var profile = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile;
            var fixture = Fixture.Create(null, workloadProfile: profile);
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenPreviewScene(scenePath);
            string relocated = UnityEditor.AssetDatabase.GenerateUniqueAssetPath("Assets/_Project/ResearchSelectionBootstrapTest.json");
            try
            {
                var root = scene.GetRootGameObjects().Select(go => go.GetComponent<GameRoot>()).Single(go => go != null);
                typeof(GameRoot).GetProperty(nameof(GameRoot.Content)).SetValue(root, new ContentService());
                typeof(GameRoot).GetProperty(nameof(GameRoot.SaveSpatialMigrationLimits)).SetValue(root, profile);
                root.Content.LoadProductionSpatialContent(root.productionSpatialManifest, root.productionSpatialCatalog,
                    root.productionSpatialLanguageTables, root.productionSpatialValidationLimits);
                var service = new SaveService(new SimpleLogger(false),
                    new SaveConfig { fileName = "research-bootstrap-" + Guid.NewGuid().ToString("N") + ".json" }, Path.GetTempPath());
                service.ConfigureCanonical(profile, fixture.Production, fixture.Compatibility, fixture.Configuration,
                    LegacyGameplayConfigurationContract.SerializeCanonical(fixture.Configuration), fixture.PositionProfiles, fixture.Occupancy);
                root.AttachSaveServiceForTests(service);
                var limits = ProductionSpatialContentWorkloadLimitParser.Parse(root.productionSpatialValidationLimits).Limits;
                var selection = UnityEngine.Resources.Load<UnityEngine.TextAsset>(resourceName);
                Assert.That(selection, Is.Not.Null);
                UnityEngine.Resources.UnloadAsset(selection);
                Assert.That(UnityEditor.AssetDatabase.MoveAsset(StarterSelectionPath, relocated), Is.Empty);
                Assert.That(UnityEngine.Resources.Load<UnityEngine.TextAsset>(resourceName), Is.Null);

                var configure = typeof(GameRoot).GetMethod("TryConfigureRecoveryRuntime", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(configure.Invoke(root, new object[] { limits }), Is.True);
                Assert.That(root.TimeService, Is.Not.Null);
                Assert.That(service.ResearchTiming.Select("research.project.m7_a2_scaffold", out _), Is.EqualTo(ResearchTimingRules.Disabled));
                string reference = ReleaseKey + "." + SpatialContractSha256.Compute(File.ReadAllBytes(ResearchRulePath));
                Assert.That(service.ResearchTiming.Resolve(reference, out _), Is.Null);
            }
            finally
            {
                try
                {
                    if (!string.IsNullOrEmpty(UnityEditor.AssetDatabase.AssetPathToGUID(relocated,
                        UnityEditor.AssetPathToGUIDOptions.OnlyExistingAssets)))
                        Assert.That(UnityEditor.AssetDatabase.MoveAsset(relocated, StarterSelectionPath), Is.Empty);
                }
                finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
            }
        }

        [Test]
        public void StarterResourceSelectionBindsOnlyTheExactArchivedProjectAndSlot()
        {
            var fixture = Fixture.Create(null);
            var limits = fixture.Profile.Canonical.Serialized;
            const string project = "research.project.m7_a2_scaffold", slot = "research.slot.primary";
            byte[] archive = File.ReadAllBytes(ResearchRulePath);
            byte[] selection = File.ReadAllBytes(StarterSelectionPath);
            string text = Encoding.UTF8.GetString(selection);
            var variations = new[] {
                (text, project, slot, (string)null),
                (null, project, slot, ResearchTimingRules.Disabled),
                (text.Replace("true", "false"), project, slot, ResearchTimingRules.Disabled),
                (text.Replace("true", "\"true\""), project, slot, ResearchTimingRules.Invalid),
                (text.Replace("true", "true,\"enabled\":true"), project, slot, ResearchTimingRules.Invalid),
                (text.Replace(":1,", ":2,"), project, slot, ResearchTimingRules.Invalid),
                (text.Replace(".v1.", ".v9."), project, slot, ResearchTimingRules.Missing),
                (text.Replace(SpatialContractSha256.Compute(archive), new string('0', 64)), project, slot, ResearchTimingRules.Mismatch),
                (text, "research.project.other", slot, ResearchTimingRules.Mismatch),
                (text, project, "research.slot.other", ResearchTimingRules.Mismatch)
            };
            foreach (var (content, projectBinding, slotBinding, expected) in variations)
            {
                var rules = new ResearchTimingRules(new[] { archive }, Array.Empty<string>(), 1000, limits,
                    content == null ? null : Encoding.UTF8.GetBytes(content), projectBinding, slotBinding);
                Assert.That(rules.Select(projectBinding, out var selected), Is.EqualTo(expected));
                if (selected != null)
                {
                    Assert.That(selected.ManaCost, Is.EqualTo(10));
                    Assert.That(selected.RequiredUnits / rules.UnitsPerSecond, Is.EqualTo(120));
                }
                Assert.That(rules.Resolve(ReleaseKey + "." + SpatialContractSha256.Compute(archive), out _), Is.Null);
            }
        }

        [Test]
        public void PaidStartRejectsPlausibleRunEvidenceAbsentFromTheDurablePredecessor()
        {
            var h = new Harness(paidResearch: true);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            h.Current.structureRuntime.ManaReserve = 1000;
            Assert.That(h.Service.Save(h.Current, SaveReason.StateChange), Is.True);
            using var scope = new RootScope(h);
            scope.Pulse(100);
            var current = scope.Root.Save;
            current.runHistory.NextRunSequence = 2;
            current.runHistory.AppendOutcome(new RunOutcomeRecord { RunId = "run-1", Success = false }, 5);
            var before = h.F.FileSystem.ReadAllBytes(h.Service.SavePath);
            var result = scope.Root.StartConfiguredPlayerResearch();
            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.FeedbackLocalizationKey, Is.EqualTo(PlayerResearchActionHandler.BlockedPrerequisiteKey));
            CollectionAssert.AreEqual(before, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
            Assert.That(scope.Root.Save.researchProgress, Is.Null);
            Assert.That(scope.Root.Save.structureRuntime.ManaReserve, Is.EqualTo(1000));
        }

        private static RecoveryRuntimeInputs PaidBundle(Fixture fixture, bool updatedDefault = false, bool enabled = true)
        {
            byte[] original = File.ReadAllBytes(ResearchRulePath);
            var later = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(original)
                .Replace(".v1", ".v2").Replace(":120", ":240"));
            string selected = updatedDefault ? ReleaseKey.Replace(".v1", ".v2") + "." + SpatialContractSha256.Compute(later)
                : ReleaseKey + "." + SpatialContractSha256.Compute(original);
            return WithResearchArchive(fixture, new[] { original, later }, enabled ? new[] { selected } : Array.Empty<string>());
        }

        private static RecoveryRuntimeInputs OfflinePaidBundle(Fixture fixture)
        {
            byte[] prior = File.ReadAllBytes(ResearchRulePath);
            byte[] successor = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(ResearchRulePath),
                "adventurer_analysis_v2.json"));
            string selected = ReleaseKey.Replace(".v1", ".v2") + "." + SpatialContractSha256.Compute(successor);
            return WithResearchArchive(fixture, new[] { prior, successor }, new[] { selected });
        }

        private const string TestBlueprintId = "research.project.test_blueprint";
        private const string CapacityI = "research.project.corridor_trap_capacity_i";
        private const string CapacityII = "research.project.corridor_trap_capacity_ii";

        private static RecoveryRuntimeInputs CatalogBundle(Fixture fixture)
        {
            const string release = "research.timing.test_blueprint.v1";
            byte[] blueprint = Encoding.UTF8.GetBytes("{\"formatVersion\":2,\"releaseKey\":\"" + release +
                "\",\"projectId\":\"" + TestBlueprintId + "\",\"slotId\":\"" + ResearchProjectCatalog.BlueprintSlotId +
                "\",\"manaCost\":5,\"requiredEligibleSeconds\":90}");
            string reference = release + "." + SpatialContractSha256.Compute(blueprint);
            string row = ",{\"projectId\":\"" + TestBlueprintId + "\",\"slotId\":\"" + ResearchProjectCatalog.BlueprintSlotId +
                "\",\"timingRuleReference\":\"" + reference +
                "\",\"requiresCompletedRun\":true,\"prerequisiteProjectId\":\"\",\"corridorTrapCapacityTier\":0," +
                "\"nameKey\":\"test.blueprint.name\",\"descriptionKey\":\"test.blueprint.description\"}";
            string catalog = File.ReadAllText("Assets/_Project/Resources/research_projects.json");
            catalog = catalog.Insert(catalog.LastIndexOf(']'), row);
            byte[][] archive = Directory.GetFiles(Path.GetDirectoryName(ResearchRulePath), "*.json")
                .OrderBy(path => path, StringComparer.Ordinal).Select(File.ReadAllBytes).Append(blueprint).ToArray();
            return WithResearchArchive(fixture, archive, Array.Empty<string>(), Encoding.UTF8.GetBytes(catalog));
        }

        private static RecoveryRuntimeInputs WithResearchArchive(Fixture fixture, byte[][] archive, string[] selection,
            byte[] projectCatalog = null) =>
            new RecoveryRuntimeInputs(Inputs(), fixture.Production,
                ProductionSpatialContentWorkloadLimitParser.Parse(UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.TextAsset>(
                    "Assets/_Project/Data/Production/DungeonSpatial/validation_limits.json")).Limits,
                fixture.Profile.Canonical, archive, selection, researchProjects: projectCatalog);

        private static DetachedCurrentTargetValidationContext ResearchContext(Fixture fixture, RecoveryRuntimeInputs inputs)
        {
            var limits = fixture.Profile.Canonical;
            var baseBudget = limits.ForSchema(13).Serialized;
            var context = new DetachedCurrentTargetValidationContext(inputs.Compatibility, fixture.Production,
                LegacyGameplayConfigurationContract.SerializeCanonical(inputs.Configuration), limits, inputs.Occupancy,
                livingDungeonProfiles: new[] { inputs.OneFloor.CreateProfile(baseBudget), inputs.TwoFloor.CreateProfile(baseBudget) },
                monsterRecovery: inputs.Monsters);
            context.BindRecoveryInputs(inputs);
            return context;
        }

        [TestCase(0L, 10000L)]
        [TestCase(7000L, 3000L)]
        [TestCase(10000L, 10000L)]
        [TestCase(7125L, 2875L)]
        public void PaidRuleUsesExactClosedTickUnits(long start, long firstCredit)
        {
            byte[] bytes = File.ReadAllBytes(ResearchRulePath);
            string reference = ReleaseKey + "." + SpatialContractSha256.Compute(bytes);
            var rules = new ResearchTimingRules(new[] { bytes }, new[] { reference }, 1000, Fixture.Create(null).Profile.Canonical.Serialized);
            Assert.That(rules.Resolve(reference, out var rule), Is.Null);
            Assert.That(rules.Resolve(ReleaseKey + "." + new string('0', 64), out _), Is.EqualTo(ResearchTimingRules.Mismatch));
            Assert.That(rules.Resolve(reference.Replace(".v1", ".v2"), out _), Is.EqualTo(ResearchTimingRules.Missing));
            Assert.That(rules.Resolve(reference.Replace(".v1", ".v01"), out _), Is.EqualTo(ResearchTimingRules.Invalid));
            Assert.That(rule.EarnedThrough(start, start == 10000 ? 20000 : 10000, 10000), Is.EqualTo(firstCredit));
            Assert.That(rule.EarnedThrough(start, start + 119999, 10000), Is.LessThan(120000));
            long ready = ((start + 120000 + 9999) / 10000) * 10000;
            Assert.That(rule.EarnedThrough(start, ready, 10000), Is.EqualTo(120000));
            Assert.That(rule.EarnedThrough(start, ready + 10000, 10000), Is.EqualTo(120000));
        }

        [Test]
        public void OfflineTimingReleaseKeepsOriginalTermsAndCarriesPartialUnits()
        {
            byte[] prior = File.ReadAllBytes(ResearchRulePath);
            byte[] successor = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(ResearchRulePath),
                "adventurer_analysis_v2.json"));
            const string project = "research.project.m7_a2_scaffold";
            string pinned = ReleaseKey + "." + SpatialContractSha256.Compute(prior);
            string selected = ReleaseKey.Replace(".v1", ".v2") + "." + SpatialContractSha256.Compute(successor);
            var archive = new ResearchTimingRules(new[] { prior, successor }, new[] { selected }, 1000,
                Fixture.Create(null).Profile.Canonical.Serialized);

            Assert.That(pinned, Is.EqualTo(
                "research.timing.adventurer_analysis.v1.be5800eea877ed2fd68adf3ee014ef7e66ca6eba2a4b5c819d0586847b60ee08"));
            Assert.That(archive.Resolve(pinned, out var original), Is.Null);
            Assert.That(archive.Select(project, out var offline), Is.Null);
            Assert.That(original.AllowsOffline, Is.False);
            Assert.That(original.EarnedThrough(7000, 10000, 10000), Is.EqualTo(3000));
            Assert.Throws<ArgumentOutOfRangeException>(() => original.EarnedThrough(7000, 10000, 10000, 1));

            Assert.That(offline.AllowsOffline, Is.True);
            Assert.That(offline.ManaCost, Is.EqualTo(10));
            Assert.That(offline.RequiredUnits, Is.EqualTo(120000));
            Assert.That(offline.EarnedThrough(7000, 10000, 10000, 9999), Is.EqualTo(3000));
            Assert.That(offline.EarnedThrough(7000, 10000, 10000, 10000), Is.EqualTo(3001));
            Assert.That(offline.EarnedThrough(7000, 10000, 10000, 1169999999), Is.EqualTo(119999));
            Assert.That(offline.EarnedThrough(7000, 10000, 10000, 1170000000), Is.EqualTo(120000));
            Assert.That(offline.EarnedThrough(7000, 10000, 10000, long.MaxValue), Is.EqualTo(120000));
        }

        private static Harness PreparePaidStart(bool native = false, bool starterRoute = false,
            bool offlineResearch = false, bool projectCatalog = false)
        {
            var h = new Harness(paidResearch: true, native: native, starterRoute: starterRoute,
                offlineResearch: offlineResearch, projectCatalog: projectCatalog);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            // An explicit synthetic completed defeat supplies the test prerequisite.
            h.Current.runHistory.NextRunSequence = 2;
            h.Current.runHistory.AppendOutcome(new RunOutcomeRecord { RunId = "run-1", Success = false }, 5);
            h.Current.structureRuntime.ManaReserve = 1000;
            Assert.That(h.Service.Save(h.Current, SaveReason.StateChange), Is.True);
            return h;
        }

        [Test]
        public void CanonicalManualCombatCreditsActualDamageAndSurvivesReopen()
        {
            var h = new Harness(starterRoute: true, activeMana: true);
            Assert.That(h.Current.timeProvenance.RecoveryContextSha256, Is.EqualTo(h.Inputs.Identity.Digest));
            Assert.That(h.Inputs.Identity.Digest, Is.Not.EqualTo(h.Inputs.Identity.LegacyDigest));
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            var simulation = new RunSimulationService(h.Inputs.Configuration, h.Inputs.Loot);
            var result = h.Service.CommitPhaseFiveBRun(h.Current, simulation, RunPostureResolver.BalancedId);
            Assert.That(result.IsSuccess, Is.True, result.Reason);
            var outcome = result.RuntimeProjection.runHistory.LatestOutcome;
            Assert.That(outcome.ActiveMana, Is.Not.Null);
            var actors = outcome.Party.Members.Select(m => CombatC0Kernel.MemberId(outcome.Party, m.MemberOrdinal)).ToHashSet();
            int damage = outcome.CombatEvents.Where(e => e.Kind == CombatC0EventKind.Attack && actors.Contains(e.ActorId)).Sum(e => e.Damage);
            Assert.That(damage, Is.Positive);
            Assert.That(outcome.ActiveMana.DamageMana, Is.EqualTo(damage * 0.15d).Within(1e-9));
            Assert.That(outcome.ActiveMana.DeathMana,
                Is.EqualTo(outcome.Party.Members.Where(m => !m.IsActive).Sum(m => m.Level * 5)));
            Assert.That(result.RuntimeProjection.structureRuntime.ManaReserve + result.RecoveryManaSpent,
                Is.EqualTo(outcome.ActiveMana.WalletAfter).Within(1e-9));
            byte[] committed = h.F.FileSystem.ReadAllBytes(h.Service.SavePath);
            var reopened = h.Service.LoadOrCreate("active-mana-manual-reopen", out var reason);
            Assert.That(reopened, Is.Not.Null, reason);
            Assert.That(reopened.structureRuntime.ManaReserve, Is.EqualTo(result.RuntimeProjection.structureRuntime.ManaReserve));
            CollectionAssert.AreEqual(committed, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
        }

        [Test]
        public void CanonicalForegroundCreditsActiveManaOnlyAtTerminalSettlement()
        {
            var h = new Harness(starterRoute: true, activeMana: true);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            using var scope = new RootScope(h);
            for (int wall = 110; wall <= 330 && !RunHistoryState.HasCompletedAdventurerRun(h.Current.runHistory); wall += 10)
                scope.Pulse(wall);
            var outcome = h.Current.runHistory.LatestOutcome;
            Assert.That(outcome?.ActiveMana, Is.Not.Null);
            Assert.That(outcome.ActiveMana.DeathMana + outcome.ActiveMana.DamageMana, Is.Positive);
            Assert.That(outcome.ActiveMana.Credited, Is.Positive);
            Assert.That(h.Current.runHistory.RecentOutcomes.Count(r => r.RunId == outcome.RunId), Is.EqualTo(1));
            byte[] before = h.Service.CanonicalSession.GetCurrentBytes();
            var reopened = h.Service.LoadOrCreate("active-mana-foreground-reopen", out var reason);
            Assert.That(reopened, Is.Not.Null, reason);
            Assert.That(reopened.structureRuntime.ManaReserve, Is.EqualTo(h.Current.structureRuntime.ManaReserve));
            CollectionAssert.AreEqual(before, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
        }

        [TestCase(MvpDungeonPlacementIds.SpikeTrapOptionId, 2, false, true, false)]
        [TestCase(MvpDungeonPlacementIds.SpikeTrapOptionId, 2, false, true, true)]
        [TestCase(MvpDungeonPlacementIds.ChillingSigilOptionId, 1, false, true, false)]
        [TestCase(MvpDungeonPlacementIds.ChillingSigilOptionId, 1, true, true, false)]
        [TestCase(MvpDungeonPlacementIds.ChillingSigilOptionId, 1, true, false, false)]
        public void FineDetachedForegroundAuthenticatesReachedApparatusAndPromotesOneExactTimestamp(string option, int width, bool corridor, bool funded, bool sibling)
        {
            var fixture = AuthoredFineTrapFixture(option, corridor);
            if (sibling) PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.TrapCategoryId,
                MvpDungeonPlacementIds.ChillingSigilOptionId);
            var h = new Harness(traps: true, monsterology: true, preparedFixture: fixture);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            var floor = h.Current.validatedCanonicalSpatialState.Floors.Single();
            var entranceNode = floor.Layout.Nodes.Single(n => n.Kind == FloorRouteNodeKind.Entrance);
            var incoming = floor.Layout.Edges.Single(e => e.SourceNodeId == entranceNode.NodeId);
            string assignment;
            if (corridor)
            {
                var result = h.Service.ExecuteCanonicalMutation(h.Current, DetachedCanonicalMutationRequest.PlaceCorridor(
                    MvpDungeonPlacementIds.TrapCategoryId, option, floor.FloorInstanceId, incoming.EdgeId,
                    incoming.AuthoredGeometry.Passage.Single()));
                Assert.That(result.IsSuccess, Is.True, result.Reason);
                assignment = h.Current.corridorContent.Assignments.Single().AssignmentId;
            }
            else assignment = floor.RoomContents.Assignments.Single(a => a.OptionId == option).AssignmentId;
            string siblingAssignment = sibling ? floor.RoomContents.Assignments.Single(a =>
                a.OptionId == MvpDungeonPlacementIds.ChillingSigilOptionId).AssignmentId : null;
            if (!funded)
            {
                var depleted = h.Service.SetQaMana(h.Current, false);
                Assert.That(depleted.IsSuccess, Is.True, depleted.Reason);
            }
            var original = h.Service.CanonicalSession.GetCurrentBytes();
            var room = floor.Layout.Rooms.Single();
            var shape = fixture.Production.Catalog.Rooms.Single(r => r.RoomDefinitionId == room.RoomDefinitionId).GrossFootprint;
            byte[] manifest = File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
            var probe = Open(new FineCell(0, 0));
            var geometry = probe.Geometry;
            var initial = probe.Roster;
            int zoneWidth = corridor ? 5 : shape.Width * 5;
            int zoneHeight = corridor ? 5 : shape.Height * 5;
            var physical = new FineFloorProjection(floor, fixture.Production.Catalog,
                new SpatialValidationWorkloadLimits(fixture.Profile.Canonical.Spatial.MaximumMaterializedTiles), Array.Empty<FineCell>());
            var localCandidates = (from x in Enumerable.Range(0, zoneWidth - width + (sibling ? 0 : 1))
                from y in Enumerable.Range(0, zoneHeight - width + 1)
                select new FineCell(x, y)).ToArray();
            var zones = localCandidates.ToDictionary(origin => origin, origin => new HashSet<FineCell>(
                from x in Enumerable.Range(0, width) from y in Enumerable.Range(0, width)
                select corridor ? physical.ToPassageCell(incoming.EdgeId, 0, origin.Offset(x, y)) :
                    FineProjection.ToFloor(origin.Offset(x, y), zoneWidth, zoneHeight, room.Anchor, room.Orientation)));
            FineCell SiblingAt(FineCell origin) => FineProjection.ToFloor(origin.Offset(width, 0),
                zoneWidth, zoneHeight, room.Anchor, room.Orientation);
            var path = FindReachedPath(out var athlete, out var placement);
            Assert.That(path.Length, Is.LessThan(36), "Reach the owned first room before the next economy tick");
            var session = Open(placement);
            var other = Open(placement);
            Assert.That(session.AdmissionIdentity, Is.EqualTo(other.AdmissionIdentity));
            Assert.That(Open(localCandidates.First(p => !p.Equals(placement))).AdmissionIdentity,
                Is.Not.EqualTo(session.AdmissionIdentity));
            if (corridor)
                Assert.Throws<ArgumentException>(() => h.Service.OpenDetachedFineForeground(manifest,
                    new[] { new FineDetachedForeground.Address(assignment, placement, CardinalOrientation.Zero, 1) }, automaticMovement: false));
            else Assert.Throws<ArgumentOutOfRangeException>(() => Open(new FineCell(-1, 0)));
            var wrong = (byte[])manifest.Clone();
            wrong[0] ^= 1;
            Assert.Throws<ArgumentException>(() => h.Service.OpenDetachedFineForeground(wrong, Array.Empty<FineDetachedForeground.Address>(), automaticMovement: false));

            long horizon = 0;
            foreach (var step in path)
            {
                session.StartStep(athlete.Id, step.Dx, step.Dy);
                long due = session.NextLocalDeadline.Value;
                Observe((due + 999) / 1000);
                Drain();
            }
            Assert.That(session.Reached, Is.Not.Null);
            Assert.That(session.Reached.Actor, Is.EqualTo(athlete.Id));
            Assert.That(session.Reached.Due - session.Reached.ReachedAt, Is.EqualTo(1000000));
            Assert.That(session.Reached.Due % 1000, Is.Not.Zero);
            var reached = session.Reached;
            var absolute = new FineOuterTime(0, 0).AddMicroseconds(reached.Due);
            var hp = session.Roster.Single(a => a.Id == athlete.Id).Health;
            var basis = session.PaymentBasis(assignment);
            Assert.That(basis, Is.GreaterThan(0));
            Observe(absolute.Milliseconds);
            Drain();
            Assert.That(session.Ready(assignment), Is.True);
            Assert.That(session.Effects, Is.Empty);

            Observe(absolute.Milliseconds + 1);
            var paid = session.Begin();
            Assert.Throws<InvalidOperationException>(() => session.Promote(new object()));
            var foreign = other.Begin();
            Assert.Throws<InvalidOperationException>(() => other.Promote(paid));
            other.Abandon(foreign);
            Assert.That(session.Advance(paid, 1), Is.EqualTo(!sibling));
            Assert.That(session.ProcessedThrough, Is.EqualTo(new FineOuterTime(absolute.Milliseconds, 0)));
            Assert.That(session.Ready(assignment), Is.True);
            Assert.That(session.Effects, Is.Empty);
            Assert.That(session.Roster.Single(a => a.Id == athlete.Id).Health, Is.EqualTo(hp));
            session.Abandon(paid);
            Assert.Throws<InvalidOperationException>(() => session.Promote(paid));

            var forged = session.Begin();
            while (!session.Advance(forged, 1)) { }
            // Inject an otherwise legal injury which this trap did not authorize.
            var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            object transaction = typeof(FineDetachedForeground).GetField("current", flags).GetValue(session);
            object working = transaction.GetType().GetField("Working", flags).GetValue(transaction);
            var expeditions = (System.Collections.IDictionary)working.GetType().GetField("Expeditions", flags).GetValue(working);
            var expedition = expeditions.Values.Cast<object>().Single();
            var motion = (FineMotion)expedition.GetType().GetField("Motion", flags).GetValue(expedition);
            var unrelated = motion.InspectCommitted().First(a => a.Id != athlete.Id);
            motion.ApplyDamage(unrelated.Id, 1);
            Assert.That(Assert.Throws<InvalidOperationException>(() => session.Promote(forged)).Message,
                Is.EqualTo("fine.foreground.invalid_delta"));
            Assert.That(session.Ready(assignment), Is.True);
            Assert.That(session.Effects, Is.Empty);

            var valid = session.Begin();
            while (!session.Advance(valid, 1)) { }
            session.Promote(valid);
            Assert.That(session.ProcessedThrough, Is.EqualTo(absolute));
            Assert.That(session.ClosedThrough, Is.EqualTo(absolute.Milliseconds));
            var effect = session.Effects.Single(e => e.Contact.Trigger.AssignmentId == assignment);
            if (sibling)
            {
                Assert.That(session.Effects.Select(e => e.Contact.Trigger.AssignmentId), Is.EqualTo(new[] { assignment, siblingAssignment }));
                var afterSpike = session.Effects.Last();
                Assert.That(afterSpike.At, Is.EqualTo(effect.At));
                Assert.That(afterSpike.Contact.Actor, Is.EqualTo(effect.Contact.Actor));
                Assert.That(afterSpike.HealthBefore, Is.EqualTo(effect.HealthAfter));
                Assert.That(afterSpike.Reason, Is.EqualTo(FineTrapResolution.Activated));
                Assert.That(afterSpike.AppliedDamage, Is.Zero);
                Assert.That(session.Ready(siblingAssignment), Is.False);
            }
            Assert.That(effect.Reason, Is.EqualTo(FineTrapResolution.Activated));
            Assert.That(effect.HealthBefore, Is.EqualTo(hp));
            Assert.That(effect.AppliedDamage, Is.EqualTo(Math.Min(hp, effect.Damage)));
            Assert.That(session.Ready(assignment), Is.False);
            Assert.That(session.PaymentBasis(assignment), Is.EqualTo(basis));
            Assert.That(session.CorpseAt(reached.CommittedPose), Is.EqualTo(effect.HealthAfter == 0));
            if (width == 1) { Assert.That(effect.AppliedDamage, Is.Zero); Assert.That(effect.HeatPressure, Is.LessThan(0)); }
            else Assert.That(effect.AppliedDamage, Is.GreaterThan(0));
            Assert.Throws<InvalidOperationException>(() => session.Promote(valid));

            long originalTicks = session.TotalTicks;
            double originalMana = session.Wallet;
            Drain();
            Observe(10000);
            var tick = session.Begin();
            Assert.That(session.Advance(tick, 1), Is.True);
            Assert.That(session.TotalTicks, Is.EqualTo(originalTicks));
            Assert.That(session.Wallet, Is.EqualTo(originalMana));
            var tickTx = typeof(FineDetachedForeground).GetField("current", flags).GetValue(session);
            object tickWorking = tickTx.GetType().GetField("Working", flags).GetValue(tickTx);
            var tickRuntime = (SaveData)tickWorking.GetType().GetField("Runtime", flags).GetValue(tickWorking);
            tickRuntime.structureRuntime.ManaReserve += 1;
            Assert.That(Assert.Throws<InvalidOperationException>(() => session.Promote(tick)).Message,
                Is.EqualTo("fine.foreground.invalid_delta"));
            Assert.That(session.Wallet, Is.EqualTo(originalMana));
            var honestTick = session.Begin();
            Assert.That(session.Advance(honestTick, 1), Is.True);
            session.Promote(honestTick);
            Assert.That(session.TotalTicks, Is.EqualTo(originalTicks + 1));
            var passive = new CanonicalPassiveManaService(h.Inputs.Passive, h.Inputs.Economy, new FormulaEngine(),
                fixture.Profile.Canonical.Spatial, h.Inputs.Bootstrap.tickSeconds);
            var rate = passive.ResolveRate(h.Current, h.Inputs.Configuration);
            Assert.That(rate.RuleResolved, Is.True);
            double credited = Math.Min(passive.ManaCapacity, originalMana + rate.ManaPerHour / 3600 * passive.TickSeconds);
            Assert.That(session.Wallet, Is.EqualTo(credited).Within(0.000000001));
            Assert.That(session.ClosedThrough, Is.EqualTo(10000));
            Assert.That(h.Current.totalTicks, Is.EqualTo(originalTicks));

            var timer = System.Diagnostics.Stopwatch.StartNew();
            long priorAlloc = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(session.VerifyReference(1, out int cuts, out int retainedInputs, out int bytes), Is.True);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - priorAlloc;
            timer.Stop();
            Assert.That(session.VerifyReference(7, out int widerCuts, out int widerInputs, out int widerBytes), Is.True);
            Assert.That((widerCuts, widerInputs, widerBytes), Is.EqualTo((cuts, retainedInputs, bytes)));
            TestContext.WriteLine($"reference replay: cuts={cuts} inputs={retainedInputs} projection-bytes={bytes} us={timer.Elapsed.TotalMilliseconds * 1000:F0} managed-thread-bytes={allocated}");
            CollectionAssert.AreEqual(original, h.Service.CanonicalSession.GetCurrentBytes());
            CollectionAssert.AreEqual(original, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
            Assert.That(h.Current.trapApparatus.IsReady(assignment), Is.True);
            TestContext.WriteLine($"{option} steps={path.Length} reached-us={reached.ReachedAt} due-us={reached.Due} HP={effect.HealthBefore}->{effect.HealthAfter} nominal={effect.Damage} paid-basis={basis} horizon={horizon}");

            if (corridor) VerifyVacancyAndRecovery();
            var previousRoot = session.Begin();
            var currentWallet = h.Service.SetQaMana(h.Current, !funded);
            Assert.That(currentWallet.IsSuccess, Is.True, currentWallet.Reason);
            Assert.That(h.Service.CanonicalSession.GetCurrentBytes(), Is.Not.EqualTo(original));
            Assert.Throws<InvalidOperationException>(() => session.Advance(previousRoot, 1));
            Assert.That(session.Ready(assignment), Is.EqualTo(corridor));

            void VerifyVacancyAndRecovery()
            {
                var placedActors = new HashSet<string>(StringComparer.Ordinal);
                int privatePauses = 0;
                while (placedActors.Count < session.Roster.Length)
                {
                    var bodies = session.Roster;
                    var member = bodies.Where(a => !placedActors.Contains(a.Id))
                        .OrderByDescending(a => a.Anchor.Y).ThenBy(a => a.Id, StringComparer.Ordinal).First();
                    var blocked = new HashSet<FineCell>(bodies.Where(a => a.Id != member.Id).SelectMany(a => a.Mask.At(a.Anchor)));
                    var frontier = new Queue<FineCell>();
                    var parents = new Dictionary<FineCell, FineCell> { [member.Anchor] = member.Anchor };
                    frontier.Enqueue(member.Anchor);
                    while (frontier.Count > 0)
                    {
                        var from = frontier.Dequeue();
                        for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            if (dx == 0 && dy == 0 || !geometry.CanStep(member.Mask, from, dx, dy)) continue;
                            var to = from.Offset(dx, dy);
                            if (parents.ContainsKey(to) ||
                                FineTranslation.ExposedCells(member.Mask, from, dx, dy).Overlaps(blocked)) continue;
                            parents.Add(to, from);
                            frontier.Enqueue(to);
                        }
                    }
                    var goal = parents.Keys.Where(a => member.Mask.At(a).All(cell =>
                        geometry.Region(cell) == session.CompletionRegion)).OrderByDescending(a => a.Y).ThenByDescending(a => a.X).First();
                    var walk = new List<FineCell> { goal };
                    while (!walk.Last().Equals(member.Anchor)) walk.Add(parents[walk.Last()]);
                    walk.Reverse();
                    for (int i = 1; i < walk.Count; i++)
                    {
                        session.StartStep(member.Id, walk[i].X - walk[i - 1].X, walk[i].Y - walk[i - 1].Y);
                        long due = session.NextLocalDeadline.Value;
                        Observe((due + 999) / 1000);
                        DrainDeparture();
                        while (session.NextLocalDeadline.HasValue && session.Occupied)
                        {
                            Observe((session.NextLocalDeadline.Value + 999) / 1000);
                            DrainDeparture();
                        }
                        if (!session.Occupied) break;
                        Assert.That(session.TerminalCount, Is.Zero);
                        Assert.That(session.Ready(assignment), Is.False, "Occupied floors cannot restore independently");
                    }
                    placedActors.Add(member.Id);
                    if (!session.Occupied) break;
                }
                Assert.That(session.Occupied, Is.False);
                Assert.That(privatePauses, Is.GreaterThanOrEqualTo(2));
                Assert.That(session.RetiredAt.IsInitialized, Is.True);
                Assert.That(session.Roster.All(a => a.Mask.At(a.Anchor).All(p => geometry.Region(p) == session.CompletionRegion)), Is.True);
                Assert.That(session.TerminalCount, Is.EqualTo(1));
                Assert.That(session.ClearedRooms, Is.EqualTo(1));
                var terminal = session.CompletedRun;
                Assert.That(terminal.At, Is.EqualTo(session.RetiredAt));
                Assert.That(terminal.Reason, Is.EqualTo("run.reason.success"));
                Assert.That(terminal.Success, Is.True);
                Assert.That(terminal.Roster.Select(member => (member.Id, member.Health)),
                    Is.EquivalentTo(session.Roster.Select(actor => (actor.Id, actor.Health))));
                Assert.That(terminal.Mana.Credited, Is.Zero);
                Assert.That(session.RestorationSpent, Is.EqualTo(funded ? 4 : 0));
                Assert.That(session.Ready(assignment), Is.EqualTo(funded));
                Assert.That(session.PaymentBasis(assignment), Is.EqualTo(basis));
                Assert.That(session.VerifyReference(1, out var retiredCuts, out _, out var retiredBytes), Is.True);
                Assert.That(session.VerifyReference(7, out var wideRetiredCuts, out _, out var wideRetiredBytes), Is.True);
                Assert.That((retiredCuts, retiredBytes), Is.EqualTo((wideRetiredCuts, wideRetiredBytes)));
                TestContext.WriteLine($"terminal: at={session.RetiredAt.Milliseconds}.{session.RetiredAt.SubMillisecond:D3} ms restoration={session.RestorationSpent} cuts={retiredCuts} bytes={retiredBytes}");
                long nextTick = (horizon / 10000 + 1) * 10000;
                if (!funded) nextTick += 300000;
                Observe(nextTick);
                Drain();
                Assert.That(session.Ready(assignment), Is.True);
                Assert.That(session.TerminalCount, Is.EqualTo(1));
                Assert.That(session.CompletedRun, Is.SameAs(terminal));
                Assert.That(session.RestorationSpent, Is.EqualTo(4));
                Assert.Throws<InvalidOperationException>(() => session.StartStep(athlete.Id, 1, 0));
                CollectionAssert.AreEqual(original, h.Service.CanonicalSession.GetCurrentBytes());
                CollectionAssert.AreEqual(original, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));

                void DrainDeparture()
                {
                    while (!session.ProcessedThrough.Equals(session.AcceptedThrough))
                    {
                        var token = session.Begin();
                        while (!session.Advance(token, 1))
                        {
                            privatePauses++;
                            Assert.That(session.Occupied, Is.True);
                            Assert.That(session.TerminalCount, Is.Zero);
                            Assert.That(session.CompletedRun, Is.Null);
                            Assert.That(session.Ready(assignment), Is.False);
                            Assert.That(session.RestorationSpent, Is.Zero);
                        }
                        session.Promote(token);
                    }
                }
            }

            FineDetachedForeground Open(FineCell local)
            {
                var addresses = new List<FineDetachedForeground.Address> {
                    new FineDetachedForeground.Address(assignment, local, CardinalOrientation.Zero, corridor ? 0 : (int?)null)
                };
                if (sibling) addresses.Add(new FineDetachedForeground.Address(siblingAssignment, local.Offset(width, 0),
                    CardinalOrientation.Zero));
                return h.Service.OpenDetachedFineForeground(manifest, addresses, automaticMovement: false);
            }

            void Observe(long next)
            {
                horizon = next;
                h.Wall.Seconds = 100 + next / 1000;
                h.Wall.Fraction = (int)((next % 1000) * 10000 + 1);
                session.Observe();
                Assert.That(session.AcceptedThrough.Milliseconds, Is.EqualTo(next));
            }

            void Drain()
            {
                while (!session.ProcessedThrough.Equals(session.AcceptedThrough))
                {
                    var token = session.Begin();
                    while (!session.Advance(token, 1)) { }
                    session.Promote(token);
                }
            }

            (int Dx, int Dy)[] FindReachedPath(out FineMotion.ActorDefinition actor, out FineCell location)
            {
                foreach (var member in initial.OrderByDescending(a => a.Anchor.X + a.Anchor.Y))
                {
                    var blocked = new HashSet<FineCell>(initial.Where(a => a.Id != member.Id)
                        .SelectMany(a => a.Mask.At(a.Anchor)));
                    var queue = new Queue<FineCell>();
                    var parents = new Dictionary<FineCell, FineCell> { [member.Anchor] = member.Anchor };
                    queue.Enqueue(member.Anchor);
                    while (queue.Count > 0)
                    {
                        var from = queue.Dequeue();
                        for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            if ((dx == 0 && dy == 0) || !geometry.CanStep(member.Mask, from, dx, dy)) continue;
                            var exposure = FineTranslation.ExposedCells(member.Mask, from, dx, dy);
                            if (exposure.Overlaps(blocked)) continue;
                            var to = from.Offset(dx, dy);
                            var path = new List<FineCell> { to, from };
                            while (!path.Last().Equals(member.Anchor)) path.Add(parents[path.Last()]);
                            path.Reverse();
                            if (dx != 0 && dy != 0)
                            {
                                var prior = new HashSet<FineCell>(member.Mask.At(from));
                                for (int i = 1; i < path.Count - 1; i++)
                                    prior.UnionWith(FineTranslation.ExposedCells(member.Mask, path[i - 1],
                                        path[i].X - path[i - 1].X, path[i].Y - path[i - 1].Y));
                                var found = zones.FirstOrDefault(zone => zone.Value.Overlaps(exposure) && !zone.Value.Overlaps(prior) &&
                                    (!sibling || exposure.Contains(SiblingAt(zone.Key)) && !prior.Contains(SiblingAt(zone.Key))));
                                if (found.Value != null)
                                {
                                    actor = member;
                                    location = found.Key;
                                    return path.Skip(1).Select((p, i) => (p.X - path[i].X, p.Y - path[i].Y)).ToArray();
                                }
                            }
                            if (parents.ContainsKey(to)) continue;
                            parents.Add(to, from);
                            queue.Enqueue(to);
                        }
                    }
                }
                throw new InvalidOperationException("No lawful diagonal trap exposure in the authored route");
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FineDetachedForegroundCollectsReusableNodeAtActualArrivalWithoutTraps(bool withLoot)
        {
            var fixture = AuthoredFineTrapFixture(MvpDungeonPlacementIds.ChillingSigilOptionId, false);
            var layout = fixture.State.Floors.Single();
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Unassign(
                layout.RoomContents.Assignments.Single().AssignmentId, layout.FloorInstanceId)));
            if (withLoot)
                PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.LootNodeCategoryId,
                    MvpDungeonPlacementIds.HiddenCacheOptionId);
            var h = new Harness(traps: true, monsterology: true, preparedFixture: fixture);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            var floor = h.Current.validatedCanonicalSpatialState.Floors.Single();
            var source = h.Service.CanonicalSession.GetCurrentBytes();
            var local = new FineCell(5, 5);
            var anchors = floor.RoomContents.Assignments.Select(assignment =>
                new FineDetachedForeground.Address(assignment.AssignmentId, local, CardinalOrientation.Zero));
            var manifest = File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
            var session = h.Service.OpenDetachedFineForeground(manifest, anchors, automaticMovement: false);
            if (!withLoot)
            {
                Assert.That(session.Roster, Is.Not.Empty);
                Assert.That(session.CarriedLoot, Is.Zero);
                Assert.That(session.VerifyReference(1, out _, out _, out _), Is.True);
                return;
            }

            var room = floor.Layout.Rooms.Single();
            var shape = h.F.Production.Catalog.Rooms.Single(x => x.RoomDefinitionId == room.RoomDefinitionId).GrossFootprint;
            var node = new HashSet<FineCell>(from x in Enumerable.Range(0, 2) from y in Enumerable.Range(0, 2)
                select FineProjection.ToFloor(local.Offset(x, y), shape.Width * FineProjection.Scale,
                    shape.Height * FineProjection.Scale, room.Anchor, room.Orientation));
            Assert.That(node.All(cell => !session.Geometry.Walkable(cell)), Is.True);
            var actor = session.Roster.OrderByDescending(body => body.Anchor.Y).ThenBy(body => body.Id, StringComparer.Ordinal).First();
            var occupied = new HashSet<FineCell>(session.Roster.Where(body => body.Id != actor.Id)
                .SelectMany(body => body.Mask.At(body.Anchor)));
            var moves = new[] { new FineCell(0, 1), new FineCell(1, 0), new FineCell(-1, 0), new FineCell(0, -1) };
            var reached = new Dictionary<FineCell, FineCell> { { actor.Anchor, actor.Anchor } };
            var frontier = new Queue<FineCell>();
            frontier.Enqueue(actor.Anchor);
            FineCell? target = null;
            while (frontier.Count != 0 && !target.HasValue)
            {
                var here = frontier.Dequeue();
                if (FinePlacement.HasCardinalAccess(session.Geometry, actor.Mask.At(here), node))
                {
                    target = here;
                    break;
                }
                foreach (var step in moves)
                {
                    var next = here.Offset(step.X, step.Y);
                    if (reached.ContainsKey(next) || !session.Geometry.CanStep(actor.Mask, here, step.X, step.Y) ||
                        FineTranslation.ExposedCells(actor.Mask, here, step.X, step.Y).Overlaps(occupied)) continue;
                    reached.Add(next, here);
                    frontier.Enqueue(next);
                }
            }
            Assert.That(target.HasValue, Is.True);
            var path = new List<FineCell>();
            for (var at = target.Value; !at.Equals(actor.Anchor); at = reached[at]) path.Add(at);
            path.Add(actor.Anchor);
            path.Reverse();
            for (int i = 1; i < path.Count; i++) Step(path[i - 1], path[i]);
            Assert.That(session.CarriedLoot, Is.Zero, "Physical arrival starts a timed attempt");
            Assert.Throws<InvalidOperationException>(() => session.StartStep(actor.Id, 0, -1));
            AdvanceToDeadline();
            int value = session.CarriedLoot;
            Assert.That(value, Is.Positive);
            Step(path.Last(), path[path.Count - 2]);
            Step(path[path.Count - 2], path.Last());
            Assert.That(session.NextLocalDeadline, Is.Null);
            Assert.That(session.CarriedLoot, Is.EqualTo(value));
            Assert.That(session.VerifyReference(3, out _, out _, out _), Is.True);
            CollectionAssert.AreEqual(source, h.Service.CanonicalSession.GetCurrentBytes());
            CollectionAssert.AreEqual(source, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));

            void Step(FineCell from, FineCell to)
            {
                session.StartStep(actor.Id, to.X - from.X, to.Y - from.Y);
                AdvanceToDeadline();
            }

            void AdvanceToDeadline()
            {
                long at = (session.NextLocalDeadline.Value + 999) / 1000;
                h.Wall.Seconds = 100 + at / 1000;
                h.Wall.Fraction = (int)((at % 1000) * 10000 + 1);
                session.Observe();
                while (!session.ProcessedThrough.Equals(session.AcceptedThrough))
                {
                    object token = session.Begin();
                    while (!session.Advance(token, 1)) { }
                    session.Promote(token);
                }
            }
        }


        [TestCase(MvpDungeonPlacementIds.GoblinOptionId, false, 1, false)]
        [TestCase(MvpDungeonPlacementIds.SkeletonOptionId, false, 1, false)]
        [TestCase(MvpDungeonPlacementIds.GoblinOptionId, true, 1, false)]
        [TestCase(MvpDungeonPlacementIds.SkeletonOptionId, true, 1, false)]
        [TestCase(MvpDungeonPlacementIds.SkeletonOptionId, true, 5, false)]
        [TestCase(MvpDungeonPlacementIds.GoblinOptionId, false, 1, true)]
        public void FineDetachedForegroundConsumesPositiveOpportunityAndFightsStarterDefender(string option, bool automatic, int level, bool retreat)
        {
            var fixture = AuthoredFineTrapFixture(MvpDungeonPlacementIds.ChillingSigilOptionId, retreat);
            var initial = fixture.State.Floors.Single();
            if (!retreat)
                fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Unassign(
                    initial.RoomContents.Assignments.Single().AssignmentId, initial.FloorInstanceId)));
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.MonsterCategoryId, option);
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.HiddenCacheOptionId);
            var h = new Harness(traps: true, monsterology: true, preparedFixture: fixture);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            if (level > 1)
            {
                h.Service.ConfigureStructuralRemovalPolicy(h.F.RemovalPolicy);
                var advance = MonsterologyAdvance(h.Current, level);
                var quote = h.Service.PreviewImmediateMonsterAdvancement(h.Current, advance);
                Assert.That(quote.IsAffordable, Is.True, quote.Reason);
                var applied = h.Service.AdvanceMonsterImmediately(h.Current, advance, quote.MonsterProgressionCost,
                    quote.RequiredReserveAfter, () => new GateEvaluationInput(RestrictedActionType.Purchase, true, false));
                Assert.That(applied.IsSuccess, Is.True, applied.Reason);
            }
            var issued = h.Service.AdvanceForeground(h.Current,
                h.Time.CaptureForegroundObservation(h.Service.CanonicalSession), h.Inputs.Bootstrap.tickSeconds,
                (_, __) => Assert.Fail("The initial opportunity is issued before the first tick."));
            Assert.That(issued.IsSuccess, Is.True, issued.Reason);
            long due = h.Current.livingDungeon.Scheduler.NextOpportunityTime.Value;
            var floor = h.Current.validatedCanonicalSpatialState.Floors.Single();
            var defender = floor.RoomContents.Assignments.Single(assignment => assignment.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId);
            var loot = floor.RoomContents.Assignments.Single(assignment => assignment.CategoryId == MvpDungeonPlacementIds.LootNodeCategoryId);
            var defenderLocal = new FineCell(5, 5);
            var manifest = File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
            var root = h.Service.CanonicalSession.GetCurrentBytes();
            var session = h.Service.OpenDetachedFineForeground(manifest, new[] {
                new FineDetachedForeground.Address(defender.AssignmentId, defenderLocal, CardinalOrientation.Zero),
                new FineDetachedForeground.Address(loot.AssignmentId, new FineCell(0, 0), CardinalOrientation.Zero)
            }, admitImmediately: false, automaticMovement: automatic);
            int sequence = session.NextSequence;
            long ordinal = session.OpportunityOrdinal;
            Advance(due - 1);
            Assert.That(session.NextSequence, Is.EqualTo(sequence));
            Assert.That(session.FloorFor(sequence), Is.Null);
            Advance(due);
            Assert.That(session.NextSequence, Is.EqualTo(sequence + 1));
            Assert.That(session.OpportunityOrdinal, Is.EqualTo(ordinal + 1));
            Assert.That(session.OriginFor(sequence), Is.EqualTo(new FineOuterTime(due, 0)));
            Assert.That(session.FloorFor(sequence), Is.EqualTo(floor.FloorInstanceId));
            var body = session.Roster.Single(actor => !actor.Adventurer);
            var start = session.DefenderCondition(defender.AssignmentId);
            Assert.That(start.Level, Is.EqualTo(level));
            Assert.That(body.Health, Is.EqualTo(start.Health));
            var stats = h.Inputs.Progression.Combat.Resolve(option, start.Level, requireEnabled: true);
            Assert.That(start.Health, Is.LessThanOrEqualTo(stats.MaxHealth));
            if (automatic)
            {
                Assert.That(session.ObservedDefenders, Is.Empty, "An unopened room gives no knowledge of its exact defender.");
                var forward = System.Diagnostics.Stopwatch.StartNew();
                Advance(due + 120000);
                forward.Stop();
                Assert.That(session.CompletedCombatActions, Is.Positive);
                Assert.That(session.FirstRangedSpacing, Is.GreaterThan(2), "Starter ranged or manifested attacks use their authored reach.");
                TestContext.WriteLine($"first ranged or manifested squared spacing={session.FirstRangedSpacing}");
                TestContext.WriteLine($"terminal={session.CompletedRun?.Reason}, withdrawal={session.RetreatProgress}, " +
                    $"steps queried={session.NavigationWork}, forward-ms={forward.Elapsed.TotalMilliseconds:F2}, " +
                    string.Join(" ", session.Roster.Select(actor =>
                        $"{actor.Id}@{actor.Anchor.X},{actor.Anchor.Y}:{session.Geometry.Region(actor.Anchor)}")));
                Assert.That(session.CompletedRun, Is.Not.Null);
                var receipt = session.CompletedRun;
                Assert.That(receipt.Mana.AdventurerSpillMana + receipt.Mana.MonsterSpillMana, Is.Positive);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                Assert.That(session.VerifyReference(11, out int cuts, out int observations, out int projected, reverseParties: true), Is.True);
                watch.Stop();
                Assert.That(observations, Is.EqualTo(1), "Consecutive authenticated horizons retain only the latest endpoint");
                TestContext.WriteLine($"live cuts={cuts}, projection subset bytes={projected}, replay-ms={watch.Elapsed.TotalMilliseconds:F2}");
                CollectionAssert.AreEqual(root, h.Service.CanonicalSession.GetCurrentBytes());
                return;
            }

            var actor = session.Roster.Where(b => b.Adventurer).OrderByDescending(b => b.Anchor.Y)
                .ThenBy(b => b.Id, StringComparer.Ordinal).First();
            var occupied = new HashSet<FineCell>(session.Roster.Where(b => b.Id != actor.Id).SelectMany(b => b.Mask.At(b.Anchor)));
            var defenderCells = new HashSet<FineCell>(body.Mask.At(body.Anchor));
            var queue = new Queue<FineCell>();
            var prev = new Dictionary<FineCell, FineCell> { { actor.Anchor, actor.Anchor } };
            queue.Enqueue(actor.Anchor);
            FineCell? target = null;
            var steps = new[] { new FineCell(0, 1), new FineCell(1, 0), new FineCell(-1, 0), new FineCell(0, -1) };
            while (queue.Count != 0 && !target.HasValue)
            {
                var here = queue.Dequeue();
                if (actor.Mask.At(here).All(cell => session.Geometry.Region(cell) == body.Station) &&
                    FinePlacement.HasCardinalAccess(session.Geometry, actor.Mask.At(here), defenderCells))
                {
                    target = here;
                    break;
                }
                foreach (var move in steps)
                {
                    var next = here.Offset(move.X, move.Y);
                    if (prev.ContainsKey(next) || !session.Geometry.CanStep(actor.Mask, here, move.X, move.Y) ||
                        FineTranslation.ExposedCells(actor.Mask, here, move.X, move.Y).Overlaps(occupied)) continue;
                    prev.Add(next, here);
                    queue.Enqueue(next);
                }
            }
            Assert.That(target.HasValue, Is.True);
            var path = new List<FineCell>();
            for (var at = target.Value; !at.Equals(actor.Anchor); at = prev[at]) path.Add(at);
            path.Add(actor.Anchor);
            path.Reverse();
            for (int index = 1; index < path.Count; index++)
            {
                session.StartStep(actor.Id, path[index].X - path[index - 1].X, path[index].Y - path[index - 1].Y);
                Advance(due + (session.NextLocalDeadline.Value + 999) / 1000);
                if (retreat && session.NextCombatDeadline.HasValue)
                {
                    // The private fixture can stop supplying ordinary moves. It
                    // cannot order a retreat or grant a terminal receipt.
                    for (int j = index; j > Math.Max(0, index - 2); j--)
                    {
                        session.StartStep(actor.Id, path[j - 1].X - path[j].X, path[j - 1].Y - path[j].Y);
                        Advance(due + (session.NextLocalDeadline.Value + 999) / 1000);
                    }
                    Advance(due + 120000, sliceRetreat: true);
                    Assert.That(session.CompletedRun, Is.Not.Null, $"No terminal receipt. Retreat state: {session.RetreatProgress}");
                    Assert.That(session.CompletedRun.Reason, Is.EqualTo(RunSimulationService.IneffectiveCombatReasonKey));
                    Assert.That(session.CompletedRun.Success, Is.False);
                    Assert.That(session.CompletedRun.Rooms.Any(room => room.Cleared), Is.False);
                    Assert.That(session.FloorKnowledge.Records, Is.Empty);
                    Assert.That(session.RetreatProgress, Is.EqualTo(FineReturnProgress.ArrivedAtEntrance));
                    Assert.That(session.Roster.All(member => !member.Adventurer || member.Mask.At(member.Anchor)
                        .All(cell => session.Geometry.Region(cell) == session.Geometry.EntranceRegion)), Is.True);
                    Assert.That(session.DefenderCondition(defender.AssignmentId).Health, Is.EqualTo(start.Health));
                    Assert.That(session.VerifyReference(9, out _, out _, out _), Is.True);
                    CollectionAssert.AreEqual(root, h.Service.CanonicalSession.GetCurrentBytes());
                    return;
                }
                if (session.CompletedCombatActions != 0) break;
            }
            Assert.That(retreat, Is.False, "The fixture never established the combat that would trigger retreat.");
            if (session.CompletedCombatActions == 0)
                Advance(due + (session.NextLocalDeadline.Value + 999) / 1000);
            Assert.That(session.CompletedCombatActions, Is.Positive);
            var live = session.DefenderCondition(defender.AssignmentId);
            Assert.That(session.Roster.Where(b => b.Id == body.Id).Select(b => b.Health).DefaultIfEmpty(0).Single(),
                Is.EqualTo(live.Health));
            Assert.That(session.VerifyReference(1, out _, out _, out _), Is.True);
            Assert.That(session.VerifyReference(11, out _, out _, out _), Is.True);
            CollectionAssert.AreEqual(root, h.Service.CanonicalSession.GetCurrentBytes());

            void Advance(long at, bool sliceRetreat = false)
            {
                h.Wall.Seconds = 100 + at / 1000;
                h.Wall.Fraction = (int)((at % 1000) * 10000 + 1);
                session.Observe();
                bool interrupted = false, storageExhausted = false;
                while (!session.ProcessedThrough.Equals(session.AcceptedThrough))
                {
                    object token = session.Begin();
                    var before = session.ProcessedThrough;
                    if (sliceRetreat && !storageExhausted)
                    {
                        try
                        {
                            while (!session.Advance(token, 64, 1, retreatStateCapacity: 1))
                                Assert.That(session.ProcessedThrough, Is.EqualTo(before));
                            session.Promote(token);
                            continue;
                        }
                        catch (InvalidOperationException error) when (error.Message == "fine.foreground.retreat_storage_exhausted")
                        {
                            storageExhausted = true;
                            Assert.That(session.ProcessedThrough, Is.EqualTo(before));
                            Assert.Throws<InvalidOperationException>(() => session.Promote(token));
                        }
                    }
                    while (!session.Advance(token, sliceRetreat ? 64 : 1, sliceRetreat ? 1 : 256))
                    {
                        if (!sliceRetreat || interrupted) continue;
                        Assert.That(session.ProcessedThrough, Is.EqualTo(before));
                        var error = Assert.Throws<InvalidOperationException>(() => session.Promote(token));
                        Assert.That(error.Message, Is.EqualTo("fine.foreground.incomplete_boundary"));
                        session.Abandon(token);
                        interrupted = true;
                        token = session.Begin();
                    }
                    session.Promote(token);
                }
                if (sliceRetreat)
                {
                    Assert.That(interrupted, Is.True, "The retreat must exercise a genuine computation pause.");
                    Assert.That(storageExhausted, Is.True, "A one-state grant must report technical exhaustion explicitly.");
                }
            }
        }


        [TestCase(false)]
        [TestCase(true)]
        public void FineDetachedForegroundReconstructsAutonomousStarterExpedition(bool withLoot)
        {
            var fixture = AuthoredFineTrapFixture(MvpDungeonPlacementIds.ChillingSigilOptionId, false);
            var initial = fixture.State.Floors.Single();
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Unassign(
                initial.RoomContents.Assignments.Single().AssignmentId, initial.FloorInstanceId)));
            if (withLoot)
                PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.LootNodeCategoryId,
                    MvpDungeonPlacementIds.HiddenCacheOptionId);
            var h = new Harness(traps: true, monsterology: true, preparedFixture: fixture);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            var floor = h.Current.validatedCanonicalSpatialState.Floors.Single();
            var addresses = floor.RoomContents.Assignments.Select(assignment =>
                new FineDetachedForeground.Address(assignment.AssignmentId, new FineCell(5, 5), CardinalOrientation.Zero));
            byte[] captured = h.Service.CanonicalSession.GetCurrentBytes();
            var session = h.Service.OpenDetachedFineForeground(
                File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json"), addresses);
            Assert.Throws<InvalidOperationException>(() => session.StartStep(session.Roster[0].Id, 0, 1));
            h.Wall.Seconds = 220;
            session.Observe();
            int cuts = 0;
            while (!session.ProcessedThrough.Equals(session.AcceptedThrough))
            {
                Assert.That(++cuts, Is.LessThan(1100));
                var token = session.Begin();
                while (!session.Advance(token, 3)) { }
                session.Promote(token);
            }
            Assert.That(session.NavigationWork, Is.Positive);
            Assert.That(session.CommunicationEvents, Is.Positive);
            TestContext.WriteLine($"autonomous processed={session.ProcessedThrough.Milliseconds}, cuts={cuts}, next={session.NextLocalDeadline}, " +
                string.Join(" ", session.Roster.Select(body =>
                    $"{body.Id}@{body.Anchor.X},{body.Anchor.Y}:{session.Geometry.Region(body.Anchor)}")));
            Assert.That(session.CompletedRun, Is.Not.Null, "The authenticated local planner must advance its own expedition to terminal.");
            Assert.That(session.CompletedRun.Reason, Is.EqualTo("run.reason.success"));
            Assert.That(session.CompletedRun.Success, Is.True);
            CollectionAssert.AreEqual(new[] { (0, 0, true) }, session.CompletedRun.Rooms);
            var learned = session.FloorKnowledge.Records.Single();
            Assert.That(learned.LastConfirmedRunId, Is.EqualTo(session.CompletedRun.RunId));
            if (withLoot)
            {
                Assert.That(session.CompletedRun.GeneratedLoot, Is.Positive);
                Assert.That(session.CompletedRun.ExtractedLoot, Is.Positive);
            }
            Assert.That(session.VerifyReference(1, out int replayCuts, out int inputs, out int projection), Is.True);
            Assert.That(inputs, Is.EqualTo(1), "Only the external clock observation is replay input");
            Assert.That(session.VerifyReference(11, out _, out _, out _), Is.True);
            TestContext.WriteLine($"endogenous cuts={replayCuts} evidence={projection} navigation queries={session.NavigationWork}");
            CollectionAssert.AreEqual(captured, h.Service.CanonicalSession.GetCurrentBytes());
        }


        [Test]
        public void FineDetachedForegroundHiddenStationDoesNotChangeUninformedMotion()
        {
            CollectionAssert.AreEqual(WalkBeforeDiscovery(new FineCell(4, 5)), WalkBeforeDiscovery(new FineCell(8, 8)));

            (string Actor, FineCell Cell, int Health)[] WalkBeforeDiscovery(FineCell station)
            {
                var fixture = AuthoredFineTrapFixture(MvpDungeonPlacementIds.ChillingSigilOptionId, false);
                var initial = fixture.State.Floors.Single();
                fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Unassign(
                    initial.RoomContents.Assignments.Single().AssignmentId, initial.FloorInstanceId)));
                PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId);
                var h = new Harness(traps: true, monsterology: true, preparedFixture: fixture);
                h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
                var item = h.Current.validatedCanonicalSpatialState.Floors.Single().RoomContents.Assignments.Single();
                var session = h.Service.OpenDetachedFineForeground(
                    File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json"),
                    new[] { new FineDetachedForeground.Address(item.AssignmentId, station, CardinalOrientation.Zero) });
                h.Wall.Fraction = 6000001;
                session.Observe();
                while (!session.ProcessedThrough.Equals(session.AcceptedThrough))
                {
                    var token = session.Begin();
                    while (!session.Advance(token, 1)) { }
                    session.Promote(token);
                }
                Assert.That(session.CompletedCombatActions, Is.Zero);
                Assert.That(session.ObservedDefenders, Is.Empty);
                Assert.That(session.NavigationWork, Is.Positive);
                return session.Roster.Where(body => body.Adventurer).Select(body => (body.Id, body.Anchor, body.Health)).ToArray();
            }
        }

        [Test]
        public void FineReferenceReconstructionPinsTheFractionalConfirmedCutWithWorkOwed()
        {
            var fixture = AuthoredFineTrapFixture(MvpDungeonPlacementIds.ChillingSigilOptionId, true);
            var h = new Harness(traps: true, monsterology: true, preparedFixture: fixture);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            var root = h.Service.CanonicalSession.GetCurrentBytes();
            var manifest = File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
            var session = h.Service.OpenDetachedFineForeground(manifest, Array.Empty<FineDetachedForeground.Address>(),
                automaticMovement: false);

            var party = session.Roster;
            var directions = new[] { (0, 1), (1, 0), (0, -1), (-1, 0) };
            var diagonals = new[] { (1, 1), (-1, 1), (1, -1), (-1, -1) };
            (string Id, int dx, int dy) step = default;
            foreach (var actor in party)
            {
                var blocked = new HashSet<FineCell>(party.Where(other => other.Id != actor.Id)
                    .SelectMany(other => other.Mask.At(other.Anchor)));
                bool Fits(FineCell origin, (int x, int y) move) =>
                    session.Geometry.CanStep(actor.Mask, origin, move.x, move.y) &&
                    !FineTranslation.ExposedCells(actor.Mask, origin, move.x, move.y).Overlaps(blocked);
                var previous = new Dictionary<FineCell, FineCell> { [actor.Anchor] = actor.Anchor };
                var frontier = new Queue<FineCell>();
                frontier.Enqueue(actor.Anchor);
                while (frontier.Count > 0 && step.Id == null)
                {
                    var anchor = frontier.Dequeue();
                    foreach (var diagonal in diagonals.Where(move => Fits(anchor, move)).Take(1))
                    {
                        step = (actor.Id, diagonal.Item1, diagonal.Item2);
                        var path = new List<FineCell> { anchor };
                        while (!path.Last().Equals(actor.Anchor)) path.Add(previous[path.Last()]);
                        path.Reverse();
                        for (int index = 1; index < path.Count; index++)
                        {
                            session.StartStep(actor.Id, path[index].X - path[index - 1].X, path[index].Y - path[index - 1].Y);
                            var cardinal = session.OriginFor(session.NextSequence - 1).AddMicroseconds(session.NextLocalDeadline.Value);
                            Observe(cardinal.Milliseconds + (cardinal.SubMillisecond == 0 ? 0 : 1));
                            while (!session.AcceptedThrough.Equals(session.ProcessedThrough))
                            {
                                var positioning = session.Begin();
                                while (!session.Advance(positioning, 3)) { }
                                session.Promote(positioning);
                            }
                        }
                    }
                    foreach (var move in directions)
                    {
                        var next = anchor.Offset(move.Item1, move.Item2);
                        if (previous.ContainsKey(next) || !Fits(anchor, move)) continue;
                        previous.Add(next, anchor);
                        frontier.Enqueue(next);
                    }
                }
                if (step.Id != null) break;
            }
            Assert.That(step.Id, Is.Not.Null, "The authored entrance must give a party member a legal diagonal from a reachable pose.");
            session.StartStep(step.Id, step.dx, step.dy);
            var due = session.OriginFor(session.NextSequence - 1).AddMicroseconds(session.NextLocalDeadline.Value);
            Assert.That(due.SubMillisecond, Is.Positive);
            string floor = session.OccupiedFloor;
            var before = session.ObserveConfirmedFloor(floor);
            var moving = before.Actors.Single(actor => actor.Body.Id == step.Id);
            Assert.That(moving.Transit.HasValue, Is.True);
            Assert.That(moving.Transit.Value.StartedAt, Is.EqualTo(before.ProcessedAt));
            Assert.That(moving.Transit.Value.DueAt, Is.EqualTo(due));
            var destination = moving.Body.Anchor.Offset(step.dx, step.dy);
            Assert.That(moving.Transit.Value.Destination, Is.EqualTo(destination));

            Observe(due.Milliseconds + 500);
            var token = session.Begin();
            while (!session.Advance(token, 1)) { }
            var unpromoted = session.ObserveConfirmedFloor(floor);
            Assert.That(unpromoted.ProcessedAt, Is.EqualTo(before.ProcessedAt));
            CollectionAssert.AreEqual(before.Actors.Select(actor => (actor.Body.Id, actor.Body.Anchor, actor.Transit?.DueAt)),
                unpromoted.Actors.Select(actor => (actor.Body.Id, actor.Body.Anchor, actor.Transit?.DueAt)));
            session.Promote(token);
            var reached = session.ObserveConfirmedFloor(floor).Actors.Single(actor => actor.Body.Id == step.Id);
            Assert.That(reached.Body.Anchor, Is.EqualTo(destination));
            Assert.That(reached.Transit, Is.Null);
            Assert.That(before.Actors.Single(actor => actor.Body.Id == step.Id).Transit.HasValue, Is.True);
            Assert.That(session.ProcessedThrough, Is.EqualTo(due));
            Assert.That(session.AcceptedThrough.CompareTo(due), Is.Positive);

            token = session.Begin();
            Assert.That(session.Advance(token, 1), Is.True, "The remaining interval is privately closed.");
            var reconstruction = session.BeginReferenceReconstruction();
            Assert.That(reconstruction.Continue(1, 1), Is.False);
            Assert.That(reconstruction.MatchesConfirmed, Is.False);
            Assert.That(session.ProcessedThrough, Is.EqualTo(due));
            session.Abandon(token);
            token = session.Begin();
            Assert.That(session.Advance(token, 3), Is.True);
            session.Promote(token);
            Assert.That(session.ProcessedThrough, Is.EqualTo(session.AcceptedThrough));

            int slices = 1;
            while (!reconstruction.Continue(1, 1)) Assert.That(++slices, Is.LessThan(100));
            Assert.That(reconstruction.MatchesConfirmed, Is.True, "The cursor compares against the pinned cut, not the advanced source.");
            Assert.That(reconstruction.RetainedInputs, Is.GreaterThanOrEqualTo(2));
            Assert.That(session.VerifyReference(7, out int closedCuts, out _, out _), Is.True);
            Assert.That(closedCuts, Is.EqualTo(reconstruction.Cuts + 1));
            CollectionAssert.AreEqual(root, h.Service.CanonicalSession.GetCurrentBytes());

            void Observe(long milliseconds)
            {
                h.Wall.Seconds = 100 + milliseconds / 1000;
                h.Wall.Fraction = (int)(milliseconds % 1000 * 10000 + 1);
                session.Observe();
            }
        }

        [Test]
        public void FineDetachedForegroundReconstructsTwoEndogenousExpeditionsAcrossVacancy()
        {
            var inputs = PhaseFourTestSupport.AuthoredInputs((config, _) => PhaseSixA4Tests.ForceDescent(config, true));
            var fixture = LivingDungeonTwoFloorTests.CreateAmendmentAOwnerFloorTwo(100, inputs, productionTrapRules: true);
            foreach (var floor in fixture.State.Floors.ToArray())
            foreach (var assignment in floor.RoomContents.Assignments.ToArray())
                fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Unassign(assignment.AssignmentId, floor.FloorInstanceId)));
            fixture = AuthoredFineTrapFixture(MvpDungeonPlacementIds.ChillingSigilOptionId, false, fixture);
            PhaseSixA4Tests.AddContent(fixture, 1, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId);
            var h = new Harness(traps: true, monsterology: true, preparedFixture: fixture, boundInputs: inputs);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            var floor1 = h.Current.validatedCanonicalSpatialState.Floors.Single(floor => floor.FloorIndex == 0);
            var floor2 = h.Current.validatedCanonicalSpatialState.Floors.Single(floor => floor.FloorIndex == 1);
            var defender = floor2.RoomContents.Assignments.Single();
            var source = h.Service.CanonicalSession.GetCurrentBytes();
            var manifest = File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
            var session = h.Service.OpenDetachedFineForeground(manifest, new[] {
                new FineDetachedForeground.Address(floor1.RoomContents.Assignments.Single().AssignmentId, new FineCell(0, 0), CardinalOrientation.Zero),
                new FineDetachedForeground.Address(defender.AssignmentId, new FineCell(5, 5), CardinalOrientation.Zero)
            });
            int first = session.NextSequence - 1;
            long secondAt = 0;
            int cuts = 0;
            bool interruptedKnowledge = false;
            const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            var privateTransaction = typeof(FineDetachedForeground).GetField("current", fields);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (session.FloorFor(first) == floor1.FloorInstanceId && secondAt < 90000)
            {
                secondAt += 1000;
                Advance(secondAt);
            }
            Assert.That(session.FloorFor(first), Is.EqualTo(floor2.FloorInstanceId), $"First departure at {secondAt}");
            int second = session.AdmitManual();
            Assert.That(second, Is.EqualTo(first + 1));
            Assert.That(session.FloorFor(second), Is.EqualTo(floor1.FloorInstanceId));
            Assert.That(session.OriginFor(second), Is.EqualTo(new FineOuterTime(secondAt, 0)));
            Assert.That(session.FloorFor(first), Is.EqualTo(floor2.FloorInstanceId));

            GC.Collect();
            long heapBefore = GC.GetTotalMemory(false);
            session.MeasureWork();
            Advance(secondAt + 150000);
            watch.Stop();
            long heapAfter = GC.GetTotalMemory(false);
            foreach (var entry in session.MeasuredWork())
                TestContext.WriteLine($"transaction {entry.Kind}: calls={entry.Calls}, inclusive-ms={entry.Milliseconds:F2}");
            TestContext.WriteLine($"managed occupied heap before={heapBefore}, after={heapAfter}; net sample, not allocations or peak");
            var elapsed = watch.ElapsedMilliseconds;
            Assert.That(interruptedKnowledge, Is.True);
            var firstReceipt = session.TerminalFor(first);
            var secondReceipt = session.TerminalFor(second);
            TestContext.WriteLine($"two-floor cuts={cuts}, forward-ms={elapsed}, first={firstReceipt?.Reason ?? session.FloorFor(first)}, " +
                $"second={secondReceipt?.Reason ?? session.FloorFor(second)}, readiness={session.DefenderCondition(defender.AssignmentId).Health}");
            if (firstReceipt == null || secondReceipt == null)
                foreach (var run in new[] { first, second })
                    TestContext.WriteLine($"run={run}, retreat={session.RetreatFor(run)}, next={session.LocalDeadlineFor(run)}: " +
                        string.Join(" ", session.RosterFor(run).Select(body => $"{body.Id}@{body.Anchor.X},{body.Anchor.Y}:{session.GeometryFor(run).Region(body.Anchor)}")));
            Assert.That(firstReceipt, Is.Not.Null, "The floor two incumbent must physically settle.");
            Assert.That(secondReceipt, Is.Not.Null, "The follower must resume through the genuine vacancy.");
            Assert.That(secondReceipt.At.CompareTo(firstReceipt.At), Is.Positive);
            Assert.That(firstReceipt.Reason, Is.EqualTo("run.reason.failed_threshold"));
            Assert.That(firstReceipt.Rooms.Any(room => room.Floor == 0 && !room.Cleared), Is.True);
            Assert.That(firstReceipt.Rooms.Count(room => room.Floor == 1 && room.Cleared), Is.EqualTo(2));
            Assert.That(firstReceipt.Transitions, Does.Contain((floor1.FloorInstanceId, floor2.FloorInstanceId, true)));
            Assert.That(secondReceipt.Transitions, Does.Contain((floor1.FloorInstanceId, floor2.FloorInstanceId, true)));
            var learned = session.FloorKnowledge.Records.Single(r => r.FloorInstanceId == floor2.FloorInstanceId);
            Assert.That(learned.LastConfirmedRunId, Is.EqualTo(firstReceipt.RunId),
                "The second expedition's stale capture must not erase or reconfirm the first report.");
            Assert.That(firstReceipt.Mana.AdventurerSpillMana + firstReceipt.Mana.MonsterSpillMana, Is.Positive);
            Assert.That(secondReceipt.Mana.AdventurerSpillMana + secondReceipt.Mana.MonsterSpillMana, Is.Positive,
                "The authenticated destination condition must include the defender restored before incoming occupation.");
            watch.Restart();
            Assert.That(session.VerifyReference(7, out int replayCuts, out int observations, out int bytes, reverseParties: true), Is.True);
            watch.Stop();
            Assert.That(observations, Is.EqualTo(3), "Only clock, deliberate admission and clock were supplied externally");
            TestContext.WriteLine($"two-floor replay-ms={watch.ElapsedMilliseconds}, replay-cuts={replayCuts}, projection-subset-bytes={bytes}");
            CollectionAssert.AreEqual(source, h.Service.CanonicalSession.GetCurrentBytes());

            void Advance(long through)
            {
                h.Wall.Seconds = 100 + through / 1000;
                h.Wall.Fraction = (int)((through % 1000) * 10000 + 1);
                session.Observe();
                while (!session.ProcessedThrough.Equals(session.AcceptedThrough))
                {
                    cuts++;
                    var token = session.Begin();
                    while (!session.Advance(token, 3)) { }
                    if (!interruptedKnowledge)
                    {
                        var tx = privateTransaction.GetValue(session);
                        var working = tx.GetType().GetField("Working", fields).GetValue(tx);
                        var runtime = (SaveData)working.GetType().GetField("Runtime", fields).GetValue(working);
                        if (runtime.sharedFloorKnowledge.Records.Any(record => record.FloorInstanceId == floor2.FloorInstanceId))
                        {
                            Assert.That(session.FloorKnowledge.Records.Any(record => record.FloorInstanceId == floor2.FloorInstanceId), Is.False);
                            Assert.That(session.TerminalFor(first), Is.Null);
                            session.Abandon(token);
                            Assert.That(session.FloorKnowledge.Records.Any(record => record.FloorInstanceId == floor2.FloorInstanceId), Is.False);
                            interruptedKnowledge = true;
                            token = session.Begin();
                            while (!session.Advance(token, 3)) { }
                        }
                    }
                    session.Promote(token);
                }
            }
        }


        [Test]
        public void FineDetachedForegroundReportsAnActuallyTraversedOptionalBranch()
        {
            var fixture = AuthoredFineTrapFixture(MvpDungeonPlacementIds.ChillingSigilOptionId, true);
            var floor = fixture.State.Floors.Single();
            var room = floor.Layout.Nodes.Single(node => node.Kind == FloorRouteNodeKind.Room);
            fixture.Runtime.completedResearch.ProjectIds = fixture.Runtime.completedResearch.ProjectIds
                .Append(BasicBranchingResearchAuthority.ResearchId).Distinct(StringComparer.Ordinal)
                .OrderBy(id => id, StringComparer.Ordinal).ToArray();
            var branch = OptionalBranchStructuralEditService.PreviewConstruction(fixture.State,
                new OptionalBranchConstructionRequest { FloorInstanceId = floor.FloorInstanceId, OriginNodeId = room.NodeId,
                    OriginConnectionPointId = "east", CorridorLength = 3 }, fixture.Runtime.completedResearch,
                fixture.BranchingResearch, fixture.Production, fixture.Configuration, fixture.Profile.Canonical);
            Assert.That(branch.IsValid, Is.True, string.Join(", ", branch.ReasonCodes));
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.ConstructBranch(branch)));
            floor = fixture.State.Floors.Single();
            var optional = floor.Layout.Edges.Single(edge => edge.Classification == RouteClassification.Optional);
            var passage = optional.CorridorTiles.OrderBy(cell => cell.X).ToArray();
            var draft = TransactionalDungeonDraft.Create(fixture.State, TransactionalRoomConstructionTests.Context(fixture),
                new PhaseSevenA4TransactionalEditorTests.Store());
            Assert.That(draft.AcceptRenovation(new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.ConnectBranch,
                FloorInstanceId = floor.FloorInstanceId, SourceNodeId = optional.SourceNodeId, TargetId = optional.EdgeId,
                Connections = new[] { new AuthoredRouteGeometry { SourcePointId = "east", DestinationPointId = "", Passage = passage } } }),
                Is.True, draft.Reason);
            TransactionalRoomConstructionTests.Flush(draft);
            fixture.Accept(fixture.Authority.CommitDungeonDraft(fixture.ActivePath, fixture.FileSystem, fixture.Session, fixture.Runtime, draft));

            var h = new Harness(traps: true, monsterology: true, preparedFixture: fixture);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            var root = h.Service.CanonicalSession.GetCurrentBytes();
            var manifest = File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
            var session = h.Service.OpenDetachedFineForeground(manifest, Array.Empty<FineDetachedForeground.Address>(), automaticMovement: false);
            int run = session.NextSequence - 1;
            var lead = session.Roster.OrderByDescending(body => body.Anchor.Y).ThenBy(body => body.Id, StringComparer.Ordinal).First();
            Walk(lead.Id, cell => session.Geometry.OptionalAt(cell) == (optional.OptionalBranchId, passage.Length));
            Assert.That(session.CompletedRun, Is.Null);
            foreach (var actor in session.Roster.OrderByDescending(body => body.Anchor.Y).ThenBy(body => body.Id, StringComparer.Ordinal))
                Walk(actor.Id, cell => session.Geometry.Region(cell) == session.CompletionFor(run));
            Assert.That(session.CompletedRun.Success, Is.True);
            CollectionAssert.AreEqual(new[] { (optional.OptionalBranchId, true, true) }, session.CompletedRun.Branches);
            Assert.That(session.BranchKnowledge.Records.Single().LastConfirmedRunId, Is.EqualTo(session.CompletedRun.RunId));
            Assert.That(session.VerifyReference(7, out _, out _, out _), Is.True);
            CollectionAssert.AreEqual(root, h.Service.CanonicalSession.GetCurrentBytes());

            void Walk(string id, Func<FineCell, bool> contains)
            {
                var actor = session.Roster.Single(member => member.Id == id);
                var blocked = new HashSet<FineCell>(session.Roster.Where(member => member.Id != id)
                    .SelectMany(member => member.Mask.At(member.Anchor)));
                var parents = new Dictionary<FineCell, FineCell> { [actor.Anchor] = actor.Anchor };
                var queue = new Queue<FineCell>();
                queue.Enqueue(actor.Anchor);
                while (queue.Count != 0)
                {
                    var from = queue.Dequeue();
                    foreach (var step in new[] { new FineCell(0, 1), new FineCell(1, 0), new FineCell(-1, 0), new FineCell(0, -1) })
                    {
                        var next = from.Offset(step.X, step.Y);
                        if (parents.ContainsKey(next) || !session.Geometry.CanStep(actor.Mask, from, step.X, step.Y) ||
                            FineTranslation.ExposedCells(actor.Mask, from, step.X, step.Y).Overlaps(blocked)) continue;
                        parents.Add(next, from);
                        queue.Enqueue(next);
                    }
                }
                var path = new List<FineCell> { parents.Keys.Where(anchor => actor.Mask.At(anchor).All(contains))
                    .OrderByDescending(anchor => anchor.Y).ThenByDescending(anchor => anchor.X).First() };
                while (!path.Last().Equals(actor.Anchor)) path.Add(parents[path.Last()]);
                path.Reverse();
                for (int i = 1; i < path.Count && session.CompletedRun == null; i++)
                {
                    session.StartStep(id, path[i].X - path[i - 1].X, path[i].Y - path[i - 1].Y);
                    var due = session.OriginFor(run).AddMicroseconds(session.NextLocalDeadline.Value);
                    long through = due.Milliseconds + (due.SubMillisecond == 0 ? 0 : 1);
                    h.Wall.Seconds = 100 + through / 1000;
                    h.Wall.Fraction = (int)(through % 1000 * 10000 + 1);
                    session.Observe();
                    while (!session.ProcessedThrough.Equals(session.AcceptedThrough))
                    {
                        var token = session.Begin();
                        while (!session.Advance(token, 3)) { }
                        session.Promote(token);
                    }
                }
            }
        }



        [TestCase(false)]
        [TestCase(true)]
        public void FineDetachedForegroundDeliberateExitDistinguishesBypassedThreats(bool bypassTrap)
        {
            var inputs = PhaseFourTestSupport.AuthoredInputs((config, _) => PhaseSixA4Tests.ForceDescent(config, false));
            var fixture = LivingDungeonTwoFloorTests.CreateAmendmentAOwnerFloorTwo(100, inputs, productionTrapRules: true);
            foreach (var source in fixture.State.Floors.ToArray())
            foreach (var item in source.RoomContents.Assignments.ToArray())
                fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Unassign(item.AssignmentId, source.FloorInstanceId)));
            fixture = AuthoredFineTrapFixture(MvpDungeonPlacementIds.ChillingSigilOptionId, false, fixture);
            var floor = fixture.State.Floors.Single(f => f.FloorIndex == 0);
            var trap = floor.RoomContents.Assignments.Single();
            if (!bypassTrap)
                fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Unassign(trap.AssignmentId, floor.FloorInstanceId)));

            var h = new Harness(traps: true, monsterology: true, preparedFixture: fixture, boundInputs: inputs);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            var root = h.Service.CanonicalSession.GetCurrentBytes();
            var manifest = File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
            var addresses = bypassTrap ? new[] { new FineDetachedForeground.Address(
                trap.AssignmentId, new FineCell(0, 0), CardinalOrientation.Zero) } : Array.Empty<FineDetachedForeground.Address>();
            var session = h.Service.OpenDetachedFineForeground(manifest, addresses);
            int run = session.NextSequence - 1;
            h.Wall.Seconds = 160;
            h.Wall.Fraction = 1;
            session.Observe();
            while (!session.ProcessedThrough.Equals(session.AcceptedThrough))
            {
                var transaction = session.Begin();
                while (!session.Advance(transaction, 3)) { }
                session.Promote(transaction);
            }

            Assert.That(session.CompletedRun, Is.Not.Null);
            Assert.That(session.CompletedRun.Reason, Is.EqualTo("run.reason.floor_exit"));
            Assert.That(session.CompletedRun.Success, Is.False);
            CollectionAssert.AreEqual(new[] { (0, 0, !bypassTrap) }, session.CompletedRun.Rooms);
            Assert.That(session.CompletedRun.Transitions.Single().Descend, Is.False);
            Assert.That(session.FloorFor(run), Is.Null);
            Assert.That(session.FloorKnowledge.Records.Select(record => record.FloorInstanceId),
                Is.EqualTo(bypassTrap ? Array.Empty<string>() : new[] { floor.FloorInstanceId }));
            if (bypassTrap) Assert.That(session.Ready(trap.AssignmentId), Is.True);
            Assert.That(session.VerifyReference(7, out _, out _, out _), Is.True);
            CollectionAssert.AreEqual(root, h.Service.CanonicalSession.GetCurrentBytes());
        }



        [Test]
        public void FineDetachedForegroundWipeDoesNotEarnRouteOrKnowledgeCredit()
        {
            var inputs = PhaseFourTestSupport.AuthoredInputs((config, _) =>
            {
                // A controlled lethal fixture exercises the canonical apparatus,
                // injury, settlement and replay path without changing live tuning.
                config.PhaseFiveB.MinPartySize = config.PhaseFiveB.MaxPartySize = 3;
                config.PhaseFiveB.TrapMitigationCoefficient = 0;
                foreach (var profile in config.PhaseFiveB.DamageProfiles.Where(p =>
                    p.OptionId == MvpDungeonPlacementIds.SpikeTrapOptionId || p.OptionId == MvpDungeonPlacementIds.SnareTrapOptionId))
                    profile.MinimumDamage = profile.MaximumDamage = 100;
            });
            var workload = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile;
            var fixture = Fixture.Create("\"lastSavedUtcUnix\":100", workloadProfile: workload,
                recoveryInputBytes: inputs, productionTrapRules: true);
            fixture.Accept(fixture.Execute(DetachedCanonicalMutationRequest.Place(
                MvpDungeonPlacementIds.RoomCategoryId, MvpDungeonPlacementIds.BasicRoomOptionId)));
            fixture = AuthoredFineTrapFixture(MvpDungeonPlacementIds.SpikeTrapOptionId, true, fixture);
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId);
            PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SnareTrapOptionId);
            var h = new Harness(traps: true, monsterology: true, preparedFixture: fixture, boundInputs: inputs);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            var floor = h.Current.validatedCanonicalSpatialState.Floors.Single();
            var edge = floor.Layout.Edges.Single(e => e.SourceNodeId == floor.Layout.Nodes
                .Single(n => n.Kind == FloorRouteNodeKind.Entrance).NodeId);
            var applied = h.Service.ExecuteCanonicalMutation(h.Current, DetachedCanonicalMutationRequest.PlaceCorridor(
                MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId, floor.FloorInstanceId,
                edge.EdgeId, edge.AuthoredGeometry.Passage.Single()));
            Assert.That(applied.IsSuccess, Is.True, applied.Reason);
            var corridor = h.Current.corridorContent.Assignments.Single();
            var room = floor.Layout.Rooms.Single();
            var shape = fixture.Production.Catalog.Rooms.Single(r => r.RoomDefinitionId == room.RoomDefinitionId).GrossFootprint;
            var projection = new FineFloorProjection(floor, fixture.Production.Catalog,
                new SpatialValidationWorkloadLimits(fixture.Profile.Canonical.Spatial.MaximumMaterializedTiles), Array.Empty<FineCell>());
            var placements = floor.RoomContents.Assignments.OrderBy(a => a.Sequence)
                .Select((a, index) => new FineDetachedForeground.Address(a.AssignmentId, new FineCell(1 + index * 5, 5),
                    CardinalOrientation.Zero)).Append(new FineDetachedForeground.Address(corridor.AssignmentId,
                        new FineCell(0, 0), CardinalOrientation.Zero, 0)).ToArray();
            var triggers = placements.ToDictionary(address => address.Assignment, address => new HashSet<FineCell>(
                from x in Enumerable.Range(0, 2) from y in Enumerable.Range(0, 2)
                let local = address.RoomLocal.Offset(x, y)
                select address.Segment.HasValue ? projection.ToPassageCell(edge.EdgeId, 0, local) :
                    FineProjection.ToFloor(local, shape.Width * 5, shape.Height * 5, room.Anchor, room.Orientation)));
            var root = h.Service.CanonicalSession.GetCurrentBytes();
            var manifest = File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
            var session = h.Service.OpenDetachedFineForeground(manifest, placements, automaticMovement: false);
            Assert.That(session.Roster.Length, Is.EqualTo(3));
            Assert.That(session.ObserveConfirmedFloor(floor.FloorInstanceId).AdmittedMembers, Is.EqualTo(3));
            int losses = 0;

            foreach (var address in placements)
            {
                bool moved = false;
                foreach (var actor in session.Roster.OrderByDescending(body => body.Anchor.Y))
                {
                    var blocked = new HashSet<FineCell>(session.Roster.Where(member => member.Id != actor.Id)
                        .SelectMany(member => member.Mask.At(member.Anchor)));
                    blocked.UnionWith(triggers.Where(entry => entry.Key != address.Assignment && session.Ready(entry.Key))
                        .SelectMany(entry => entry.Value));
                    var queue = new Queue<FineCell>();
                    var route = new Dictionary<FineCell, FineCell> { [actor.Anchor] = actor.Anchor };
                    queue.Enqueue(actor.Anchor);
                    while (queue.Count != 0 && !moved)
                    {
                        var from = queue.Dequeue();
                        foreach (var step in new[] { new FineCell(0, 1), new FineCell(1, 0), new FineCell(-1, 0), new FineCell(0, -1) })
                        {
                            var to = from.Offset(step.X, step.Y);
                            if (route.ContainsKey(to) || !session.Geometry.CanStep(actor.Mask, from, step.X, step.Y)) continue;
                            var sweep = FineTranslation.ExposedCells(actor.Mask, from, step.X, step.Y);
                            if (sweep.Overlaps(blocked)) continue;
                            route.Add(to, from);
                            if (!sweep.Overlaps(triggers[address.Assignment]))
                            {
                                queue.Enqueue(to);
                                continue;
                            }
                            var path = new List<FineCell> { to };
                            while (!path.Last().Equals(actor.Anchor)) path.Add(route[path.Last()]);
                            path.Reverse();
                            for (int i = 1; i < path.Count; i++)
                            {
                                session.StartStep(actor.Id, path[i].X - path[i - 1].X, path[i].Y - path[i - 1].Y);
                                while (session.CompletedRun == null && session.NextLocalDeadline is long deadline)
                                {
                                    var at = session.OriginFor(session.NextSequence - 1).AddMicroseconds(deadline);
                                    long through = at.Milliseconds + (at.SubMillisecond == 0 ? 0 : 1);
                                    h.Wall.Seconds = 100 + through / 1000;
                                    h.Wall.Fraction = (int)(through % 1000 * 10000 + 1);
                                    session.Observe();
                                    while (!session.ProcessedThrough.Equals(session.AcceptedThrough))
                                    {
                                        var tx = session.Begin();
                                        while (!session.Advance(tx, 2)) { }
                                        session.Promote(tx);
                                    }
                                }
                            }
                            Assert.That(session.Roster.Any(body => body.Id == actor.Id), Is.False);
                            moved = true;
                            break;
                        }
                    }
                    if (moved) break;
                }
                Assert.That(moved, Is.True, $"No lawful distinct reached contact for {address.Assignment}");
                var liveView = session.ObserveConfirmedFloor(floor.FloorInstanceId);
                losses++;
                if (losses < 3)
                {
                    Assert.That(liveView.AdmittedMembers, Is.EqualTo(3));
                    Assert.That(liveView.Actors.Count(actor => actor.Body.Adventurer && actor.Body.Health > 0), Is.EqualTo(3 - losses));
                    Assert.That(liveView.CorpseCells, Is.Not.Empty);
                }
                else Assert.That(liveView, Is.Null);
            }

            var receipt = session.CompletedRun;
            Assert.That(receipt.Reason, Is.EqualTo(RunSimulationService.PartyWipedReasonKey));
            Assert.That(receipt.Success, Is.False);
            Assert.That(receipt.Roster.All(actor => actor.Health == 0), Is.True);
            Assert.That(receipt.Rooms.All(roomOutcome => !roomOutcome.Cleared), Is.True);
            Assert.That(receipt.Transitions, Is.Empty);
            Assert.That(session.FloorKnowledge.Records, Is.Empty);
            Assert.That(session.BranchKnowledge.Records, Is.Empty);
            Assert.That(session.VerifyReference(7, out _, out _, out _), Is.True);
            CollectionAssert.AreEqual(root, h.Service.CanonicalSession.GetCurrentBytes());
        }



        [Test]
        public void FineNativeReferenceNeedsIndependentAcceptedInputEvidenceAfterH1Cleanup()
        {
            var fixture = AuthoredFineTrapFixture(MvpDungeonPlacementIds.ChillingSigilOptionId, true);
            var h = new Harness(traps: true, monsterology: true, preparedFixture: fixture);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            var canonical = h.Service.CanonicalSession;
            var rootBytes = canonical.GetCurrentBytes();
            var manifest = File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
            var execution = h.Service.OpenDetachedFineForeground(manifest, Array.Empty<FineDetachedForeground.Address>(),
                admitImmediately: false);
            var processed = execution.ProcessedThrough;
            long closed = execution.ClosedThrough.Value;
            string root = SpatialContractSha256.Compute(rootBytes);
            var limits = h.F.Profile.Canonical.Serialized;

            // Two actual observations over one verified root, with no further
            // gameplay cut processed. A cold reader cannot derive which was
            // accepted merely from that root and the unchanged processed cut.
            h.Wall.Seconds = 100;
            h.Wall.Fraction = 10_001;
            var shorter = h.Time.CaptureForegroundObservation(canonical);
            h.Wall.Fraction = 20_001;
            var longer = h.Time.CaptureForegroundObservation(canonical);
            Assert.That(longer.CapturedThrough, Is.EqualTo(shorter.CapturedThrough + 1));

            // These are diagnostic framing bytes, never native save candidates.
            byte[] Frame(ForegroundObservation value)
            {
                var inputs = new[] { FineForegroundReference.RecordedInput.Observe(processed,
                    value.PredecessorSha256, value.CapturedThrough, value.WallEndpoint) };
                var projectionIdentity = SpatialContractSha256.Compute(RunCheckpointCodec.Bytes(writer =>
                {
                    writer.Write(root);
                    writer.Write(value.CapturedThrough);
                    writer.Write(processed.Milliseconds);
                    writer.Write(processed.SubMillisecond);
                }));
                return FineForegroundReference.Create(root, h.Inputs.Identity.Digest, projectionIdentity,
                    value.CapturedThrough, processed, closed, inputs, limits).Encode(limits);
            }

            byte[] intended = Frame(shorter), alternative = Frame(longer);
            string path = Path.Combine(Path.GetDirectoryName(h.F.ActivePath), "fine-reference-authority-probe");
            h.F.FileSystem.Seed(path, rootBytes);
            string verdict = ExactCompleteSaveAtomicPersistence.Persist(path, h.F.FileSystem, rootBytes, intended,
                limits.MaximumCollectionRecords, bytes => bytes.SequenceEqual(intended));
            Assert.That(verdict, Is.Null);
            Assert.That(ExactCompleteSaveAtomicPersistence.DiscoverOwnedEvidence(path, h.F.FileSystem,
                limits.MaximumCollectionRecords), Is.Empty);
            Assert.That(FineForegroundReference.TryDecode(h.F.FileSystem.ReadAllBytes(path), limits, out var committed), Is.True);
            Assert.That(FineForegroundReference.TryDecode(alternative, limits, out var other), Is.True);
            Assert.That(committed.RootIdentity, Is.EqualTo(other.RootIdentity));
            Assert.That(committed.ProcessedThrough, Is.EqualTo(other.ProcessedThrough));
            Assert.That(committed.ClosedThrough, Is.EqualTo(other.ClosedThrough));
            Assert.That(committed.AcceptedThrough, Is.LessThan(other.AcceptedThrough));
            Assert.That(committed.ConfirmedIdentity, Is.Not.EqualTo(other.ConfirmedIdentity));
            CollectionAssert.AreEqual(rootBytes, canonical.GetCurrentBytes());
            TestContext.WriteLine($"Root={root}, P={processed.Milliseconds}.{processed.SubMillisecond:D3}, C={closed}, " +
                $"published A={committed.AcceptedThrough}, alternate A={other.AcceptedThrough}; H1 rollback evidence after success=0");
        }



        [Test]
        public void H1FineNativeBootstrapPublishesAndColdReopensAcceptedInputWithoutCredit()
        {
            var fixture = Fixture.Create("\"lastSavedUtcUnix\":100", productionTrapRules: true);
            var inputs = WithActiveMana(fixture, traps: true, monsterology: true, revival: RevivalConfiguration(false));
            byte[] manifest = File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
            string path = Path.Combine(Path.GetDirectoryName(fixture.ActivePath), "native-fine-bootstrap.json");
            var files = fixture.FileSystem;
            var start = new UnixTimePoint(100, 0);
            string unresolved = Path.Combine(Path.GetDirectoryName(path), "native-fine-bootstrap.gd66-interrupted.journal.json");
            byte[] unresolvedBytes = Encoding.UTF8.GetBytes("interrupted migration journal");
            files.Seed(unresolved, unresolvedBytes);
            var refused = CreateHeld(path, files, new SaveData(),
                fixture.Production, fixture.Profile, fixture.Acquisition, inputs, start, manifest);
            Assert.That(refused.IsSuccess, Is.False);
            Assert.That(files.Exists(path), Is.False);
            Assert.That(files.Exists(path + ".fine-input.receipt"), Is.False);
            CollectionAssert.AreEqual(unresolvedBytes, files.ReadAllBytes(unresolved));
            files.RemoveSeededEvidence(unresolved);
            var created = CreateHeld(path, files, new SaveData(),
                fixture.Production, fixture.Profile, fixture.Acquisition, inputs, start, manifest);
            Assert.That(created.IsSuccess, Is.True, created.Reason);
            byte[] genesis = created.Session.GetCurrentBytes();
            Assert.That(JsonUtility.FromJson<SaveRoot>(Encoding.UTF8.GetString(genesis)).schemaVersion, Is.EqualTo(24));

            var wall = new Clock();
            var time = new TimeService(new SimpleLogger(false), inputs.Bootstrap.tickSeconds, 300, wall,
                () => wall.Seconds - 100d + wall.Fraction / 10000000d);
            var context = new DetachedCurrentTargetValidationContext(inputs.Compatibility, fixture.Production,
                LegacyGameplayConfigurationContract.SerializeCanonical(inputs.Configuration),
                fixture.Profile.Canonical, inputs.Occupancy, monsterRecovery: inputs.Monsters);
            context.BindRecoveryInputs(inputs);
            context.BindFineNative(manifest, time, rootLimits: FineRootTestLimits.Production);
            var interruptions = new ReceiptCrashSnapshots(files);
            var reopened = OpenHeld(path, interruptions, context, fixture.Profile);
            Assert.That(reopened.IsSuccess, Is.True, reopened.Reason);
            CollectionAssert.AreEqual(genesis, reopened.Session.GetCurrentBytes());

            time.AdoptFineForeground(reopened);
            wall.Fraction = 10001;
            var shorter = time.CaptureForegroundObservation(reopened.Session);
            wall.Fraction = 20001;
            var longer = time.CaptureForegroundObservation(reopened.Session);
            Assert.That(shorter.CapturedThrough, Is.EqualTo(1));
            Assert.That(longer.CapturedThrough, Is.EqualTo(2));

            string receiptPath = path + ".fine-input.receipt";
            byte[] staleReceipt = files.ReadAllBytes(receiptPath);
            var alternative = FineNativeBootstrap.Accept(genesis, reopened.Validation.FinePublication,
                longer, fixture.Profile.Canonical.Serialized);
            Assert.That(DetachedCompleteSaveContract.ParseValidateAndRoundTrip(alternative, context).CurrentTargetValidated, Is.True);
            var fabricated = ForegroundObservation.ForDeterministicServiceTest(genesis, 2, -1, -1,
                longer.WallEndpoint, ForegroundObservationContext.EligibleForeground);
            Assert.That(DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(path, files, reopened.Session,
                context, fixture.Profile, fabricated).IsSuccess, Is.False);
            CollectionAssert.AreEqual(genesis, files.ReadAllBytes(path));

            var separate = new TimeService(new SimpleLogger(false), inputs.Bootstrap.tickSeconds, 300, wall,
                () => wall.Seconds - 100d + wall.Fraction / 10000000d);
            separate.AttachSave(reopened.RuntimeProjection);
            separate.BeginForeground(1000, 0);
            wall.Fraction = 30001;
            var foreign = separate.CaptureForegroundObservation(reopened.Session);
            Assert.That(DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(path, files, reopened.Session,
                context, fixture.Profile, foreign).IsSuccess, Is.False);
            var published = DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(path, interruptions, reopened.Session,
                context, fixture.Profile, shorter);
            Assert.That(published.IsSuccess, Is.True, published.Reason);
            byte[] exact = published.Session.GetCurrentBytes(), receipt = files.ReadAllBytes(receiptPath);
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var cold = OpenHeld(path, files, context, fixture.Profile);
                Assert.That(cold.IsSuccess, Is.True, cold.Reason);
                CollectionAssert.AreEqual(exact, cold.Session.GetCurrentBytes());
                CollectionAssert.AreEqual(receipt, files.ReadAllBytes(receiptPath));
                var proof = cold.Validation.FinePublication;
                Assert.That(proof.Reference.AcceptedThrough, Is.EqualTo(1));
                Assert.That(proof.Reference.ProcessedThrough, Is.EqualTo(new FineOuterTime(0, 0)));
                Assert.That(proof.AccountedWall, Is.EqualTo(shorter.WallEndpoint));
                Assert.That(cold.RuntimeProjection.totalTicks, Is.EqualTo(reopened.RuntimeProjection.totalTicks));
                Assert.That(cold.RuntimeProjection.structureRuntime.ManaReserve,
                    Is.EqualTo(reopened.RuntimeProjection.structureRuntime.ManaReserve));
            }

            Assert.That(interruptions.Snapshots.Count, Is.GreaterThan(10));
            foreach (var snapshot in interruptions.Snapshots)
            {
                var interruptedFiles = new Faults.DeterministicFileSystem();
                foreach (var entry in snapshot.Files) interruptedFiles.Seed(entry.Key, entry.Value);
                var recovered = OpenHeld(path, interruptedFiles, context, fixture.Profile);
                Assert.That(recovered.IsSuccess, Is.True, snapshot.Cut + ": " + recovered.Reason);
                CollectionAssert.AreEqual(snapshot.Files[path], recovered.Session.GetCurrentBytes(), snapshot.Cut);
                Assert.That(recovered.RuntimeProjection.totalTicks, Is.EqualTo(reopened.RuntimeProjection.totalTicks));
            }

            Refuse(alternative, receipt);
            Refuse(exact, staleReceipt);
            Refuse(exact, null);
            files.Seed(path, exact);
            files.Seed(receiptPath, receipt);
            var old = files.ReadAllBytes(fixture.ActivePath);
            Assert.That(OpenHeld(fixture.ActivePath, files, context, fixture.Profile).Reason,
                Is.EqualTo(RecoveryEpisode.ObsoleteDevelopmentSave));
            CollectionAssert.AreEqual(old, files.ReadAllBytes(fixture.ActivePath));

            var pausedOpen = new DetachedCanonicalWriteAuthority.FineColdOpen(path, files, context, fixture.Profile, Held(path, files));
            Assert.That(pausedOpen.Continue(1), Is.False);
            Assert.That(pausedOpen.Result, Is.Null, "A work grant cannot publish reconstruction in progress.");
            CollectionAssert.AreEqual(exact, files.ReadAllBytes(path));
            CollectionAssert.AreEqual(receipt, files.ReadAllBytes(receiptPath));

            var processedCuts = new ReceiptCrashSnapshots(files);
            Assert.That(DetachedCanonicalWriteAuthority.ProcessFineNativeCut(path, processedCuts,
                published.Session, context, fixture.Profile).IsSuccess, Is.False,
                "A retained cut is scoped to its verified file authority.");
            var traced = OpenHeld(path, processedCuts, context, fixture.Profile);
            Assert.That(traced.IsSuccess, Is.True, traced.Reason);
            var processed = DetachedCanonicalWriteAuthority.ProcessFineNativeCut(path, processedCuts,
                traced.Session, context, fixture.Profile);
            Assert.That(processed.IsSuccess, Is.True, processed.Reason);
            Assert.That(processed.Validation.FinePublication.Reference.ClosedThrough, Is.EqualTo(1));
            while (!pausedOpen.Continue(1)) { }
            Assert.That(pausedOpen.Result?.IsSuccess, Is.False, "The active publication changed while validation was paused.");
            var resumed = new DetachedCanonicalWriteAuthority.FineColdOpen(path, files, context, fixture.Profile, Held(path, files));
            int grants = 0;
            while (!resumed.Continue(1)) grants++;
            Assert.That(grants, Is.GreaterThan(1));
            Assert.That(resumed.Result.IsSuccess, Is.True, resumed.Result.Reason);
            CollectionAssert.AreEqual(processed.Session.GetCurrentBytes(), resumed.Result.Session.GetCurrentBytes());
            Assert.That(processedCuts.Snapshots.Count, Is.GreaterThan(10));
            foreach (var snapshot in processedCuts.Snapshots)
            {
                var interruptedFiles = new Faults.DeterministicFileSystem();
                foreach (var entry in snapshot.Files) interruptedFiles.Seed(entry.Key, entry.Value);
                var recovered = OpenHeld(path, interruptedFiles, context, fixture.Profile);
                Assert.That(recovered.IsSuccess, Is.True, snapshot.Cut + ": " + recovered.Reason);
                var observed = recovered.Validation.FinePublication;
                bool committed = processed.Session.GetCurrentBytes().SequenceEqual(snapshot.Files[path]);
                Assert.That(observed.Sequence, Is.EqualTo(committed ? 3 : 2));
                Assert.That(observed.Reference.ClosedThrough, Is.EqualTo(committed ? 1 : 0));
                Assert.That(observed.Reference.AcceptedThrough, Is.EqualTo(1));
                CollectionAssert.AreEqual(snapshot.Files[path], recovered.Session.GetCurrentBytes(), snapshot.Cut);
            }

            // Two legal paths through an event-free interval reach the same
            // primary. Only one was actually published at each predecessor.
            time.AdoptFineForeground(resumed.Result);
            wall.Fraction = 20001;
            var second = time.CaptureForegroundObservation(resumed.Result.Session);
            Assert.That(second.CapturedThrough, Is.EqualTo(2));
            var secondPublished = DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(path, files,
                resumed.Result.Session, context, fixture.Profile, second);
            Assert.That(secondPublished.IsSuccess, Is.True, secondPublished.Reason);
            var throughTwo = DetachedCanonicalWriteAuthority.ProcessFineNativeCut(path, files,
                secondPublished.Session, context, fixture.Profile);
            Assert.That(throughTwo.IsSuccess, Is.True, throughTwo.Reason);

            var longerBinding = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(alternative, context).FinePublication;
            Assert.That(longerBinding, Is.Not.Null);
            var oneSpan = FineNativeBootstrap.Advance(alternative, longerBinding, context);
            var oneSpanBinding = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(oneSpan, context).FinePublication;
            var genuine = throughTwo.Validation.FinePublication;
            Assert.That(oneSpanBinding, Is.Not.Null);
            Assert.That(genuine.Reference.ProcessedThrough, Is.EqualTo(oneSpanBinding.Reference.ProcessedThrough));
            Assert.That(genuine.Reference.AcceptedThrough, Is.EqualTo(oneSpanBinding.Reference.AcceptedThrough));
            Assert.That(genuine.Reference.ClosedThrough, Is.EqualTo(oneSpanBinding.Reference.ClosedThrough));
            Assert.That(genuine.Reference.ConfirmedIdentity, Is.EqualTo(oneSpanBinding.Reference.ConfirmedIdentity));
            Assert.That(genuine.AccountedWall, Is.EqualTo(oneSpanBinding.AccountedWall));
            Assert.That(genuine.Sequence, Is.EqualTo(5));
            Assert.That(oneSpanBinding.Sequence, Is.EqualTo(3));
            Assert.That(genuine.Reference.Inputs[1].Predecessor,
                Is.EqualTo(SpatialContractSha256.Compute(processed.Session.GetCurrentBytes())));
            Assert.That(oneSpanBinding.Reference.Inputs[0].Predecessor, Is.EqualTo(SpatialContractSha256.Compute(genesis)));

            var limits = fixture.Profile.Canonical.Serialized;
            var dropped = FineForegroundReference.Create(genuine.Reference.RootIdentity, genuine.Reference.RecoveryContext,
                genuine.Reference.ConfirmedIdentity, 2, genuine.Reference.ProcessedThrough, genuine.Reference.ClosedThrough,
                new[] { FineForegroundReference.RecordedInput.Observe(new FineOuterTime(0, 0),
                    genuine.Reference.Inputs[1].Predecessor, 2, genuine.AccountedWall) }, limits);
            byte[] current = throughTwo.Session.GetCurrentBytes(), currentReceipt = files.ReadAllBytes(receiptPath);
            string wire = Encoding.UTF8.GetString(current).Replace(Convert.ToBase64String(genuine.Reference.Encode(limits)),
                Convert.ToBase64String(dropped.Encode(limits)));
            var missingPredecessor = new FineNativeBootstrap.ColdValidation(Encoding.UTF8.GetBytes(wire), context);
            Assert.Throws<InvalidDataException>(() => missingPredecessor.Continue(1));
            Refuse(oneSpan, currentReceipt);
            files.Seed(path, current);
            files.Seed(receiptPath, currentReceipt);
            TestContext.WriteLine("Folding A=1 and A=2 yields the same A/P/C, wall and confirmed primary, but replaces publication 5 with 3 and changes the accepted predecessor.");

            void Refuse(byte[] save, byte[] evidence)
            {
                files.Seed(path, save);
                if (evidence == null) files.RemoveSeededEvidence(receiptPath);
                else files.Seed(receiptPath, evidence);
                Assert.That(OpenHeld(path, files, context, fixture.Profile).IsSuccess, Is.False);
                CollectionAssert.AreEqual(save, files.ReadAllBytes(path));
                if (evidence != null) CollectionAssert.AreEqual(evidence, files.ReadAllBytes(receiptPath));
            }
        }


        [Test]
        public void H1FineNativeBootstrapWindowsRetainsExactSaveAndReceipt()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("gd66.test.windows_only");
            string directory = Path.Combine(Application.persistentDataPath, "fine-native-windows-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.GetFullPath(Path.Combine(directory, "save.json"));
            var preflight = SpatialMigrationFileSystemSelector.Evaluate(path);
            Assert.That(preflight.IsSupported, Is.True, preflight.Reason);
            var files = preflight.FileSystem;
            var fixture = Fixture.Create("\"lastSavedUtcUnix\":100", productionTrapRules: true);
            var inputs = WithActiveMana(fixture, traps: true, monsterology: true, revival: RevivalConfiguration(false));
            byte[] manifest = File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
            var wall = new Clock();
            var time = new TimeService(new SimpleLogger(false), inputs.Bootstrap.tickSeconds, 300, wall,
                () => wall.Seconds - 100d + wall.Fraction / 10000000d);
            var context = new DetachedCurrentTargetValidationContext(inputs.Compatibility, fixture.Production,
                LegacyGameplayConfigurationContract.SerializeCanonical(inputs.Configuration),
                fixture.Profile.Canonical, inputs.Occupancy, monsterRecovery: inputs.Monsters);
            context.BindRecoveryInputs(inputs);
            context.BindFineNative(manifest, time, rootLimits: FineRootTestLimits.Production);
            var created = CreateHeld(path, files, new SaveData(),
                fixture.Production, fixture.Profile, fixture.Acquisition, inputs, wall.UtcNow(), manifest);
            Assert.That(created.IsSuccess, Is.True, created.Reason);
            byte[] genesis = files.ReadAllBytes(path), genesisReceipt = files.ReadAllBytes(path + ".fine-input.receipt");
            var predecessor = OpenHeld(path, files, context, fixture.Profile);
            Assert.That(predecessor.IsSuccess, Is.True, predecessor.Reason);
            time.AdoptFineForeground(predecessor);
            wall.Fraction = 10001;
            var observation = time.CaptureForegroundObservation(predecessor.Session);

            using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.That(DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(path, files, predecessor.Session,
                    context, fixture.Profile, observation).IsSuccess, Is.False);
            CollectionAssert.AreEqual(genesis, files.ReadAllBytes(path));
            CollectionAssert.AreEqual(genesisReceipt, files.ReadAllBytes(path + ".fine-input.receipt"));

            var updated = DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(path, files, predecessor.Session,
                context, fixture.Profile, observation);
            Assert.That(updated.IsSuccess, Is.True, updated.Reason);
            var reopened = OpenHeld(path, files, context, fixture.Profile);
            Assert.That(reopened.IsSuccess, Is.True, reopened.Reason);
            CollectionAssert.AreEqual(updated.Session.GetCurrentBytes(), reopened.Session.GetCurrentBytes());
            Assert.That(reopened.Validation.FinePublication.Reference.AcceptedThrough, Is.EqualTo(1));
            Assert.That(reopened.Validation.FinePublication.Reference.ClosedThrough, Is.Zero);
            Assert.That(ExactCompleteSaveAtomicPersistence.DiscoverOwnedEvidence(path, files,
                fixture.Profile.Canonical.Serialized.MaximumCollectionRecords), Is.Empty);
            Assert.That(Directory.GetFiles(directory).Length, Is.EqualTo(2));
            TestContext.WriteLine($"retained native fixture {path}; save={SpatialContractSha256.Compute(files.ReadAllBytes(path))}; " +
                $"receipt={SpatialContractSha256.Compute(files.ReadAllBytes(path + ".fine-input.receipt"))}");
        }


        [TestCase(true, false)]
        [TestCase(false, false)]
        [TestCase(true, true)]
        public void H1FineNativeAcknowledgedStarterBuildsAuthoredRouteAndColdReopens(bool windows, bool populate)
        {
            if (windows && Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("gd66.test.windows_only");
            var fixture = Fixture.Create("\"lastSavedUtcUnix\":100", productionTrapRules: true);
            var inputs = WithActiveMana(fixture, traps: true, monsterology: true, revival: RevivalConfiguration(false));
            byte[] manifest = File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
            string directory = Path.Combine(Application.persistentDataPath, "fine-starter-" + Guid.NewGuid().ToString("N"));
            string path = Path.GetFullPath(Path.Combine(directory, "save.json"));
            ISpatialMigrationFileSystem files = fixture.FileSystem;
            if (windows)
            {
                Directory.CreateDirectory(directory);
                var preflight = SpatialMigrationFileSystemSelector.Evaluate(path);
                Assert.That(preflight.IsSupported, Is.True, preflight.Reason);
                files = preflight.FileSystem;
            }
            var start = CreateHeld(path, files, new SaveData(), fixture.Production,
                fixture.Profile, fixture.Acquisition, inputs, new UnixTimePoint(100, 0), manifest);
            Assert.That(start.IsSuccess, Is.True, start.Reason);
            var context = new DetachedCurrentTargetValidationContext(inputs.Compatibility, fixture.Production,
                LegacyGameplayConfigurationContract.SerializeCanonical(inputs.Configuration), fixture.Profile.Canonical,
                inputs.Occupancy, monsterRecovery: inputs.Monsters);
            context.BindRecoveryInputs(inputs);
            context.BindFineNative(manifest, rootLimits: FineRootTestLimits.Production);
            var baseline = OpenHeld(path, files, context, fixture.Profile);
            Assert.That(baseline.IsSuccess, Is.True, baseline.Reason);
            var draft = DetachedCanonicalWriteAuthority.OpenFineStarterDraft(path, files, baseline.Session, context, fixture.Profile);
            var original = baseline.Session.GetCurrentBytes();
            var journal = new DungeonDraftJournal {
                FormatVersion = FineSuccessorRegistry.DraftJournal,
                DraftId = Guid.NewGuid().ToString("N"), BaselineFingerprint = FineNativeBootstrap.LayoutIdentity(original, context),
                RuleIdentity = context.FineRecoveryDigest, Commands = Array.Empty<DungeonDraftCommand>()
            };
            byte[] empty = DungeonDraftFormat.Encode(journal);
            Assert.That(draft.Write(null, empty), Is.True);
            const string floor = "compat.floor.00";
            var reset = new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Reset, FloorInstanceId = floor };
            var incoming = Link("entrance", "legacy-room.00", "route", "south", new TileCoordinate(5, 5));
            var command = new FineStarterIntent { Route = new[] {
                reset, Move("fixed.entrance", 4, 3), Move("legacy-room.00", 4, 6), Move("fixed.completion", 5, 10),
                incoming, Link("legacy-room.00", "completion", "north", "route")
            } };
            journal.PrefixSequence = 1;
            journal.Commands = new[] { FineStarterDraftJournal.Command(command, 1) };
            var valid = DungeonDraftFormat.Encode(journal);
            Assert.That(Commit(valid).IsSuccess, Is.False, "Only durable acknowledged intent can publish.");

            incoming.Connections[0].SourcePointId = "no-such-socket";
            var invalid = DungeonDraftFormat.Encode(journal);
            Assert.That(draft.Write(empty, invalid), Is.True);
            Assert.That(Commit(invalid).IsSuccess, Is.False, "A durable journal cannot authorize a nonexistent socket.");
            CollectionAssert.AreEqual(original, files.ReadAllBytes(path));
            Assert.That(draft.Delete(invalid), Is.True);
            Assert.That(draft.Write(null, empty), Is.True);
            Assert.That(draft.Write(empty, valid), Is.True);
            CollectionAssert.AreEqual(original, files.ReadAllBytes(path), "Acknowledgment must not build or spend.");
            var interrupted = windows ? null : new ReceiptCrashSnapshots(fixture.FileSystem);
            var committed = Commit(valid, interrupted);
            Assert.That(committed.IsSuccess, Is.True, committed.Reason);
            Assert.That(draft.Read(), Is.Null);
            var cold = OpenHeld(path, files, context, fixture.Profile);
            Assert.That(cold.IsSuccess, Is.True, cold.Reason);
            CollectionAssert.AreEqual(committed.Session.GetCurrentBytes(), cold.Session.GetCurrentBytes());
            Assert.That(cold.Validation.FinePublication.Reference.Inputs.Single().Kind,
                Is.EqualTo(FineForegroundReference.InputKind.StarterDraft));
            var authored = cold.Validation.State.Floors.Single();
            Assert.That(authored.Layout.Edges.All(edge => edge.AuthoredGeometry != null), Is.True);
            Assert.That(authored.Layout.Edges.Count(edge => edge.ConnectionKind == FloorRouteConnectionKind.PhysicalCorridor), Is.EqualTo(1));
            Assert.That(cold.Validation.Investment.Sum(item => item.ConstructionMana + item.RenovationMana), Is.Positive);
            Assert.That(cold.RuntimeProjection.structureRuntime.ManaReserve, Is.LessThan(baseline.RuntimeProjection.structureRuntime.ManaReserve));
            Assert.That(Commit(valid).IsSuccess, Is.False, "The same draft cannot be spent twice.");
            if (interrupted != null)
            {
                var final = committed.Session.GetCurrentBytes();
                Assert.That(interrupted.Snapshots.Count, Is.GreaterThan(10));
                foreach (var snapshot in interrupted.Snapshots)
                {
                    var coldFiles = new Faults.DeterministicFileSystem();
                    foreach (var entry in snapshot.Files) coldFiles.Seed(entry.Key, entry.Value);
                    var restored = OpenHeld(path, coldFiles, context, fixture.Profile);
                    bool builtAtCut = snapshot.Files[path].AsSpan().SequenceEqual(final);
                    Assert.That(restored.IsSuccess, Is.True, snapshot.Cut + ": " + restored.Reason);
                    CollectionAssert.AreEqual(snapshot.Files[path], restored.Session.GetCurrentBytes(), snapshot.Cut);
                    Assert.That(restored.Validation.State.Floors.Length, Is.EqualTo(builtAtCut ? 1 : 0), snapshot.Cut);
                    Assert.That(restored.RuntimeProjection.structureRuntime.ManaReserve,
                        Is.EqualTo((builtAtCut ? committed : baseline).RuntimeProjection.structureRuntime.ManaReserve), snapshot.Cut);
                }
                TestContext.WriteLine($"authored starter durable cuts={interrupted.Snapshots.Count}");
            }
            var wall = new Clock();
            var clock = new TimeService(new SimpleLogger(false), inputs.Bootstrap.tickSeconds, 300, wall,
                () => wall.Seconds - 100d + wall.Fraction / 10000000d);
            var liveContext = new DetachedCurrentTargetValidationContext(inputs.Compatibility, fixture.Production,
                LegacyGameplayConfigurationContract.SerializeCanonical(inputs.Configuration), fixture.Profile.Canonical,
                inputs.Occupancy, monsterRecovery: inputs.Monsters);
            liveContext.BindRecoveryInputs(inputs);
            liveContext.BindFineNative(manifest, clock, fixture.Acquisition, fixture.RemovalPolicy, rootLimits: FineRootTestLimits.Production);
            var built = OpenHeld(path, files, liveContext, fixture.Profile);
            Assert.That(built.IsSuccess, Is.True, built.Reason);
            clock.AdoptFineForeground(built);
            int tick = inputs.Bootstrap.tickSeconds;
            wall.Seconds = 100 + tick;
            wall.Fraction = 1;
            var accepted = DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(path, files, built.Session,
                liveContext, fixture.Profile, clock.CaptureForegroundObservation(built.Session));
            Assert.That(accepted.IsSuccess, Is.True, accepted.Reason);
            var advanced = DetachedCanonicalWriteAuthority.ProcessFineNativeCut(path, files, accepted.Session, liveContext, fixture.Profile);
            Assert.That(advanced.IsSuccess, Is.True, advanced.Reason);
            Assert.That(advanced.RuntimeProjection.totalTicks, Is.EqualTo(built.RuntimeProjection.totalTicks + 1));
            Assert.That(advanced.RuntimeProjection.structureRuntime.ManaReserve, Is.GreaterThan(built.RuntimeProjection.structureRuntime.ManaReserve));
            Assert.That(advanced.Validation.State.Floors.Single().Layout.Edges.All(edge => edge.AuthoredGeometry != null), Is.True);
            var afterTick = OpenHeld(path, files, liveContext, fixture.Profile);
            Assert.That(afterTick.IsSuccess, Is.True, afterTick.Reason);
            CollectionAssert.AreEqual(advanced.Session.GetCurrentBytes(), afterTick.Session.GetCurrentBytes());
            if (populate) VerifyRoomContent(afterTick);
            TestContext.WriteLine($"native starter sequence={cold.Validation.FinePublication.Sequence}, " +
                $"cost={baseline.RuntimeProjection.structureRuntime.ManaReserve - cold.RuntimeProjection.structureRuntime.ManaReserve}, " +
                $"tick publication={afterTick.Validation.FinePublication.Sequence}, path={path}");

            NativeCanonicalSaveResult Commit(byte[] bytes, ISpatialMigrationFileSystem publicationFiles = null) =>
                DetachedCanonicalWriteAuthority.CommitFineStarterDraft(path, publicationFiles ?? files,
                    baseline.Session, context, fixture.Profile, bytes);
            StructuralRouteRenovation Move(string id, int x, int y) => new StructuralRouteRenovation {
                Kind = StructuralRouteRenovationKind.MoveStructure, FloorInstanceId = floor,
                TargetId = floor + "." + id, Anchor = new TileCoordinate(x, y)
            };
            StructuralRouteRenovation Link(string source, string destination, string from, string to, params TileCoordinate[] passage) =>
                new StructuralRouteRenovation {
                    Kind = StructuralRouteRenovationKind.Connect, FloorInstanceId = floor,
                    SourceNodeId = floor + ".node." + source, DestinationNodeId = floor + ".node." + destination,
                    Connections = new[] { new AuthoredRouteGeometry { SourcePointId = from, DestinationPointId = to, Passage = passage } }
                };

            void VerifyRoomContent(NativeCanonicalSaveResult current)
            {
                clock.AdoptFineForeground(current);
                // Earn both the purchase price and the protected defender reserve.
                wall.Seconds += 1200;
                current = DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(path, files, current.Session,
                    liveContext, fixture.Profile, clock.CaptureForegroundObservation(current.Session));
                Assert.That(current.IsSuccess, Is.True, current.Reason);
                while (current.Validation.FinePublication.Reference.ClosedThrough < current.Validation.FinePublication.Reference.AcceptedThrough)
                {
                    current = DetachedCanonicalWriteAuthority.ProcessFineNativeCut(path, files, current.Session, liveContext, fixture.Profile);
                    Assert.That(current.IsSuccess, Is.True, current.Reason);
                }
                var paid = new GateEvaluationInput(RestrictedActionType.Purchase, true, false);
                string room = authored.Layout.Rooms.Single().RoomInstanceId;
                FineDraftLocation At(int x, int y, int orientation = 0) =>
                    new FineDraftLocation { RoomInstanceId = room, Segment = -1, X = x, Y = y, QuarterTurns = orientation };
                var intent = new FineRoomContentIntent { FloorInstanceId = floor, PriceIdentity = fixture.Acquisition.Identity,
                    Purchases = new[] {
                        new FineRoomPurchase { CategoryId = MvpDungeonPlacementIds.MonsterCategoryId,
                            OptionId = MvpDungeonPlacementIds.GoblinOptionId, Location = At(0, 0) },
                        new FineRoomPurchase { CategoryId = MvpDungeonPlacementIds.TrapCategoryId,
                            OptionId = MvpDungeonPlacementIds.SpikeTrapOptionId, Location = At(2, 0) },
                        new FineRoomPurchase { CategoryId = MvpDungeonPlacementIds.LootNodeCategoryId,
                            OptionId = MvpDungeonPlacementIds.BasicLootNodeOptionId, Location = At(6, 6) }
                    }
                };
                var overlap = intent.Copy();
                overlap.Purchases[1].Location = At(1, 0);
                var (badDraft, badBytes) = Acknowledge(current, overlap);
                var priorBytes = current.Session.GetCurrentBytes();
                Assert.That(CommitContent(current, badBytes, paid).IsSuccess, Is.False, "Two overlapping fine footprints cannot be acquired.");
                CollectionAssert.AreEqual(priorBytes, files.ReadAllBytes(path));
                Assert.That(badDraft.Delete(badBytes), Is.True);
                var (_, bytes) = Acknowledge(current, intent);
                Assert.That(CommitContent(current, bytes, null).IsSuccess, Is.False, "Acknowledgment is not purchase permission.");
                var acquired = CommitContent(current, bytes, paid);
                Assert.That(acquired.IsSuccess, Is.True, acquired.Reason);
                Assert.That(acquired.RuntimeProjection.structureRuntime.ManaReserve,
                    Is.EqualTo(current.RuntimeProjection.structureRuntime.ManaReserve - 55));
                var reopened = OpenHeld(path, files, liveContext, fixture.Profile);
                Assert.That(reopened.IsSuccess, Is.True, reopened.Reason);
                CollectionAssert.AreEqual(acquired.Session.GetCurrentBytes(), reopened.Session.GetCurrentBytes());
                var assigned = reopened.Validation.State.Floors.Single().RoomContents.Assignments;
                var goblin = assigned.Single(item => item.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId);
                var trap = assigned.Single(item => item.CategoryId == MvpDungeonPlacementIds.TrapCategoryId);
                var loot = assigned.Single(item => item.CategoryId == MvpDungeonPlacementIds.LootNodeCategoryId);
                Assert.That(trap.RoomLocalPosition, Is.EqualTo(goblin.RoomLocalPosition), "Fine placement allows distinct masks in one legacy display tile.");
                Assert.That(reopened.Validation.FinePublication.RoomPlacements.Count, Is.EqualTo(3));
                Assert.That(reopened.Validation.FinePublication.RoomPlacements.Single(item => item.AssignmentId == loot.AssignmentId).PaidMana, Is.EqualTo(15));
                Assert.That(reopened.Validation.TrapApparatus.IsReady(trap.AssignmentId), Is.True);
                Assert.That(reopened.Validation.TrapApparatus.RefundBasis(trap.AssignmentId), Is.EqualTo(20));
                Assert.That(reopened.Validation.MonsterContinuity.Records.Single().Investment.BaseMana, Is.EqualTo(20));
                RestorePlacementRoot(reopened);
                VerifyFootprintBounds(reopened);

                var move = new FineRoomContentIntent { FloorInstanceId = floor, PriceIdentity = fixture.Acquisition.Identity,
                    Moves = new[] { new FineDraftReposition { FloorInstanceId = floor, AssignmentId = loot.AssignmentId,
                        Source = At(6, 6), Destination = At(6, 5, 1) } }
                };
                var (_, moveBytes) = Acknowledge(reopened, move);
                var moved = CommitContent(reopened, moveBytes, null);
                Assert.That(moved.IsSuccess, Is.True, moved.Reason);
                var movedPlacement = moved.Validation.FinePublication.RoomPlacements.Single(item => item.AssignmentId == loot.AssignmentId);
                Assert.That(movedPlacement.Local, Is.EqualTo(new FineCell(6, 5)));
                Assert.That((int)movedPlacement.Orientation, Is.EqualTo(1));
                Assert.That(movedPlacement.PaidMana, Is.EqualTo(15));
                Assert.That(moved.RuntimeProjection.structureRuntime.ManaReserve, Is.EqualTo(reopened.RuntimeProjection.structureRuntime.ManaReserve));
                var changed = OpenHeld(path, files, context, fixture.Profile);
                Assert.That(changed.IsSuccess, Is.False, "Paid inputs require the independently bound price book on cold reopen.");
                CollectionAssert.AreEqual(moved.Session.GetCurrentBytes(), files.ReadAllBytes(path));
                var release = new FineRoomCustodyIntent { FloorInstanceId = floor, PriceIdentity = fixture.Acquisition.Identity,
                    RemovalIdentity = FineNativeRoomContent.RemovalIdentity(fixture.RemovalPolicy), Returns = new[] { trap.AssignmentId } };
                var (_, releaseBytes) = Acknowledge(moved, release);
                var custody = CommitContent(moved, releaseBytes, null);
                Assert.That(custody.IsSuccess, Is.True, custody.Reason);
                Assert.That(custody.Validation.State.LifecycleAndOwnership.ReturnedContents.Single().AssignmentId, Is.EqualTo(trap.AssignmentId));
                Assert.That(custody.Validation.FinePublication.RoomPlacements.Single(item => item.AssignmentId == trap.AssignmentId).InCustody, Is.True);
                Assert.That(custody.Validation.TrapApparatus.RefundBasis(trap.AssignmentId), Is.EqualTo(20));
                byte[] custodyRoot = RestorePlacementRoot(custody);
                VerifyCorridorPlacementRoot(custody);
                var redeploy = new FineRoomCustodyIntent { FloorInstanceId = floor, PriceIdentity = fixture.Acquisition.Identity,
                    Redeployments = new[] { new FineRoomRedeployment { AssignmentId = trap.AssignmentId, Location = At(4, 0, 1) } } };
                var (_, redeployBytes) = Acknowledge(custody, redeploy);
                var reinstalled = CommitContent(custody, redeployBytes, null);
                Assert.That(reinstalled.IsSuccess, Is.True, reinstalled.Reason);
                var restored = reinstalled.Validation.FinePublication.RoomPlacements.Single(item => item.AssignmentId == trap.AssignmentId);
                Assert.That(restored.InCustody, Is.False);
                Assert.That(restored.Local, Is.EqualTo(new FineCell(4, 0)));
                Assert.That(reinstalled.Validation.TrapApparatus.IsReady(trap.AssignmentId), Is.True);
                Assert.That(reinstalled.Validation.TrapApparatus.RefundBasis(trap.AssignmentId), Is.EqualTo(20));
                Assert.That(reinstalled.RuntimeProjection.structureRuntime.ManaReserve, Is.EqualTo(moved.RuntimeProjection.structureRuntime.ManaReserve));
                RestorePlacementRoot(reinstalled);
                Assert.Throws<InvalidDataException>(() => FineNativeRoomContent.RestoreRoot(custodyRoot, fixture.Profile.Canonical.Serialized,
                    reinstalled.Validation.State, reinstalled.Validation.CorridorContent,
                    liveContext.RecoveryInputs.TrapPermission(reinstalled.Validation.CompletedResearch), liveContext, out _),
                    "A custody-era placement root cannot restore against the redeployed canonical owner.");
                var loaded = OpenHeld(path, files, liveContext, fixture.Profile);
                Assert.That(loaded.IsSuccess, Is.True, loaded.Reason);
                clock.AdoptFineForeground(loaded);
                var admission = DetachedCanonicalWriteAuthority.AdmitFineNativeManual(path, files, loaded.Session,
                    liveContext, fixture.Profile);
                Assert.That(admission.IsSuccess, Is.True, admission.Reason);
                var admitted = admission.Validation.FinePublication;
                var before = admitted.Execution.OccupiedFloors[floor];
                Assert.That(before.Sequence, Is.EqualTo(loaded.RuntimeProjection.runHistory.NextRunSequence));
                Assert.That(admission.RuntimeProjection.runHistory.NextRunSequence, Is.EqualTo(before.Sequence + 1));
                Assert.That(before.Actors.Any(item => item.Transit.HasValue), Is.True, "Admission must publish the first pending motion.");
                var command = admitted.Reference.Inputs.Last();
                Assert.That(command.Kind, Is.EqualTo(FineForegroundReference.InputKind.ManualAdmission));
                Assert.That(command.Predecessor, Is.EqualTo(SpatialContractSha256.Compute(loaded.Session.GetCurrentBytes())));
                Assert.That(command.At, Is.EqualTo(before.ProcessedAt));
                Assert.That(command.Sequence, Is.EqualTo(before.Sequence));

                var whileOccupied = new FineRoomContentIntent { FloorInstanceId = floor, PriceIdentity = fixture.Acquisition.Identity,
                    Moves = new[] { new FineDraftReposition { FloorInstanceId = floor, AssignmentId = loot.AssignmentId,
                        Source = At(6, 5, 1), Destination = At(6, 6) } }
                };
                var (occupiedDraft, occupiedBytes) = Acknowledge(admission, whileOccupied);
                Assert.That(CommitContent(admission, occupiedBytes, null).IsSuccess, Is.False,
                    "An admitted expedition still occupies the floor at a fully closed clock cut.");
                CollectionAssert.AreEqual(admission.Session.GetCurrentBytes(), files.ReadAllBytes(path));
                Assert.That(occupiedDraft.Delete(occupiedBytes), Is.True);

                var restart = new TimeService(new SimpleLogger(false), inputs.Bootstrap.tickSeconds, 300, wall,
                    () => wall.Seconds - 100d + wall.Fraction / 10000000d);
                var freshContext = new DetachedCurrentTargetValidationContext(inputs.Compatibility, fixture.Production,
                    LegacyGameplayConfigurationContract.SerializeCanonical(inputs.Configuration), fixture.Profile.Canonical,
                    inputs.Occupancy, monsterRecovery: inputs.Monsters);
                freshContext.BindRecoveryInputs(inputs);
                freshContext.BindFineNative(manifest, restart, fixture.Acquisition, fixture.RemovalPolicy, rootLimits: FineRootTestLimits.Production);
                var opening = new DetachedCanonicalWriteAuthority.FineColdOpen(path, files, freshContext, fixture.Profile, Held(path, files));
                int grants = 1;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                while (!opening.Continue(16))
                {
                    Assert.That(opening.Result, Is.Null);
                    grants++;
                }
                watch.Stop();
                Assert.That(grants, Is.GreaterThan(1));
                var reopenedAdmission = opening.Result;
                Assert.That(reopenedAdmission.IsSuccess, Is.True, reopenedAdmission.Reason);
                TestContext.WriteLine($"native occupied cold reconstruction: {grants} grants, {watch.Elapsed.TotalMilliseconds:F2} ms");
                var recovered = reopenedAdmission.Validation.FinePublication.Execution;
                Assert.That(recovered.Identity, Is.EqualTo(admitted.Execution.Identity));
                var recoveredFloor = recovered.OccupiedFloors[floor];
                CollectionAssert.AreEqual(before.Actors.Select(x => (x.Body.Id, x.Body.Anchor, x.Body.Orientation, x.Body.Health, x.Transit.HasValue)),
                    recoveredFloor.Actors.Select(x => (x.Body.Id, x.Body.Anchor, x.Body.Orientation, x.Body.Health, x.Transit.HasValue)));
                restart.AdoptFineForeground(reopenedAdmission);
                Assert.That(DetachedCanonicalWriteAuthority.AdmitFineNativeManual(path, files, reopenedAdmission.Session,
                    freshContext, fixture.Profile).IsSuccess, Is.False, "The floor is already occupied.");
                CollectionAssert.AreEqual(admission.Session.GetCurrentBytes(), files.ReadAllBytes(path));
                string forged = System.Text.Encoding.UTF8.GetString(admission.Session.GetCurrentBytes())
                    .Replace(admitted.Execution.Identity, new string('0', 64));
                Assert.That(DetachedCompleteSaveContract.ParseValidateAndRoundTrip(System.Text.Encoding.UTF8.GetBytes(forged),
                    freshContext).IsValid, Is.False);

                wall.Seconds++;
                var accepted = DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(path, files, reopenedAdmission.Session,
                    freshContext, fixture.Profile, restart.CaptureForegroundObservation(reopenedAdmission.Session));
                Assert.That(accepted.IsSuccess, Is.True, accepted.Reason);
                var movedParty = DetachedCanonicalWriteAuthority.ProcessFineNativeCut(path, files, accepted.Session, freshContext, fixture.Profile);
                Assert.That(movedParty.IsSuccess, Is.True, movedParty.Reason);
                var movedBinding = movedParty.Validation.FinePublication;
                var after = movedBinding.Execution.OccupiedFloors[floor];
                Assert.That(after.ProcessedAt.CompareTo(before.ProcessedAt), Is.GreaterThan(0));
                Assert.That(after.Actors.Where(item => item.Body.Adventurer).Any(item =>
                    !item.Body.Anchor.Equals(before.Actors.Single(old => old.Body.Id == item.Body.Id).Body.Anchor)), Is.True);
                var reopenedMotion = OpenHeld(path, files, freshContext, fixture.Profile);
                Assert.That(reopenedMotion.IsSuccess, Is.True, reopenedMotion.Reason);
                Assert.That(reopenedMotion.Validation.FinePublication.Execution.Identity, Is.EqualTo(movedBinding.Execution.Identity));
                CollectionAssert.AreEqual(movedParty.Session.GetCurrentBytes(), reopenedMotion.Session.GetCurrentBytes());
                Assert.That(DetachedCanonicalWriteAuthority.ProcessFineNativeCut(path, files, accepted.Session,
                    freshContext, fixture.Profile).IsSuccess, Is.False, "A stale predecessor cannot publish a cut twice.");
                TestContext.WriteLine($"native occupied admission={admitted.Sequence}, motion={movedBinding.Sequence}, " +
                    $"accepted={movedBinding.Reference.AcceptedThrough}, processed={after.ProcessedAt.Milliseconds}.{after.ProcessedAt.SubMillisecond:D3}, " +
                    $"bytes={movedParty.Session.GetCurrentBytes().Length}, path={path}");
                var live = reopenedMotion;
                restart.AdoptFineForeground(live);
                bool reopenedPending = false;
                int startingDefenderHealth = live.Validation.MonsterContinuity.Records.Single().Health;
                var work = System.Diagnostics.Stopwatch.StartNew();
                long allocationStart = ThreadAllocations();
                int cuts = 0;
                while (cuts < 48 && (live.Validation.TrapApparatus.IsReady(trap.AssignmentId) ||
                    live.Validation.MonsterContinuity.Records.Single().Health == startingDefenderHealth))
                {
                    var prior = live.Validation.FinePublication.Reference;
                    if (prior.ProcessedThrough.Equals(new FineOuterTime(prior.AcceptedThrough, 0)))
                    {
                        wall.Seconds += 15;
                        live = DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(path, files, live.Session, freshContext,
                            fixture.Profile, restart.CaptureForegroundObservation(live.Session));
                        Assert.That(live.IsSuccess, Is.True, live.Reason);
                        restart.AdoptFineForeground(live);
                    }
                    live = DetachedCanonicalWriteAuthority.ProcessFineNativeCut(path, files, live.Session, freshContext, fixture.Profile);
                    Assert.That(live.IsSuccess, Is.True, live.Reason);
                    restart.AdoptFineForeground(live);
                    cuts++;
                    var view = live.Validation.FinePublication.Execution.OccupiedFloors[floor];
                    if (!reopenedPending && view.Actors.Any(x => x.Held))
                    {
                        live = OpenHeld(path, files, freshContext, fixture.Profile);
                        Assert.That(live.IsSuccess, Is.True, live.Reason);
                        restart.AdoptFineForeground(live);
                        var coldContact = live.Validation.FinePublication.Execution.OccupiedFloors[floor];
                        CollectionAssert.AreEqual(view.Actors.Where(x => x.Held).Select(x => x.Body.Id),
                            coldContact.Actors.Where(x => x.Held).Select(x => x.Body.Id));
                        reopenedPending = true;
                    }
                }
                Assert.That(reopenedPending, Is.True, "The genuine reached contact must survive cold reopen.");
                Assert.That(live.Validation.TrapApparatus.IsReady(trap.AssignmentId), Is.False);
                var spent = OpenHeld(path, files, freshContext, fixture.Profile);
                Assert.That(spent.IsSuccess, Is.True, spent.Reason);
                Assert.That(spent.Validation.TrapApparatus.IsReady(trap.AssignmentId), Is.False,
                    "A spent apparatus may not recover its construction readiness during cold replay.");
                Assert.That(spent.Validation.TrapApparatus.RefundBasis(trap.AssignmentId), Is.EqualTo(20));
                int injured = spent.Validation.MonsterContinuity.Records.Single().Health;
                Assert.That(injured, Is.LessThan(startingDefenderHealth), "The actual combat injury must survive cold reconstruction.");
                Assert.That(injured, Is.EqualTo(live.Validation.MonsterContinuity.Records.Single().Health));
                var spentBinding = spent.Validation.FinePublication;
                Assert.That(spentBinding.Execution.Identity, Is.EqualTo(live.Validation.FinePublication.Execution.Identity));
                long allocationEnd = ThreadAllocations();
                TestContext.WriteLine($"published pending contact, spent apparatus and defender HP {startingDefenderHealth}->{injured} through {spentBinding.Sequence}, " +
                    $"{cuts} continuation cuts in {work.Elapsed.TotalMilliseconds:F2} ms, " +
                    $"thread allocations={(allocationStart < 0 || allocationEnd < allocationStart ? "unavailable" : (allocationEnd - allocationStart).ToString())}");
                RejectConstructionReadiness(spent, spentBinding);

                long ThreadAllocations()
                {
                    try { return GC.GetAllocatedBytesForCurrentThread(); }
                    catch (PlatformNotSupportedException) { return -1; }
                    catch (NotImplementedException) { return -1; }
                }

                void RejectConstructionReadiness(NativeCanonicalSaveResult candidate, FineSavePublicationBinding binding)
                {
                    var limits = fixture.Profile.Canonical.Serialized;
                    string text = System.Text.Encoding.UTF8.GetString(candidate.Session.GetCurrentBytes())
                        .Replace("\"Ready\":false,\"Paid\":20", "\"Ready\":true,\"Paid\":20");
                    Assert.That(text, Is.Not.EqualTo(System.Text.Encoding.UTF8.GetString(candidate.Session.GetCurrentBytes())));
                    var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
                    Assert.That(ContractJson.TryParse(System.Text.Encoding.UTF8.GetBytes(text), limits, issues, out var root), Is.True);
                    var frame = new ContractJsonWriter(limits);
                    DetachedCompleteSaveContract.WriteCanonicalNode(frame, root.Fields[2].Value);
                    var reference = binding.Reference;
                    var coherent = FineForegroundReference.Create(reference.RootIdentity, reference.RecoveryContext,
                        SpatialContractSha256.Compute(frame.Finish()), reference.AcceptedThrough, reference.ProcessedThrough,
                        reference.ClosedThrough, reference.Inputs, limits);
                    text = text.Replace(Convert.ToBase64String(reference.Encode(limits)), Convert.ToBase64String(coherent.Encode(limits)));
                    Assert.That(DetachedCompleteSaveContract.ParseValidateAndRoundTrip(System.Text.Encoding.UTF8.GetBytes(text),
                        freshContext).IsValid, Is.False, "Cold regeneration must refuse stale readiness even with a matching primary commitment.");
                    CollectionAssert.AreEqual(candidate.Session.GetCurrentBytes(), files.ReadAllBytes(path));
                }

                // Read-side placement-root restoration from the exact persisted member. No production caller publishes it.
                byte[] RestorePlacementRoot(NativeCanonicalSaveResult confirmed, string savePath = null,
                    ISpatialMigrationFileSystem saveFiles = null, DetachedCurrentTargetValidationContext validationContext = null)
                {
                    savePath ??= path;
                    saveFiles ??= files;
                    validationContext ??= liveContext;
                    var serialized = fixture.Profile.Canonical.Serialized;
                    byte[] onDisk = confirmed.Session.GetCurrentBytes();
                    CollectionAssert.AreEqual(onDisk, saveFiles.ReadAllBytes(savePath));
                    var parseIssues = new SpatialIssueCollector(serialized.MaximumDiagnostics);
                    Assert.That(ContractJson.TryParse(onDisk, serialized, parseIssues, out var saveRoot), Is.True);
                    var memberWriter = new ContractJsonWriter(serialized);
                    DetachedCompleteSaveContract.WriteCanonicalNode(memberWriter, saveRoot.Fields[2].Value.Fields
                        .Single(field => field.Key == FineNativeRoomContent.Owner).Value);
                    byte[] persisted = memberWriter.Finish();
                    var confirmedValidation = confirmed.Validation;
                    var trapPermission = validationContext.RecoveryInputs.TrapPermission(confirmedValidation.CompletedResearch);
                    string ownerJson = JsonUtility.ToJson(confirmedValidation.State);
                    FineNativeRoomContent.Placement[] Restore(byte[] candidateBytes) => FineNativeRoomContent.RestoreRoot(candidateBytes, serialized,
                        confirmedValidation.State, confirmedValidation.CorridorContent, trapPermission, validationContext, out _);

                    var roundTrip = FineNativeRoomContent.RestoreRoot(persisted, serialized, confirmedValidation.State, confirmedValidation.CorridorContent,
                        trapPermission, validationContext, out var cells);
                    var publishedPlacements = confirmedValidation.FinePublication.RoomPlacements.OrderBy(item => item.AssignmentId, StringComparer.Ordinal).ToArray();
                    CollectionAssert.AreEqual(persisted, Encode(roundTrip));
                    CollectionAssert.AreEqual(publishedPlacements.Select(Fields), roundTrip.Select(Fields));
                    CollectionAssert.AreEqual(publishedPlacements.Select(item => Address(item.ToForegroundAddress())),
                        roundTrip.Select(item => Address(item.ToForegroundAddress())));
                    CollectionAssert.AreEquivalent(roundTrip.Where(item => !item.InCustody).Select(item => item.AssignmentId), cells.Keys);
                    Assert.That(cells.Values.All(footprint => footprint.Count > 0), Is.True);

                    var placed = roundTrip.Where(item => !item.InCustody).ToArray();
                    var roomItem = placed.First(item => !item.Segment.HasValue);
                    var refusals = new Dictionary<string, byte[]>
                    {
                        ["dropped"] = Encode(roundTrip.Skip(1)),
                        ["missing-room"] = Mutate(roomItem, item => Moved(item, item.Local, "missing.room")),
                        ["missing-floor"] = Mutate(roomItem, item => Moved(item, item.Local, item.RoomInstanceId, "floor.missing")),
                        ["outside-room"] = Mutate(roomItem, item => Moved(item, new FineCell(400, 400), item.RoomInstanceId)),
                        ["display-tile"] = Mutate(roomItem, item => Moved(item, new FineCell(item.Local.X + FineProjection.Scale, item.Local.Y),
                            item.RoomInstanceId)),
                        ["trailing"] = persisted.Concat(new byte[] { (byte)' ' }).ToArray(),
                    };
                    // The fixture goblin stays at (0, 0); its footprint covers (1, 0), where the original overlap draft was refused.
                    var monster = placed.Single(item => item.AssignmentId == goblin.AssignmentId);
                    Assert.That(monster.Local, Is.EqualTo(new FineCell(0, 0)), "The fixture goblin anchors the overlap case.");
                    var spikeRecord = roundTrip.Single(item => item.AssignmentId == trap.AssignmentId);
                    var overlapping = spikeRecord.InCustody || spikeRecord.Segment.HasValue
                        ? placed.Single(item => item.AssignmentId == loot.AssignmentId) : spikeRecord;
                    Assert.That(overlapping.RoomInstanceId, Is.EqualTo(monster.RoomInstanceId));
                    refusals["overlapping-footprint"] = Mutate(overlapping, item => Moved(item, new FineCell(1, 0), item.RoomInstanceId));
                    foreach (var heldItem in roundTrip.Where(item => item.InCustody))
                        refusals["custody-cleared"] = Mutate(heldItem, item => Moved(item, item.Local, item.RoomInstanceId, inCustody: false));
                    foreach (var edgeItem in placed.Where(item => item.Segment.HasValue))
                    {
                        refusals["edge-lineage"] = Mutate(edgeItem, item => Relocated(item, edgeLocation => edgeLocation.EdgeLineage = new string('0', 64)));
                        refusals["edge-missing"] = Mutate(edgeItem, item => Relocated(item, edgeLocation => edgeLocation.EdgeId = "missing.edge"));
                        refusals["edge-segment"] = Mutate(edgeItem, item => Relocated(item, edgeLocation => edgeLocation.Segment++));
                        refusals["edge-as-room"] = Mutate(edgeItem, item => Moved(item, new FineCell(4, 0), monster.RoomInstanceId));
                    }
                    foreach (var refusal in refusals)
                        Assert.Throws<InvalidDataException>(() => Restore(refusal.Value), refusal.Key);

                    // Carried defect (PR #285 review): a stored footprint past its room edge or corner in any
                    // orientation, or past its passage segment, refuses with the one stable bounds reason. The
                    // canonical owner is shifted to the same display tile so only the footprint is wrong.
                    var roomRecord = confirmedValidation.State.Floors.SelectMany(item => item.Layout.Rooms)
                        .Single(item => item.RoomInstanceId == roomItem.RoomInstanceId);
                    var roomFrame = fixture.Production.Catalog.Rooms.Single(item => item.RoomDefinitionId == roomRecord.RoomDefinitionId).GrossFootprint;
                    var roomShape = Shape(roomItem.AssignmentId);
                    for (int turns = 0; turns < 4; turns++)
                    {
                        bool swapped = turns % 2 == 1;
                        int right = roomFrame.Width * FineProjection.Scale - (swapped ? roomShape.Height : roomShape.Width);
                        int top = roomFrame.Height * FineProjection.Scale - (swapped ? roomShape.Width : roomShape.Height);
                        foreach (var (x, y) in new[] { (right + 1, 0), (0, top + 1), (right + 1, top + 1) })
                            RequireOutsideBounds($"room ({x}, {y}) turns {turns}", roomItem,
                                Moved(roomItem, new FineCell(x, y), roomItem.RoomInstanceId, quarterTurns: turns));
                    }
                    foreach (var edgeItem in placed.Where(item => item.Segment.HasValue))
                    {
                        var edgeShape = Shape(edgeItem.AssignmentId);
                        for (int turns = 0; turns < 4; turns++)
                        {
                            bool swapped = turns % 2 == 1;
                            int x = FineProjection.Scale - (swapped ? edgeShape.Height : edgeShape.Width) + 1;
                            int y = FineProjection.Scale - (swapped ? edgeShape.Width : edgeShape.Height) + 1;
                            // A stored anchor stays inside its 5x5 segment; a 1x1 fixture cannot overrun it.
                            if (x >= FineProjection.Scale || y >= FineProjection.Scale) continue;
                            int quarterTurns = turns;
                            RequireOutsideBounds($"edge ({x}, {y}) turns {turns}", edgeItem, Relocated(edgeItem, edgeLocation =>
                            {
                                edgeLocation.X = x; edgeLocation.Y = y; edgeLocation.QuarterTurns = quarterTurns;
                            }));
                        }
                    }
                    Assert.That(JsonUtility.ToJson(confirmedValidation.State), Is.EqualTo(ownerJson), "Restoration must not edit the canonical owner.");
                    CollectionAssert.AreEqual(onDisk, saveFiles.ReadAllBytes(savePath));
                    return persisted;

                    FineNativeRoomContent.Placement Relocated(FineNativeRoomContent.Placement item, Action<FineDraftLocation> alteration)
                    {
                        var location = new FineDraftLocation { EdgeId = item.EdgeId, EdgeLineage = item.EdgeLineage,
                            Segment = item.Segment.Value, X = item.Local.X, Y = item.Local.Y, QuarterTurns = (int)item.Orientation };
                        alteration(location);
                        return new FineNativeRoomContent.Placement(item.AssignmentId, item.FloorInstanceId, location, item.PaidMana);
                    }

                    byte[] Mutate(FineNativeRoomContent.Placement targetItem, Func<FineNativeRoomContent.Placement, FineNativeRoomContent.Placement> alteration) =>
                        Encode(roundTrip.Select(item => ReferenceEquals(item, targetItem) ? alteration(item) : item));
                    FineNativeRoomContent.Placement Moved(FineNativeRoomContent.Placement item, FineCell destinationCell, string roomId,
                        string floorId = null, bool? inCustody = null, int? quarterTurns = null)
                    {
                        var shifted = new FineNativeRoomContent.Placement(item.AssignmentId, floorId ?? item.FloorInstanceId,
                            new FineDraftLocation { RoomInstanceId = roomId, Segment = -1, X = destinationCell.X, Y = destinationCell.Y,
                                QuarterTurns = quarterTurns ?? (int)item.Orientation }, item.PaidMana);
                        return inCustody ?? item.InCustody ? shifted.ReturnToCustody() : shifted;
                    }
                    (int Width, int Height) Shape(string assignmentId)
                    {
                        var (option, category) = confirmedValidation.State.Floors.SelectMany(item => item.RoomContents.Assignments)
                            .Where(item => item.AssignmentId == assignmentId).Select(item => (item.OptionId, item.CategoryId))
                            .Concat(confirmedValidation.CorridorContent.Assignments.Where(item => item.AssignmentId == assignmentId)
                                .Select(item => (item.OptionId, item.CategoryId))).Single();
                        // An option id also names its actor and trigger rows; the placement shape is the row of its category.
                        string kind = category == MvpDungeonPlacementIds.MonsterCategoryId ? "Monster"
                            : category == MvpDungeonPlacementIds.TrapCategoryId ? "Trap" : "Loot";
                        var values = JsonUtility.FromJson<FineDetachedForeground.Manifest>(Encoding.UTF8.GetString(manifest)).Rows
                            .Single(row => row.Id == option && row.Kind == kind).Values;
                        return (values[1], values[2]);
                    }
                    void RequireOutsideBounds(string label, FineNativeRoomContent.Placement targetItem, FineNativeRoomContent.Placement moved)
                    {
                        Assert.That(CanonicalSpatialSaveContracts.TryCanonicalize(confirmedValidation.State,
                            validationContext.Limits.Spatial, out var shifted), Is.True, label);
                        if (!moved.Segment.HasValue)
                            shifted.Floors.Single(item => item.FloorInstanceId == moved.FloorInstanceId).RoomContents.Assignments
                                .Single(item => item.AssignmentId == moved.AssignmentId).RoomLocalPosition = FineProjection.StructuralTile(moved.Local);
                        byte[] candidateBytes = Mutate(targetItem, _ => moved);
                        var error = Assert.Throws<InvalidDataException>(() => FineNativeRoomContent.RestoreRoot(candidateBytes, serialized,
                            shifted, confirmedValidation.CorridorContent, trapPermission, validationContext, out _), label);
                        Assert.That(error.Message, Is.EqualTo(FineNativeRoomContent.OutsideBoundsReason), label);
                    }
                    byte[] Encode(IEnumerable<FineNativeRoomContent.Placement> items)
                    {
                        var encoder = new ContractJsonWriter(serialized);
                        FineNativeRoomContent.Write(encoder, items);
                        return encoder.Finish();
                    }
                    (string, string, string, string, string, int?, FineCell, CardinalOrientation, double, bool) Fields(
                        FineNativeRoomContent.Placement item) => (item.AssignmentId, item.FloorInstanceId, item.RoomInstanceId,
                        item.EdgeId, item.EdgeLineage, item.Segment, item.Local, item.Orientation, item.PaidMana, item.InCustody);
                    (string, FineCell, CardinalOrientation, int?) Address(FineDetachedForeground.Address address) =>
                        (address.Assignment, address.RoomLocal, address.Orientation, address.Segment);
                }

                // Fork the custody-era save so the corridor redeployment cannot change the main expedition below.
                void VerifyCorridorPlacementRoot(NativeCanonicalSaveResult baselineSave)
                {
                    Assert.That(windows, Is.True, "The populated fixture forks real Windows files.");
                    string forkDirectory = Path.Combine(Application.persistentDataPath, "fine-starter-edge-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(forkDirectory);
                    string forkPath = Path.GetFullPath(Path.Combine(forkDirectory, "save.json"));
                    File.WriteAllBytes(forkPath, files.ReadAllBytes(path));
                    File.WriteAllBytes(forkPath + ".fine-input.receipt", files.ReadAllBytes(path + ".fine-input.receipt"));
                    var forkPreflight = SpatialMigrationFileSystemSelector.Evaluate(forkPath);
                    Assert.That(forkPreflight.IsSupported, Is.True, forkPreflight.Reason);
                    var forkFiles = forkPreflight.FileSystem;
                    var forkWall = new Clock { Seconds = wall.Seconds, Fraction = wall.Fraction };
                    var forkTime = new TimeService(new SimpleLogger(false), inputs.Bootstrap.tickSeconds, 300, forkWall,
                        () => forkWall.Seconds - 100d + forkWall.Fraction / 10000000d);
                    var forkContext = new DetachedCurrentTargetValidationContext(inputs.Compatibility, fixture.Production,
                        LegacyGameplayConfigurationContract.SerializeCanonical(inputs.Configuration), fixture.Profile.Canonical,
                        inputs.Occupancy, monsterRecovery: inputs.Monsters);
                    forkContext.BindRecoveryInputs(inputs);
                    forkContext.BindFineNative(manifest, forkTime, fixture.Acquisition, fixture.RemovalPolicy, rootLimits: FineRootTestLimits.Production);
                    var forked = OpenHeld(forkPath, forkFiles, forkContext, fixture.Profile);
                    Assert.That(forked.IsSuccess, Is.True, forked.Reason);
                    CollectionAssert.AreEqual(baselineSave.Session.GetCurrentBytes(), forked.Session.GetCurrentBytes());

                    var forkFloor = forked.Validation.State.Floors.Single();
                    var forkCorridor = forkFloor.Layout.Edges.Single(edge => edge.ConnectionKind == FloorRouteConnectionKind.PhysicalCorridor);
                    var forkProjection = new FineFloorProjection(forkFloor, fixture.Production.Catalog,
                        new SpatialValidationWorkloadLimits(fixture.Profile.Canonical.Spatial.MaximumMaterializedTiles), Array.Empty<FineCell>());
                    var forkSite = forkProjection.AtPassage(forkCorridor.EdgeId, 0, new FineCell(2, 1));
                    var forkOnEdge = new FineRoomCustodyIntent { FloorInstanceId = floor, PriceIdentity = fixture.Acquisition.Identity,
                        Redeployments = new[] { new FineRoomRedeployment { AssignmentId = trap.AssignmentId, Location = new FineDraftLocation {
                            EdgeId = forkCorridor.EdgeId, EdgeLineage = forkSite.Lineage, Segment = 0, X = 2, Y = 1, QuarterTurns = 1 } } } };
                    var forkStore = DetachedCanonicalWriteAuthority.OpenFineRoomContentDraft(forkPath, forkFiles, forked.Session, forkContext, fixture.Profile);
                    var forkJournal = new DungeonDraftJournal { FormatVersion = FineSuccessorRegistry.DraftJournal, DraftId = Guid.NewGuid().ToString("N"),
                        BaselineFingerprint = FineNativeBootstrap.LayoutIdentity(forked.Session.GetCurrentBytes(), forkContext),
                        RuleIdentity = forkContext.FineRecoveryDigest, Commands = Array.Empty<DungeonDraftCommand>() };
                    byte[] forkJournalStart = DungeonDraftFormat.Encode(forkJournal);
                    Assert.That(forkStore.Write(null, forkJournalStart), Is.True);
                    forkJournal.PrefixSequence = 1;
                    forkJournal.Commands = new[] { forkOnEdge.Command(1) };
                    byte[] forkJournalEdit = DungeonDraftFormat.Encode(forkJournal);
                    Assert.That(forkStore.Write(forkJournalStart, forkJournalEdit), Is.True);
                    var forkDeployed = DetachedCanonicalWriteAuthority.CommitFineRoomContentDraft(forkPath, forkFiles, forked.Session,
                        forkContext, fixture.Profile, forkJournalEdit, null);
                    Assert.That(forkDeployed.IsSuccess, Is.True, forkDeployed.Reason);
                    var reopenedFork = OpenHeld(forkPath, forkFiles, forkContext, fixture.Profile);
                    Assert.That(reopenedFork.IsSuccess, Is.True, reopenedFork.Reason);
                    CollectionAssert.AreEqual(forkDeployed.Session.GetCurrentBytes(), reopenedFork.Session.GetCurrentBytes());
                    Assert.That(reopenedFork.Validation.CorridorContent.Assignments.Single().AssignmentId, Is.EqualTo(trap.AssignmentId));

                    byte[] forkEdgeRoot = RestorePlacementRoot(reopenedFork, forkPath, forkFiles, forkContext);
                    var forkEdgeRecord = FineNativeRoomContent.ReadRoot(forkEdgeRoot, fixture.Profile.Canonical.Serialized)
                        .Single(item => item.Segment.HasValue);
                    Assert.That(forkEdgeRecord.AssignmentId, Is.EqualTo(trap.AssignmentId));
                    Assert.That(forkEdgeRecord.EdgeId, Is.EqualTo(forkCorridor.EdgeId));
                    Assert.That(forkEdgeRecord.EdgeLineage, Is.EqualTo(forkSite.Lineage));
                    Assert.That((forkEdgeRecord.Segment, forkEdgeRecord.Local, forkEdgeRecord.Orientation, forkEdgeRecord.InCustody, forkEdgeRecord.PaidMana),
                        Is.EqualTo(((int?)0, new FineCell(2, 1), CardinalOrientation.Ninety, false, 20d)));
                    Assert.Throws<InvalidDataException>(() => FineNativeRoomContent.RestoreRoot(forkEdgeRoot, fixture.Profile.Canonical.Serialized,
                        baselineSave.Validation.State, baselineSave.Validation.CorridorContent,
                        liveContext.RecoveryInputs.TrapPermission(baselineSave.Validation.CompletedResearch), liveContext, out _),
                        "An edge record cannot restore against an owner without its corridor assignment.");
                    CollectionAssert.AreEqual(baselineSave.Session.GetCurrentBytes(), files.ReadAllBytes(path), "The fork must not touch the main save.");
                }

                // Carried defect (PR #285 review): moving the placed loot so its footprint leaves the room
                // in any orientation. Preview returns the stable reason without throwing; commit refuses with
                // the same reason and leaves the save and the acknowledged draft byte-identical; a footprint
                // flush against an edge or corner is never refused for bounds.
                void VerifyFootprintBounds(NativeCanonicalSaveResult baselineSave)
                {
                    var values = JsonUtility.FromJson<FineDetachedForeground.Manifest>(Encoding.UTF8.GetString(manifest)).Rows
                        .Single(row => row.Kind == "Loot" && row.Id == MvpDungeonPlacementIds.BasicLootNodeOptionId).Values;
                    var roomInstance = baselineSave.Validation.State.Floors.Single().Layout.Rooms.Single(item => item.RoomInstanceId == room);
                    var gross = fixture.Production.Catalog.Rooms.Single(item => item.RoomDefinitionId == roomInstance.RoomDefinitionId).GrossFootprint;
                    int frameWidth = gross.Width * FineProjection.Scale, frameHeight = gross.Height * FineProjection.Scale;
                    var editor = DetachedCanonicalWriteAuthority.OpenFineRoomEditor(baselineSave.Session);
                    Assert.That(editor, Is.Not.Null);
                    byte[] saveBefore = files.ReadAllBytes(path);
                    CollectionAssert.AreEqual(baselineSave.Session.GetCurrentBytes(), saveBefore);
                    for (int turns = 0; turns < 4; turns++)
                    {
                        bool swapped = turns % 2 == 1;
                        int right = frameWidth - (swapped ? values[2] : values[1]);
                        int top = frameHeight - (swapped ? values[1] : values[2]);
                        foreach (var (x, y) in new[] { (right + 1, 0), (right + 1, top / 2), (0, top + 1), (right / 2, top + 1),
                                     (right + 1, top + 1), (frameWidth, frameHeight) })
                        {
                            string label = $"outside ({x}, {y}) turns {turns} in {frameWidth}x{frameHeight}";
                            FineNativeRoomContent.Effect refused = null;
                            Assert.DoesNotThrow(() => refused = editor.Preview(MoveLoot(x, y, turns)), label);
                            Assert.That(refused, Is.Null, label);
                            Assert.That(editor.Reason, Is.EqualTo(FineNativeRoomContent.OutsideBoundsReason), label);
                        }
                        foreach (var (x, y) in new[] { (right, 0), (right, top / 2), (0, top), (right / 2, top), (right, top) })
                        {
                            string label = $"exact ({x}, {y}) turns {turns} in {frameWidth}x{frameHeight}";
                            Assert.DoesNotThrow(() => editor.Preview(MoveLoot(x, y, turns)), label);
                            Assert.That(editor.Reason, Is.Not.EqualTo(FineNativeRoomContent.OutsideBoundsReason), label);
                        }
                        var (store, draftBytes) = Acknowledge(baselineSave, MoveLoot(right + 1, top + 1, turns));
                        var committed = CommitContent(baselineSave, draftBytes, null);
                        Assert.That(committed.IsSuccess, Is.False, $"commit turns {turns}");
                        Assert.That(committed.Reason, Is.EqualTo(FineNativeRoomContent.OutsideBoundsReason), $"commit turns {turns}");
                        CollectionAssert.AreEqual(saveBefore, files.ReadAllBytes(path), "A refused commit leaves the save byte-identical.");
                        CollectionAssert.AreEqual(saveBefore, baselineSave.Session.GetCurrentBytes());
                        CollectionAssert.AreEqual(draftBytes, store.Read(), "A refused commit leaves the acknowledged draft byte-identical.");
                        Assert.That(store.Delete(draftBytes), Is.True);
                    }

                    FineRoomContentIntent MoveLoot(int x, int y, int turns) => new FineRoomContentIntent {
                        FloorInstanceId = floor, PriceIdentity = fixture.Acquisition.Identity,
                        Moves = new[] { new FineDraftReposition { FloorInstanceId = floor, AssignmentId = loot.AssignmentId,
                            Source = At(6, 6), Destination = At(x, y, turns) } }
                    };
                }

                (FileDungeonDraftStore Store, byte[] Bytes) Acknowledge(NativeCanonicalSaveResult baselineSave, FineRoomContentIntent roomIntent)
                {
                    var store = DetachedCanonicalWriteAuthority.OpenFineRoomContentDraft(path, files,
                        baselineSave.Session, liveContext, fixture.Profile);
                    var next = new DungeonDraftJournal {
                        FormatVersion = FineSuccessorRegistry.DraftJournal, DraftId = Guid.NewGuid().ToString("N"),
                        BaselineFingerprint = FineNativeBootstrap.LayoutIdentity(baselineSave.Session.GetCurrentBytes(), liveContext),
                        RuleIdentity = liveContext.FineRecoveryDigest, Commands = Array.Empty<DungeonDraftCommand>()
                    };
                    byte[] startBytes = DungeonDraftFormat.Encode(next);
                    Assert.That(store.Write(null, startBytes), Is.True);
                    next.PrefixSequence = 1;
                    next.Commands = new[] { roomIntent.Command(1) };
                    byte[] editBytes = DungeonDraftFormat.Encode(next);
                    Assert.That(store.Write(startBytes, editBytes), Is.True);
                    return (store, editBytes);
                }

                NativeCanonicalSaveResult CommitContent(NativeCanonicalSaveResult baselineSave, byte[] contentBytes, GateEvaluationInput? permission) =>
                    DetachedCanonicalWriteAuthority.CommitFineRoomContentDraft(path, files, baselineSave.Session, liveContext,
                        fixture.Profile, contentBytes, permission);
            }
        }

        [TestCase(false, false, 0)]
        [TestCase(true, false, 0)]
        [TestCase(true, true, 0, TestName = "H1FineNativeConcurrentColdReopenAndWaitingLanding")]
        [TestCase(true, true, 1, TestName = "H1FineNativeReplayAuthenticationDirectIdleObservation")]
        [TestCase(true, true, 2, TestName = "H1FineNativeReplayAuthenticationSplitIdleObservation")]
        [TestCase(true, true, 3, TestName = "H1FineNativeReplayV2DirectIdleObservation")]
        [TestCase(true, true, 4, TestName = "H1FineNativeReplayV2SplitIdleObservation")]
        [TestCase(true, true, 5, TestName = "H1FineOccupiedRootPreservesConcurrentExecutionAndContinuation")]
        public void H1FineNativeFloorShellRequiresEntitlementAndPaysCanonicalBasis(bool entitled, bool concurrent, int idleProbe)
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("gd66.test.windows_only");
            // The occupied root carries complete coordinator state; it is sized against the
            // production serialization profile rather than the small shared test profile.
            var fixture = Fixture.Create("\"lastSavedUtcUnix\":100", productionTrapRules: true,
                workloadProfile: idleProbe == 5 ? SaveSpatialMigrationLimitsLoader.Load(
                    File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile : null);
            var inputs = WithActiveMana(fixture, traps: true, monsterology: true, revival: RevivalConfiguration(false));
            const string research = "Assets/_Project/Data/Production/Research/Dungeon_Builder_Research_Export_Bundle/architecture/";
            var floors = new FineFloorConstructionRules(
                File.ReadAllBytes("Assets/_Project/Resources/floor_construction_profiles.json"),
                File.ReadAllBytes(research + "research_nodes.json"), File.ReadAllBytes(research + "tables.json"),
                fixture.Production, fixture.Profile.Canonical);
            byte[] manifest = File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
            var balance = JsonUtility.FromJson<ContentAcquisitionEconomyConfiguration>(
                File.ReadAllText("Assets/_Project/Resources/content_acquisition_economy.json"));
            // This isolated fixture starts funded so the test exercises the actual paid purchase.
            balance.StartingMana = 750;
            Assert.That(ContentAcquisitionEconomySnapshot.TryCreate(balance, inputs.Economy, fixture.Profile.Canonical,
                out var acquisition), Is.True);
            var initial = new SaveData { completedResearch = new CompletedResearchState {
                ProjectIds = entitled ? new[] { "ac_100" } : Array.Empty<string>()
            }};
            string directory = Path.Combine(Application.persistentDataPath, "fine-shell-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.GetFullPath(Path.Combine(directory, "save.json"));
            var preflight = SpatialMigrationFileSystemSelector.Evaluate(path);
            Assert.That(preflight.IsSupported, Is.True, preflight.Reason);
            var files = new ObservedFileSystem(preflight.FileSystem);
            var started = CreateHeld(path, files, initial, fixture.Production,
                fixture.Profile, acquisition, inputs, new UnixTimePoint(100, 0), manifest, floors);
            Assert.That(started.IsSuccess, Is.True, started.Reason);
            var context = Context(floors);
            var baseline = OpenHeld(path, files, context, fixture.Profile);
            Assert.That(baseline.IsSuccess, Is.True, baseline.Reason);
            if (idleProbe >= 3)
            {
                baseline = DetachedCanonicalWriteAuthority.TransitionEmptyFineRoot(path, files, baseline.Session, context, fixture.Profile);
                Assert.That(baseline.IsSuccess, Is.True, baseline.Reason);
                CollectionAssert.AreEqual(baseline.Session.GetCurrentBytes(),
                    OpenHeld(path, files, Context(floors), fixture.Profile).Session.GetCurrentBytes());
            }
            var draft = DetachedCanonicalWriteAuthority.OpenFineStarterDraft(path, files, baseline.Session, context, fixture.Profile);
            var journal = new DungeonDraftJournal { FormatVersion = FineSuccessorRegistry.DraftJournal,
                DraftId = Guid.NewGuid().ToString("N"), BaselineFingerprint = FineNativeBootstrap.LayoutIdentity(baseline.Session.GetCurrentBytes(), context),
                RuleIdentity = context.FineRecoveryDigest, Commands = Array.Empty<DungeonDraftCommand>() };
            var empty = DungeonDraftFormat.Encode(journal);
            Assert.That(draft.Write(null, empty), Is.True);
            const string floor = "compat.floor.00";
            var intent = new FineStarterIntent { Route = new[] {
                new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Reset, FloorInstanceId = floor },
                Move("fixed.entrance", 4, 3), Move("legacy-room.00", 4, 6), Move("fixed.completion", 5, 10),
                Link("entrance", "legacy-room.00", "route", "south", new TileCoordinate(5, 5)),
                Link("legacy-room.00", "completion", "north", "route")
            } };
            journal.PrefixSequence = 1;
            journal.Commands = new[] { FineStarterDraftJournal.Command(intent, 1) };
            var acknowledged = DungeonDraftFormat.Encode(journal);
            Assert.That(draft.Write(empty, acknowledged), Is.True);
            var built = DetachedCanonicalWriteAuthority.CommitFineStarterDraft(path, files, baseline.Session, context, fixture.Profile, acknowledged);
            Assert.That(built.IsSuccess, Is.True, built.Reason);
            var original = files.ReadAllBytes(path);
            var originalReceipt = files.ReadAllBytes(path + ".fine-input.receipt");
            Assert.That(Purchase(built.Session, false).IsSuccess, Is.False);
            CollectionAssert.AreEqual(original, files.ReadAllBytes(path));
            var purchased = Purchase(built.Session, true);
            if (!entitled)
            {
                Assert.That(purchased.Reason, Is.EqualTo(FloorConstructionResearchAuthority.ResearchRequiredReason));
                CollectionAssert.AreEqual(original, files.ReadAllBytes(path));
                CollectionAssert.AreEqual(originalReceipt, files.ReadAllBytes(path + ".fine-input.receipt"));
                return;
            }

            Assert.That(purchased.IsSuccess, Is.True, purchased.Reason);
            var shell = purchased.Validation.State.Floors.Single(item => item.FloorIndex == 1);
            Assert.That(shell.FloorInstanceId, Is.EqualTo("canonical.floor.01"));
            Assert.That(shell.ActivationState, Is.EqualTo(FloorActivationState.Inactive));
            Assert.That(shell.Layout.Rooms, Is.Empty);
            Assert.That(purchased.Validation.Investment.Single(item => item.StructureId == StructuralInvestment.ShellId(shell.FloorInstanceId))
                .ConstructionMana, Is.EqualTo(450));
            Assert.That(purchased.RuntimeProjection.structureRuntime.ManaReserve,
                Is.EqualTo(built.RuntimeProjection.structureRuntime.ManaReserve - 450));
            Assert.That(purchased.Validation.FinePublication.Reference.Inputs.Last().Kind,
                Is.EqualTo(FineForegroundReference.InputKind.FloorShell));
            Assert.That(Purchase(built.Session, true).IsSuccess, Is.False);
            Assert.That(Purchase(purchased.Session, true).Reason, Is.EqualTo(FloorConstructionService.AlreadyConstructedReason));
            var durable = files.ReadAllBytes(path);
            var receipt = files.ReadAllBytes(path + ".fine-input.receipt");
            Assert.That(OpenHeld(path, files, Context(null), fixture.Profile).IsSuccess, Is.False);
            CollectionAssert.AreEqual(durable, files.ReadAllBytes(path));
            CollectionAssert.AreEqual(receipt, files.ReadAllBytes(path + ".fine-input.receipt"));
            var cold = OpenHeld(path, files, Context(floors), fixture.Profile);
            Assert.That(cold.IsSuccess, Is.True, cold.Reason);
            CollectionAssert.AreEqual(durable, cold.Session.GetCurrentBytes());
            TestContext.WriteLine($"paid native floor shell={shell.FloorInstanceId}, basis=450, publication={cold.Validation.FinePublication.Sequence}, path={path}");

            var reopenedContext = Context(floors);
            var layoutBase = OpenHeld(path, files, reopenedContext, fixture.Profile);
            Assert.That(layoutBase.IsSuccess, Is.True, layoutBase.Reason);
            Assert.That(DetachedCanonicalWriteAuthority.ActivateFineFloorTwo(path, files, layoutBase.Session, reopenedContext, fixture.Profile).IsSuccess,
                Is.False, "A paid shell still needs eligible authored geometry.");
            CollectionAssert.AreEqual(durable, files.ReadAllBytes(path));
            var layoutJournal = new DungeonDraftJournal { FormatVersion = FineSuccessorRegistry.DraftJournal,
                DraftId = Guid.NewGuid().ToString("N"), BaselineFingerprint = FineNativeBootstrap.LayoutIdentity(durable, reopenedContext),
                RuleIdentity = reopenedContext.FineRecoveryDigest, Commands = Array.Empty<DungeonDraftCommand>() };
            var layoutStore = DetachedCanonicalWriteAuthority.OpenFineFloorLayoutDraft(path, files, layoutBase.Session, reopenedContext, fixture.Profile);
            var prefix = DungeonDraftFormat.Encode(layoutJournal);
            Assert.That(layoutStore.Write(null, prefix), Is.True);
            string second = shell.FloorInstanceId, newRoom = second + ".room.player.0000";
            var layout = new FineFloorLayoutIntent {
                Room = new IndependentRoomPlacementRequest { FloorInstanceId = second, RoomDefinitionId = "spatial.room.basic",
                    Anchor = new TileCoordinate(4, 6), Orientation = CardinalOrientation.Zero },
                ExpectedRoomId = newRoom,
                Route = new[] {
                    new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.MoveStructure, FloorInstanceId = second,
                        TargetId = second + ".fixed.entrance", Anchor = new TileCoordinate(4, 3) },
                    new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.MoveStructure, FloorInstanceId = second,
                        TargetId = second + ".fixed.completion", Anchor = new TileCoordinate(5, 10) },
                    SecondLink(second + ".node.entrance", newRoom + ".node", "route", "south", new TileCoordinate(5, 5)),
                    SecondLink(newRoom + ".node", second + ".node.completion", "north", "route")
                }
            };
            layoutJournal.PrefixSequence = 1;
            layoutJournal.Commands = new[] { layout.Command(1) };
            Assert.That(layoutJournal.Commands.Single().HasExactPayload, Is.True);
            var ready = DungeonDraftFormat.Encode(layoutJournal);
            Assert.That(layoutStore.Write(prefix, ready), Is.True);
            CollectionAssert.AreEqual(durable, files.ReadAllBytes(path));
            var placed = DetachedCanonicalWriteAuthority.CommitFineFloorLayoutDraft(path, files, layoutBase.Session, reopenedContext,
                fixture.Profile, ready, new GateEvaluationInput(RestrictedActionType.Purchase, true, false));
            Assert.That(placed.IsSuccess, Is.True, placed.Reason);
            var route = placed.Validation.State.Floors.Single(item => item.FloorIndex == 1);
            Assert.That(route.ActivationState, Is.EqualTo(FloorActivationState.Inactive));
            Assert.That(route.Layout.Rooms.Single().RoomInstanceId, Is.EqualTo(newRoom));
            Assert.That(route.Layout.Edges.Length, Is.EqualTo(2));
            Assert.That(route.Layout.Edges.All(edge => edge.AuthoredGeometry != null), Is.True);
            Assert.That(placed.RuntimeProjection.structureRuntime.ManaReserve, Is.LessThan(purchased.RuntimeProjection.structureRuntime.ManaReserve));
            var active = DetachedCanonicalWriteAuthority.ActivateFineFloorTwo(path, files, placed.Session, reopenedContext, fixture.Profile);
            Assert.That(active.IsSuccess, Is.True, active.Reason);
            Assert.That(active.Validation.State.Floors.All(item => item.ActivationState == FloorActivationState.Active), Is.True);
            Assert.That(active.RuntimeProjection.structureRuntime.ManaReserve, Is.EqualTo(placed.RuntimeProjection.structureRuntime.ManaReserve));
            var freshlyOpened = OpenHeld(path, files, Context(floors), fixture.Profile);
            Assert.That(freshlyOpened.IsSuccess, Is.True, freshlyOpened.Reason);
            CollectionAssert.AreEqual(active.Session.GetCurrentBytes(), freshlyOpened.Session.GetCurrentBytes());
            Assert.That(freshlyOpened.Validation.FinePublication.Reference.Inputs.Last().Kind,
                Is.EqualTo(FineForegroundReference.InputKind.FloorActivation));
            TestContext.WriteLine($"native authored Floor 2 active, publication={freshlyOpened.Validation.FinePublication.Sequence}, path={path}");
            if (concurrent) QualifyConcurrent(freshlyOpened);

            void QualifyConcurrent(NativeCanonicalSaveResult opened)
            {
                var wall = new Clock();
                var time = new TimeService(new SimpleLogger(false), inputs.Bootstrap.tickSeconds,
                    inputs.Bootstrap.timeRules.detectClockSkewSeconds, wall,
                    () => wall.Seconds - 100d + wall.Fraction / 10000000d);
                var liveContext = Context(floors, time);
                var live = OpenHeld(path, files, liveContext, fixture.Profile);
                Assert.That(live.IsSuccess, Is.True, live.Reason);
                CollectionAssert.AreEqual(opened.Session.GetCurrentBytes(), live.Session.GetCurrentBytes());
                var roomContent = new FineRoomContentIntent { FloorInstanceId = second, PriceIdentity = acquisition.Identity,
                    Purchases = new[] {
                        Buy(MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId, 0, 0),
                        Buy(MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId, 2, 0),
                        Buy(MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.BasicLootNodeOptionId, 6, 6)
                    }};
                var contentStore = DetachedCanonicalWriteAuthority.OpenFineRoomContentDraft(path, files, live.Session, liveContext, fixture.Profile);
                var contents = new DungeonDraftJournal { FormatVersion = FineSuccessorRegistry.DraftJournal,
                    DraftId = Guid.NewGuid().ToString("N"), BaselineFingerprint = FineNativeBootstrap.LayoutIdentity(live.Session.GetCurrentBytes(), liveContext),
                    RuleIdentity = liveContext.FineRecoveryDigest, Commands = Array.Empty<DungeonDraftCommand>() };
                var initialJournal = DungeonDraftFormat.Encode(contents);
                Assert.That(contentStore.Write(null, initialJournal), Is.True);
                contents.PrefixSequence = 1;
                contents.Commands = new[] { roomContent.Command(1) };
                var committedJournal = DungeonDraftFormat.Encode(contents);
                Assert.That(contentStore.Write(initialJournal, committedJournal), Is.True);
                live = DetachedCanonicalWriteAuthority.CommitFineRoomContentDraft(path, files, live.Session, liveContext,
                    fixture.Profile, committedJournal, new GateEvaluationInput(RestrictedActionType.Purchase, true, false));
                Assert.That(live.IsSuccess, Is.True, live.Reason);
                time.AdoptFineForeground(live);

                FineDetachedForeground.NativeExecution Execution() => live.Validation.FinePublication.Execution;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                double observationMs = 0, prepareMs = 0, workMs = 0, commitMs = 0, longestGrantMs = 0;
                int cuts = 0, bounds = 0, workGrants = 0, longestCutGrants = 0;
                long prepareAllocated = 0, workAllocated = 0, commitAllocated = 0;
                long editorHeapStart = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                long editorHeapHigh = editorHeapStart;
                bool verifiedPrivatePause = false, recoveredReceiptPublication = false, tracksAllocations = true;
                int incumbent = 0, incoming = 0, terminalsAtOverlap = 0;
                bool overlapSeen = false, waited = false, secondLanded = false, destinationRecovered = false, crossedTrap = false;
                bool waitingReopened = false, crossingReopened = false;
                string secondTrap = live.Validation.State.Floors.Single(item => item.FloorIndex == 1).RoomContents.Assignments
                    .Single(item => item.CategoryId == MvpDungeonPlacementIds.TrapCategoryId).AssignmentId;
                Admit();
                long idleStart = live.Validation.FinePublication.Reference.AcceptedThrough;
                int replayRun = Execution().OccupiedFloors[floor].Sequence;
                var startBodies = BodyPositions(Execution().OccupiedFloors[floor]);
                if (idleProbe == 2 || idleProbe == 4) AcceptIdle(10001, idleStart + 1);
                if (idleProbe != 0) AcceptIdle(20001, idleStart + 2);
                for (int i = 0; i < 100 && (!secondLanded || Execution().TerminalCount < terminalsAtOverlap + 2); i++)
                {
                    var owners = Execution().OccupiedFloors;
                    if (!owners.ContainsKey(floor) && !overlapSeen)
                    {
                        if (owners.TryGetValue(second, out var explorer))
                        {
                            incumbent = explorer.Sequence;
                            incoming = live.RuntimeProjection.runHistory.NextRunSequence;
                            terminalsAtOverlap = Execution().TerminalCount;
                            Admit();
                            var together = Execution().OccupiedFloors;
                            Assert.That(together[second].Sequence, Is.EqualTo(incumbent));
                            Assert.That(together[floor].Sequence, Is.EqualTo(incoming));
                            Assert.That(together[floor].AdmittedAt.CompareTo(together[second].AdmittedAt), Is.Positive);
                            int expectedNext = live.RuntimeProjection.runHistory.NextRunSequence;
                            var prevented = DetachedCanonicalWriteAuthority.AdmitFineNativeManual(path, files,
                                live.Session, liveContext, fixture.Profile);
                            Assert.That(prevented.IsSuccess, Is.False);
                            Assert.That(live.RuntimeProjection.runHistory.NextRunSequence, Is.EqualTo(expectedNext));
                            time.AdoptFineForeground(live);
                            overlapSeen = true;
                        }
                        else Admit();
                    }

                    wall.Seconds++;
                    var observe = time.CaptureForegroundObservation(live.Session);
                    var elapsed = System.Diagnostics.Stopwatch.StartNew();
                    live = DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(path, files, live.Session, liveContext,
                        fixture.Profile, observe);
                    observationMs += elapsed.Elapsed.TotalMilliseconds;
                    Assert.That(live.IsSuccess, Is.True, live.Reason);
                    time.AdoptFineForeground(live);
                    if (overlapSeen && bounds == 0)
                    {
                        var liveBytes = live.Session.GetCurrentBytes();
                        var coldContext = Context(floors, time);
                        var check = new DetachedCanonicalWriteAuthority.FineColdOpen(path, files, coldContext, fixture.Profile, Held(path, files));
                        elapsed.Restart();
                        int grants = 1;
                        while (!check.Continue(11)) Assert.That(++grants, Is.LessThan(5000));
                        Assert.That(check.Result.IsSuccess, Is.True, check.Result.Reason);
                        Assert.That(check.Result.Validation.FinePublication.Execution.Identity, Is.EqualTo(Execution().Identity));
                        Assert.That(check.Result.Validation.FinePublication.Execution.OccupiedFloors.Count, Is.EqualTo(2));
                        Assert.That(check.Result.Validation.FinePublication.Reference.AcceptedThrough,
                            Is.GreaterThan(check.Result.Validation.FinePublication.Reference.ClosedThrough));
                        CollectionAssert.AreEqual(liveBytes, check.Result.Session.GetCurrentBytes());
                        TestContext.WriteLine($"native concurrent cold reopen: {elapsed.Elapsed.TotalMilliseconds:F2} ms, {grants} grants, {liveBytes.Length} serialized bytes");
                        liveContext = coldContext;
                        live = check.Result;
                        time.AdoptFineForeground(live);
                        bounds++;
                    }
                    while (live.Validation.FinePublication.Reference.ClosedThrough < live.Validation.FinePublication.Reference.AcceptedThrough)
                    {
                        var published = live;
                        long allocated = ThreadAllocated();
                        elapsed.Restart();
                        var work = DetachedCanonicalWriteAuthority.PrepareFineNativeCut(path, files,
                            published.Session, liveContext, fixture.Profile);
                        prepareMs += elapsed.Elapsed.TotalMilliseconds;
                        prepareAllocated += ThreadAllocated() - allocated;
                        Assert.That(work, Is.Not.Null);
                        int grants = 0;
                        bool ready;
                        do
                        {
                            allocated = ThreadAllocated();
                            elapsed.Restart();
                            ready = work.Continue(1);
                            double grantMs = elapsed.Elapsed.TotalMilliseconds;
                            workMs += grantMs;
                            workAllocated += ThreadAllocated() - allocated;
                            longestGrantMs = Math.Max(longestGrantMs, grantMs);
                            Assert.That(++grants, Is.LessThan(2000));
                            if (!ready && !verifiedPrivatePause && Execution().OccupiedFloors.Count == 2)
                            {
                                var bytes = published.Session.GetCurrentBytes();
                                CollectionAssert.AreEqual(bytes, files.ReadAllBytes(path));
                                var receipt = FineAcceptedInputReceipt.Read(files.ReadAllBytes(path + ".fine-input.receipt"));
                                Assert.That(receipt.Matches(bytes, published.Validation.FinePublication, fixture.Profile.Canonical.Serialized), Is.True);
                                Assert.That(Execution().OccupiedFloors.Count, Is.EqualTo(2));
                                verifiedPrivatePause = true;
                            }
                        } while (!ready);
                        workGrants += grants;
                        longestCutGrants = Math.Max(longestCutGrants, grants);

                        allocated = ThreadAllocated();
                        elapsed.Restart();
                        if (verifiedPrivatePause && !recoveredReceiptPublication)
                            live = RecoverInterruptedReceipt(work, published);
                        else
                        {
                            live = work.Publish();
                            commitMs += elapsed.Elapsed.TotalMilliseconds;
                            commitAllocated += ThreadAllocated() - allocated;
                        }
                        editorHeapHigh = Math.Max(editorHeapHigh, UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong());
                        Assert.That(live.IsSuccess, Is.True, live.Reason);
                        Assert.That(++cuts, Is.LessThan(1300));
                        time.AdoptFineForeground(live);
                        var currentOwners = Execution().OccupiedFloors;
                        if (overlapSeen && currentOwners.TryGetValue(floor, out var queued) && queued.Sequence == incoming)
                        {
                            waited |= queued.WaitingForDestination;
                            if (queued.WaitingForDestination && !waitingReopened)
                            {
                                ReopenCut("waiting for vacancy");
                                var confirmedWait = Execution().OccupiedFloors[floor];
                                Assert.That(confirmedWait.WaitingForDestination, Is.True);
                                Assert.That(ProductionDungeonController.FineActivityKey(confirmedWait), Is.EqualTo("ui.living.waiting"));
                                waitingReopened = true;
                            }
                            if (queued.TransferDue.IsInitialized && !queued.WaitingForDestination && !crossingReopened)
                            {
                                ReopenCut("released during crossing");
                                var confirmedCrossing = Execution().OccupiedFloors[floor];
                                Assert.That(confirmedCrossing.TransferDue, Is.EqualTo(queued.TransferDue));
                                Assert.That(ProductionDungeonController.FineActivityKey(confirmedCrossing),
                                    Is.EqualTo("ui.living.pending.FloorTransferReleased"));
                                Assert.That(Execution().OccupiedFloors.ContainsKey(second), Is.False);
                                crossingReopened = true;
                            }
                        }
                        if (!live.Validation.TrapApparatus.IsReady(secondTrap)) crossedTrap = true;
                        if (overlapSeen && currentOwners.TryGetValue(second, out var occupant) && occupant.Sequence == incoming)
                        {
                            secondLanded = true;
                            destinationRecovered |= live.Validation.TrapApparatus.IsReady(secondTrap);
                        }
                    }
                    if (idleProbe == 5 && overlapSeen && bounds == 1 && Execution().OccupiedFloors.Count == 2)
                    {
                        QualifyOccupiedRoot();
                        return;
                    }
                }
                Assert.That(overlapSeen, Is.True, "No two-floor overlap was reached in the authored workload.");
                Assert.That(bounds, Is.EqualTo(1));
                Assert.That(waited && waitingReopened, Is.True, "The incoming party must wait while the incumbent holds Floor 2.");
                Assert.That(crossingReopened, Is.True, "A release must leave a distinct in-flight transfer with source occupation.");
                Assert.That(secondLanded, Is.True, "The incoming party never landed.");
                Assert.That(crossedTrap && destinationRecovered, Is.True, "The spent destination trap must be restored before the incoming landing.");
                Assert.That(Execution().TerminalCount, Is.EqualTo(terminalsAtOverlap + 2));
                Assert.That(Execution().OccupiedFloors, Is.Empty);
                var finished = OpenHeld(path, files, Context(floors), fixture.Profile);
                Assert.That(finished.IsSuccess, Is.True, finished.Reason);
                CollectionAssert.AreEqual(live.Session.GetCurrentBytes(), finished.Session.GetCurrentBytes());
                if (idleProbe != 0)
                {
                    var player = DetachedCanonicalWriteAuthority.OpenFineCompletedReplay(finished.Session, replayRun);
                    Assert.That(player, Is.Not.Null);
                    Assert.That(player.Version, Is.EqualTo(idleProbe >= 3 ? 2 : 1));
                    var frames = new List<FineOuterTime>();
                    var presentation = new List<string>();
                    FineDetachedForeground.NativeReplayFrame terminal = null;
                    for (int i = 0; i < 5000 && !player.Complete; i++)
                    {
                        var frame = player.Continue(32);
                        if (frame == null) continue;
                        frames.Add(frame.At);
                        if (frame.At.Equals(new FineOuterTime(idleStart + 1, 0)) ||
                            frame.At.Equals(new FineOuterTime(idleStart + 2, 0)))
                            CollectionAssert.AreEqual(startBodies, BodyPositions(frame.Occupied));
                        if (frame.Terminal) terminal = frame;
                        presentation.Add($"{frame.At.Milliseconds}:{frame.At.SubMillisecond}/{frame.FloorId}/" +
                            (frame.Terminal ? $"{frame.Outcome}/{frame.ExtractedLoot}" :
                                string.Join(";", BodyPositions(frame.Occupied)) + "/" +
                                string.Join(";", frame.Occupied.CorpseCells.Select(cell => $"{cell.X},{cell.Y}")) +
                                $"/{frame.Occupied.CarriedLoot}/{frame.Occupied.TransferDue}/{frame.Occupied.ProtectedRetreat}"));
                    }
                    Assert.That(terminal, Is.Not.Null);
                    Assert.That(frames.Contains(new FineOuterTime(idleStart + 1, 0)), Is.EqualTo(idleProbe == 2));
                    Assert.That(frames.Contains(new FineOuterTime(idleStart + 2, 0)), Is.EqualTo(idleProbe < 3));
                    Assert.That(frames.First(), Is.EqualTo(new FineOuterTime(idleStart, 0)));
                    string trace = SpatialContractSha256.Compute(Encoding.UTF8.GetBytes(string.Join("\n", presentation)));
                    TestContext.WriteLine($"idle replay partition={idleProbe}, confirmed idle start={idleStart}, trace={trace}, " +
                        $"extra idle step={frames.Contains(new FineOuterTime(idleStart + 1, 0))}, " +
                        $"frames={frames.Count}, terminal={terminal.Outcome}/{terminal.ExtractedLoot} at {terminal.At.Milliseconds}.{terminal.At.SubMillisecond:D3}");
                }

                string[] BodyPositions(FineDetachedForeground.FloorObservation view) =>
                    view.Actors.Select(actor => $"{actor.Body.Id}:{actor.Body.Anchor.X},{actor.Body.Anchor.Y}/" +
                        $"{actor.Body.Health}/{actor.Body.Orientation}/{actor.Held}/" + (actor.Transit is FineMotion.ObservedTransit move
                            ? $"{move.Destination.X},{move.Destination.Y}/{move.DestinationOrientation}/" +
                                $"{move.StartedAt.Milliseconds}.{move.StartedAt.SubMillisecond:D3}/" +
                                $"{move.DueAt.Milliseconds}.{move.DueAt.SubMillisecond:D3}"
                            : "none")).ToArray();

                // Native retention (fine.root.occupied.v2): retire the transcript at a confirmed
                // boundary while two expeditions occupy both floors, then run the old-root and
                // new-root saves side by side through identical wall time.
                void QualifyOccupiedRoot()
                {
                    var limits = fixture.Profile.Canonical.Serialized;
                    var head = live;
                    var headBytes = head.Session.GetCurrentBytes();
                    var headReference = head.Validation.FinePublication.Reference;
                    Assert.That(headReference.ClosedThrough, Is.EqualTo(headReference.AcceptedThrough));
                    Assert.That(Execution().OccupiedFloors.Count, Is.EqualTo(2));
                    var transition = new FineNativeBootstrap.OccupiedRootTransition(headBytes, liveContext);
                    int grants = 1;
                    while (!transition.Continue(16)) Assert.That(++grants, Is.LessThan(50000));
                    Assert.That(transition.Proves(headBytes), Is.True);

                    // Validation lag: a later observation and its cuts commit before publication.
                    wall.Seconds++;
                    live = DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(path, files, live.Session, liveContext,
                        fixture.Profile, time.CaptureForegroundObservation(live.Session));
                    Assert.That(live.IsSuccess, Is.True, live.Reason);
                    time.AdoptFineForeground(live);
                    live = Drain(live, liveContext, time);
                    var later = live;
                    var laterBytes = later.Session.GetCurrentBytes();
                    var laterReference = later.Validation.FinePublication.Reference;
                    Assert.That(laterReference.Inputs.Count, Is.EqualTo(headReference.Inputs.Count + 1));
                    Assert.That(transition.Proves(laterBytes), Is.False);
                    Assert.That(DetachedCanonicalWriteAuthority.TransitionOccupiedFineRoot(path, files, later.Session, liveContext,
                        fixture.Profile, transition).Reason, Is.EqualTo(TransactionalDungeonDraft.StaleReason),
                        "A root proven against an earlier head is never retargeted.");
                    Assert.That(DetachedCanonicalWriteAuthority.TransitionOccupiedFineRoot(path, files, head.Session, liveContext,
                        fixture.Profile, transition).Reason, Is.EqualTo(TransactionalDungeonDraft.StaleReason));
                    CollectionAssert.AreEqual(laterBytes, files.ReadAllBytes(path));
                    Assert.That(transition.Extend(laterBytes), Is.True);
                    Assert.That(transition.Extensions, Is.EqualTo(1));
                    while (!transition.Continue(16)) Assert.That(++grants, Is.LessThan(50000));
                    Assert.That(transition.Proves(laterBytes), Is.True);
                    var candidate = transition.Candidate;

                    // The independent causal validator of the committed predecessor.
                    var causal = new FineNativeBootstrap.ColdValidation(laterBytes, liveContext);
                    while (!causal.Continue(64)) { }
                    Assert.That(causal.IsExactHead, Is.True);
                    var records = transition.Records;
                    Assert.That(records, Is.Not.Null);
                    Assert.That(causal.ProvesOccupiedTransition(Restored(candidate, records)), Is.True);
                    // Before publication nothing is on disk: a disk-resolved validation of the candidate refuses.
                    Assert.That(Refused(candidate, null), Is.True, "The candidate's records are not on disk yet.");
                    Assert.That(causal.ProvesOccupiedTransition(Restored(Manifest(candidate, payload =>
                        ReplaceAscii(payload, SpatialContractSha256.Compute(laterReference.Encode(limits)), new string('f', 64))), records)),
                        Is.False, "A self-consistent root bound to another transcript is refused.");
                    Assert.That(Refused(Forge(candidate, liveContext, text => text.Replace(FineNativeBootstrap.OccupiedRootKind,
                        "fine.root.occupied.v3")), records), Is.True, "Unknown root kinds fail closed.");
                    Assert.That(Refused(Forge(candidate, liveContext, text => text.Replace(FineNativeBootstrap.OccupiedRootKind,
                        "fine.root.occupied.v1")), records), Is.True, "The retired v1 root is refused, never migrated.");
                    Assert.That(Refused(Manifest(candidate, payload => ReplayableFrom(payload, +1)), records), Is.True);
                    Assert.That(Refused(ManifestFrame(candidate, bytes => bytes.Concat(new byte[] { 0 }).ToArray()), records), Is.True, "Trailing bytes");
                    Assert.That(Refused(ManifestFrame(candidate, bytes => bytes.Take(bytes.Length - 1).ToArray()), records), Is.True, "Truncation");
                    // Fixed offsets in the fixed-length manifest, with a mutation that keeps a byte's class: a hex
                    // digit becomes another hex digit (0 or 1), any other byte is XORed with 0x5a. The owner and draft
                    // ids are random per run, so the digit at an offset varies; this mutation makes the outcome depend
                    // only on the field at the offset. Each probe is refused by the cold open, or, where the field is
                    // carried provenance (see the field-by-field case below), by the verification before publication.
                    var manifestFrame = ManifestFrame(candidate, null);
                    var envelopeLength = manifestFrame.Length;
                    static byte SameClass(byte value) => value >= (byte)'0' && value <= (byte)'9' || value >= (byte)'a' && value <= (byte)'f'
                        ? (byte)(value == (byte)'0' ? '1' : '0') : (byte)(value ^ 0x5a);
                    foreach (int offset in new[] { 8, envelopeLength / 3, envelopeLength / 2, envelopeLength * 2 / 3, envelopeLength - 2 })
                    {
                        var flipped = ManifestFrame(candidate, bytes => { var copy = (byte[])bytes.Clone(); copy[offset] = SameClass(copy[offset]); return copy; });
                        bool cold = Refused(flipped, records);
                        TestContext.WriteLine($"manifest byte {offset} of {envelopeLength}: " + (cold ? "refused by the cold open" : "refused before publication"));
                        if (!cold)
                            Assert.That(causal.ProvesOccupiedTransition(Restored(flipped, records)), Is.False, $"Manifest byte {offset} of {envelopeLength}");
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
                    var publicationOnly = new List<string>();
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
                            publicationOnly.Add(field.Name);
                            Assert.That(causal.ProvesOccupiedTransition(Restored(forged, records)), Is.False, $"Manifest field {field.Name} ({how})");
                        }
                        TestContext.WriteLine($"manifest field {field.Name} ({how}): " + (cold ? "refused by the cold open" : "refused before publication only"));
                    }
                    TestContext.WriteLine("manifest fields refused before publication only: " + string.Join(", ", publicationOnly));
                    // Pinned from campaigns 676d88b6 and a83952b9: carried provenance the cold open cannot check
                    // (see ARTIFACTS.md). This root is unseeded, so its profile is the opening document's.
                    CollectionAssert.AreEqual(new[] { "PriorRoot", "PriorTranscript", "OpportunityPredecessor", "ScheduleProfile" }, publicationOnly);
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
                        var closure = FineRecordClosure.Compute(transition.RecordRoots, records, manifestStore).Records;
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
                                TestContext.WriteLine($"record {field.Name} digit {at} of {payload.Length}: " + (cold ? "refused by the cold open" : "refused before publication only"));
                                if (!cold)
                                    Assert.That(causal.ProvesOccupiedTransition(Restored(forged, forgedRecords)), Is.False, $"Record {field.Name}, digit {at}");
                            }
                        }
                    }

                    // The old-root branch: an exact copy of the committed predecessor and its receipt.
                    string oldDirectory = Path.GetDirectoryName(path) + "-old-root";
                    Directory.CreateDirectory(oldDirectory);
                    foreach (string file in Directory.GetFiles(Path.GetDirectoryName(path)))
                        File.Copy(file, Path.Combine(oldDirectory, Path.GetFileName(file)));
                    string oldPath = Path.Combine(oldDirectory, Path.GetFileName(path));
                    var oldPreflight = SpatialMigrationFileSystemSelector.Evaluate(oldPath);
                    Assert.That(oldPreflight.IsSupported, Is.True, oldPreflight.Reason);
                    var oldFiles = new ObservedFileSystem(oldPreflight.FileSystem);
                    var oldTime = new TimeService(new SimpleLogger(false), inputs.Bootstrap.tickSeconds,
                        inputs.Bootstrap.timeRules.detectClockSkewSeconds, wall, () => wall.Seconds - 100d + wall.Fraction / 10000000d);
                    var oldContext = Context(floors, oldTime);
                    var old = OpenHeld(oldPath, oldFiles, oldContext, fixture.Profile);
                    Assert.That(old.IsSuccess, Is.True, old.Reason);
                    CollectionAssert.AreEqual(laterBytes, old.Session.GetCurrentBytes());
                    oldTime.AdoptFineForeground(old);

                    // An interrupted receipt promotion recovers exactly the committed root.
                    string receiptPath = path + ".fine-input.receipt";
                    byte[] priorReceipt = files.ReadAllBytes(receiptPath);
                    files.BeforeReplace = destination =>
                    {
                        if (string.Equals(destination, receiptPath, StringComparison.OrdinalIgnoreCase))
                            throw new IOException("Qualification interrupted the occupied-root receipt promotion.");
                    };
                    try
                    {
                        var interrupted = DetachedCanonicalWriteAuthority.TransitionOccupiedFineRoot(path, files, later.Session,
                            liveContext, fixture.Profile, transition);
                        Assert.That(interrupted.IsSuccess, Is.False);
                        Assert.That(interrupted.Reason, Is.EqualTo(DetachedCanonicalWriteAuthority.RecoveryRequiredReason));
                    }
                    finally { files.BeforeReplace = null; }
                    CollectionAssert.AreEqual(priorReceipt, files.ReadAllBytes(receiptPath));
                    CollectionAssert.AreEqual(candidate, files.ReadAllBytes(path));
                    liveContext = Context(floors, time);
                    var reopened = new DetachedCanonicalWriteAuthority.FineColdOpen(path, files, liveContext, fixture.Profile, Held(path, files));
                    grants = 1;
                    while (!reopened.Continue(11)) Assert.That(++grants, Is.LessThan(50000));
                    Assert.That(reopened.Result.IsSuccess, Is.True, reopened.Result.Reason);
                    live = reopened.Result;
                    time.AdoptFineForeground(live);
                    CollectionAssert.AreEqual(candidate, live.Session.GetCurrentBytes());
                    var receipt = FineAcceptedInputReceipt.Read(files.ReadAllBytes(receiptPath));
                    Assert.That(receipt.RootTransition.PriorRoot, Is.EqualTo(laterReference.RootIdentity));
                    Assert.That(receipt.RootTransition.PriorTranscript, Is.EqualTo(SpatialContractSha256.Compute(laterReference.Encode(limits))),
                        "The retired transcript is bound as committed, never recomputed.");
                    var rooted = live.Validation.FinePublication;
                    Assert.That(rooted.Reference.Inputs, Is.Empty, "No later input is transplanted into the root.");
                    Assert.That(rooted.Reference.SegmentRoot.Sequence, Is.EqualTo(rooted.Sequence));
                    Assert.That(transition.Extend(candidate), Is.False, "A head of another root is not an extension.");
                    Assert.That(DetachedCanonicalWriteAuthority.TransitionOccupiedFineRoot(path, files, later.Session, liveContext,
                        fixture.Profile, transition).IsSuccess, Is.False, "The consumed predecessor cannot publish twice.");
                    CollectionAssert.AreEqual(candidate, files.ReadAllBytes(path));
                    Equivalent(old, live, 1);
                    Assert.That(DetachedCanonicalWriteAuthority.OpenFineCompletedReplay(live.Session, incumbent), Is.Null,
                        "Transitional limitation: runs admitted before the root keep reports, not playback.");
                    Assert.That(live.Session.NativeFineContinuation.CanReplay(incumbent), Is.False);
                    Assert.That(live.Session.NativeFineContinuation.ReplayRetired(incumbent), Is.True,
                        "The player is told playback was condensed, not that evidence is missing.");
                    Assert.That(old.Session.NativeFineContinuation.ReplayRetired(incumbent), Is.False, "No root, nothing retired.");

                    // Continuation: identical wall time gives identical gameplay on both branches.
                    int roots = 1, terminals = Execution().TerminalCount;
                    for (int step = 0; step < 200 && (Execution().OccupiedFloors.Count > 0 || roots < 2); step++)
                    {
                        wall.Seconds++;
                        old = Drain(Observe(old, oldPath, oldFiles, oldContext, oldTime), oldContext, oldTime, oldPath, oldFiles);
                        live = Drain(Observe(live, path, files, liveContext, time), liveContext, time);
                        Equivalent(old, live, roots);
                        if (step == 3)
                        {
                            var repeated = new FineNativeBootstrap.OccupiedRootTransition(live.Session.GetCurrentBytes(), liveContext);
                            while (!repeated.Continue(16)) Assert.That(++grants, Is.LessThan(100000));
                            Assert.That(causal.ProvesOccupiedTransition(Restored(repeated.Candidate, repeated.Records)), Is.False,
                                "A root of another head does not prove this transition.");
                            var second = DetachedCanonicalWriteAuthority.TransitionOccupiedFineRoot(path, files, live.Session,
                                liveContext, fixture.Profile, repeated);
                            Assert.That(second.IsSuccess, Is.True, second.Reason);
                            live = second;
                            time.AdoptFineForeground(live);
                            roots++;
                            var cold = OpenHeld(path, files, Context(floors, time), fixture.Profile);
                            Assert.That(cold.IsSuccess, Is.True, cold.Reason);
                            CollectionAssert.AreEqual(live.Session.GetCurrentBytes(), cold.Session.GetCurrentBytes());
                            Equivalent(old, live, roots);
                        }
                    }
                    Assert.That(roots, Is.EqualTo(2));
                    Assert.That(Execution().OccupiedFloors, Is.Empty, "Both expeditions must finish.");
                    Assert.That(Execution().TerminalCount, Is.EqualTo(terminals + 2));
                    var finalNew = OpenHeld(path, files, Context(floors), fixture.Profile);
                    var finalOld = OpenHeld(oldPath, oldFiles, Context(floors), fixture.Profile);
                    Assert.That(finalNew.IsSuccess && finalOld.IsSuccess, Is.True);
                    CollectionAssert.AreEqual(live.Session.GetCurrentBytes(), finalNew.Session.GetCurrentBytes());
                    CollectionAssert.AreEqual(old.Session.GetCurrentBytes(), finalOld.Session.GetCurrentBytes());
                    Equivalent(finalOld, finalNew, roots);
                    Assert.That(DetachedCanonicalWriteAuthority.OpenFineCompletedReplay(finalOld.Session, incoming), Is.Not.Null);
                    Assert.That(DetachedCanonicalWriteAuthority.OpenFineCompletedReplay(finalNew.Session, incoming), Is.Null);
                    Assert.That(finalNew.Session.NativeFineContinuation.ReplayRetired(incoming), Is.True);
                    Assert.That(finalOld.Session.NativeFineContinuation.ReplayRetired(incoming), Is.False);
                    TestContext.WriteLine($"occupied root: runs={incumbent},{incoming}, manifest={envelopeLength} bytes, " +
                        $"root save={candidate.Length} bytes vs predecessor={laterBytes.Length} bytes, " +
                        $"final old={old.Session.GetCurrentBytes().Length} bytes/{old.Validation.FinePublication.Reference.Inputs.Count} inputs, " +
                        $"final new={live.Session.GetCurrentBytes().Length} bytes/{live.Validation.FinePublication.Reference.Inputs.Count} inputs, " +
                        $"grants={grants}, old dir={oldDirectory}");

                    FineNativeBootstrap.ColdValidation Restored(byte[] bytes, CandidateRecordResolver candidateRecords)
                    {
                        var restored = new FineNativeBootstrap.ColdValidation(bytes, liveContext, candidateRecords);
                        while (!restored.Continue(64)) { }
                        return restored;
                    }

                    // Refused when restored from the candidate's own records (or from disk when none are given).
                    bool Refused(byte[] bytes, CandidateRecordResolver candidateRecords)
                    {
                        try
                        {
                            var restored = candidateRecords == null ? new FineNativeBootstrap.ColdValidation(bytes, liveContext) :
                                new FineNativeBootstrap.ColdValidation(bytes, liveContext, candidateRecords);
                            for (int i = 0; i < 100000; i++) if (restored.Continue(64)) return !restored.IsExactHead;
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
                        return Forge(bytes, liveContext, text => Regex.Replace(text, member, match => "\"Manifest\":\"" +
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

                NativeCanonicalSaveResult Observe(NativeCanonicalSaveResult current, string target, ObservedFileSystem store,
                    DetachedCurrentTargetValidationContext context, TimeService clock)
                {
                    var accepted = DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(target, store, current.Session, context,
                        fixture.Profile, clock.CaptureForegroundObservation(current.Session));
                    Assert.That(accepted.IsSuccess, Is.True, accepted.Reason);
                    clock.AdoptFineForeground(accepted);
                    return accepted;
                }

                NativeCanonicalSaveResult Drain(NativeCanonicalSaveResult current, DetachedCurrentTargetValidationContext context,
                    TimeService clock, string target = null, ObservedFileSystem store = null)
                {
                    for (int i = 0; current.Validation.FinePublication.Reference.ClosedThrough <
                        current.Validation.FinePublication.Reference.AcceptedThrough; i++)
                    {
                        Assert.That(i, Is.LessThan(2000));
                        current = DetachedCanonicalWriteAuthority.ProcessFineNativeCut(target ?? path, store ?? files, current.Session,
                            context, fixture.Profile);
                        Assert.That(current.IsSuccess, Is.True, current.Reason);
                        clock.AdoptFineForeground(current);
                    }
                    return current;
                }

                // Legitimate differences: publication sequence (one per root), root identity and the
                // retained transcript. Everything else, the complete canonical gameplay state, matches.
                void Equivalent(NativeCanonicalSaveResult before, NativeCanonicalSaveResult after, int roots)
                {
                    var o = before.Validation.FinePublication;
                    var n = after.Validation.FinePublication;
                    Assert.That(n.Reference.ConfirmedIdentity, Is.EqualTo(o.Reference.ConfirmedIdentity), "Complete canonical gameplay state");
                    Assert.That(n.Execution?.Identity, Is.EqualTo(o.Execution?.Identity), "Confirmed execution commitment");
                    Assert.That(n.Execution?.TerminalCount, Is.EqualTo(o.Execution?.TerminalCount));
                    Assert.That(n.Reference.AcceptedThrough, Is.EqualTo(o.Reference.AcceptedThrough));
                    Assert.That(n.Reference.ProcessedThrough, Is.EqualTo(o.Reference.ProcessedThrough));
                    Assert.That(n.Reference.ClosedThrough, Is.EqualTo(o.Reference.ClosedThrough));
                    Assert.That(n.AccountedWall, Is.EqualTo(o.AccountedWall));
                    Assert.That(JsonUtility.ToJson(after.RuntimeProjection), Is.EqualTo(JsonUtility.ToJson(before.RuntimeProjection)));
                    Assert.That(n.Sequence, Is.EqualTo(o.Sequence + roots), "Publication sequence: one per root");
                    Assert.That(n.Reference.RootIdentity, Is.Not.EqualTo(o.Reference.RootIdentity), "Root identity");
                    Assert.That(n.Reference.Inputs.Count, Is.LessThan(o.Reference.Inputs.Count), "Transcript provenance");
                }

                void AcceptIdle(int wallFraction, long through)
                {
                    Assert.That(wall.Fraction, Is.LessThan(wallFraction));
                    wall.Fraction = wallFraction;
                    live = DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(path, files, live.Session, liveContext,
                        fixture.Profile, time.CaptureForegroundObservation(live.Session));
                    Assert.That(live.IsSuccess, Is.True, live.Reason);
                    time.AdoptFineForeground(live);
                    Assert.That(live.Validation.FinePublication.Reference.AcceptedThrough, Is.EqualTo(through));
                    live = DetachedCanonicalWriteAuthority.ProcessFineNativeCut(path, files, live.Session, liveContext, fixture.Profile);
                    Assert.That(live.IsSuccess, Is.True, live.Reason);
                    time.AdoptFineForeground(live);
                    Assert.That(live.Validation.FinePublication.Reference.ProcessedThrough, Is.EqualTo(new FineOuterTime(through, 0)));
                    CollectionAssert.AreEqual(startBodies, BodyPositions(Execution().OccupiedFloors[floor]));
                }
                Assert.That(verifiedPrivatePause, Is.True, "At least one concurrent private cut must preserve the committed bytes across a work pause.");
                Assert.That(recoveredReceiptPublication, Is.True, "The concurrent native fixture must recover an interrupted receipt publication.");
                TestContext.WriteLine($"native concurrent runs={incumbent},{incoming}, cuts={cuts}, waiting={waited}, trap crossed={crossedTrap}, " +
                    $"ready at landing={destinationRecovered}, accept ms={observationMs:F2}, prepare ms={prepareMs:F2}, " +
                    $"execute and validate ms={workMs:F2}, H1 publication/readback ms={commitMs:F2}, total ms={watch.Elapsed.TotalMilliseconds:F2}");
                TestContext.WriteLine($"native work grants={workGrants}, longest cut={longestCutGrants} grants, longest grant={longestGrantMs:F2} ms");
                if (tracksAllocations && prepareAllocated + workAllocated + commitAllocated > 0)
                    TestContext.WriteLine($"calling-thread allocation bytes prepare={prepareAllocated}, execute and validate={workAllocated}, " +
                        $"H1 publication/readback={commitAllocated}");
                else TestContext.WriteLine("Calling-thread allocation counter unavailable or unresponsive.");
                TestContext.WriteLine($"Editor managed heap used start={editorHeapStart}, post-publication sample max={editorHeapHigh}");

                NativeCanonicalSaveResult RecoverInterruptedReceipt(DetachedCanonicalWriteAuthority.PendingNativeFineCut work,
                    NativeCanonicalSaveResult published)
                {
                    string current = path + ".fine-input.receipt", pending = path + ".fine-input.pending";
                    byte[] priorBytes = published.Session.GetCurrentBytes(), priorReceipt = files.ReadAllBytes(current);
                    int cutsInterrupted = 0;
                    files.BeforeReplace = destination =>
                    {
                        if (!string.Equals(destination, current, StringComparison.OrdinalIgnoreCase)) return;
                        cutsInterrupted++;
                        throw new IOException("Qualification stopped before native receipt publication.");
                    };
                    try
                    {
                        var refused = work.Publish();
                        Assert.That(refused.IsSuccess, Is.False);
                        Assert.That(refused.Reason, Is.EqualTo(DetachedCanonicalWriteAuthority.RecoveryRequiredReason));
                    }
                    finally { files.BeforeReplace = null; }

                    Assert.That(cutsInterrupted, Is.EqualTo(1));
                    CollectionAssert.AreEqual(priorReceipt, files.ReadAllBytes(current));
                    CollectionAssert.AreEqual(priorBytes, published.Session.GetCurrentBytes());
                    byte[] actual = files.ReadAllBytes(path), pendingBytes = files.ReadAllBytes(pending);
                    Assert.That(SpatialContractSha256.Compute(actual), Is.Not.EqualTo(SpatialContractSha256.Compute(priorBytes)));
                    var receipt = FineAcceptedInputReceipt.Read(pendingBytes);
                    Assert.That(receipt.Sequence, Is.EqualTo(published.Validation.FinePublication.Sequence + 1));
                    Assert.That(receipt.Candidate, Is.EqualTo(SpatialContractSha256.Compute(actual)));

                    var coldContext = Context(floors, time);
                    var cold = new DetachedCanonicalWriteAuthority.FineColdOpen(path, files, coldContext, fixture.Profile, Held(path, files));
                    var recovery = System.Diagnostics.Stopwatch.StartNew();
                    int grants = 1;
                    while (!cold.Continue(11)) Assert.That(++grants, Is.LessThan(5000));
                    var verified = cold.Result;
                    Assert.That(verified.IsSuccess, Is.True, verified.Reason);
                    CollectionAssert.AreEqual(actual, verified.Session.GetCurrentBytes());
                    CollectionAssert.AreEqual(pendingBytes, files.ReadAllBytes(current));
                    Assert.That(files.Exists(pending), Is.False);
                    Assert.That(verified.Validation.FinePublication.Reference.AcceptedThrough,
                        Is.EqualTo(published.Validation.FinePublication.Reference.AcceptedThrough));
                    CollectionAssert.AreEquivalent(published.Validation.FinePublication.Execution.OccupiedFloors.Values.Select(v => v.Sequence),
                        verified.Validation.FinePublication.Execution.OccupiedFloors.Values.Select(v => v.Sequence));
                    var repeated = OpenHeld(path, files, coldContext, fixture.Profile);
                    Assert.That(repeated.IsSuccess, Is.True, repeated.Reason);
                    CollectionAssert.AreEqual(actual, repeated.Session.GetCurrentBytes());
                    CollectionAssert.AreEqual(pendingBytes, files.ReadAllBytes(current));
                    liveContext = coldContext;
                    recoveredReceiptPublication = true;
                    TestContext.WriteLine($"native concurrent interrupted publication: sequence {receipt.Sequence}, {grants} recovery grants, " +
                        $"{recovery.Elapsed.TotalMilliseconds:F2} ms including repeated reopen");
                    return repeated;
                }

                long ThreadAllocated()
                {
                    if (!tracksAllocations) return 0;
                    try { return GC.GetAllocatedBytesForCurrentThread(); }
                    catch (PlatformNotSupportedException) { tracksAllocations = false; return 0; }
                    catch (NotImplementedException) { tracksAllocations = false; return 0; }
                }

                void ReopenCut(string name)
                {
                    string identity = Execution().Identity;
                    byte[] previous = live.Session.GetCurrentBytes();
                    var coldContext = Context(floors, time);
                    var elapsed = System.Diagnostics.Stopwatch.StartNew();
                    var reopen = new DetachedCanonicalWriteAuthority.FineColdOpen(path, files, coldContext, fixture.Profile, Held(path, files));
                    int grants = 1;
                    while (!reopen.Continue(11)) Assert.That(++grants, Is.LessThan(5000));
                    Assert.That(reopen.Result.IsSuccess, Is.True, reopen.Result.Reason);
                    CollectionAssert.AreEqual(previous, reopen.Result.Session.GetCurrentBytes());
                    Assert.That(reopen.Result.Validation.FinePublication.Execution.Identity, Is.EqualTo(identity));
                    liveContext = coldContext;
                    live = reopen.Result;
                    time.AdoptFineForeground(live);
                    TestContext.WriteLine($"native reopen {name}: {elapsed.Elapsed.TotalMilliseconds:F2} ms, {grants} grants");
                }

                void Admit()
                {
                    live = DetachedCanonicalWriteAuthority.AdmitFineNativeManual(path, files, live.Session, liveContext, fixture.Profile);
                    Assert.That(live.IsSuccess, Is.True, live.Reason);
                    time.AdoptFineForeground(live);
                }
                FineRoomPurchase Buy(string category, string option, int x, int y) => new FineRoomPurchase {
                    CategoryId = category, OptionId = option, Location = new FineDraftLocation { RoomInstanceId = newRoom, Segment = -1, X = x, Y = y }
                };
            }

            StructuralRouteRenovation SecondLink(string source, string destination, string from, string to, params TileCoordinate[] passage) =>
                new StructuralRouteRenovation {
                    Kind = StructuralRouteRenovationKind.Connect, FloorInstanceId = second,
                    SourceNodeId = source, DestinationNodeId = destination,
                    Connections = new[] { new AuthoredRouteGeometry { SourcePointId = from, DestinationPointId = to, Passage = passage } }
                };

            NativeCanonicalSaveResult Purchase(DetachedCanonicalSaveSession session, bool online) =>
                DetachedCanonicalWriteAuthority.ConstructFineFloorShell(path, files, session, context, fixture.Profile,
                    new GateEvaluationInput(RestrictedActionType.Purchase, online, false));
            DetachedCurrentTargetValidationContext Context(FineFloorConstructionRules floorRules, TimeService time = null)
            {
                var target = new DetachedCurrentTargetValidationContext(inputs.Compatibility, fixture.Production,
                    LegacyGameplayConfigurationContract.SerializeCanonical(inputs.Configuration), fixture.Profile.Canonical,
                    inputs.Occupancy, monsterRecovery: inputs.Monsters);
                target.BindRecoveryInputs(inputs);
                target.BindFineNative(manifest, time, contentPricing: acquisition, removalPolicy: fixture.RemovalPolicy, floors: floorRules, rootLimits: FineRootTestLimits.Production);
                return target;
            }
            StructuralRouteRenovation Move(string id, int x, int y) => new StructuralRouteRenovation {
                Kind = StructuralRouteRenovationKind.MoveStructure, FloorInstanceId = floor,
                TargetId = floor + "." + id, Anchor = new TileCoordinate(x, y)
            };
            StructuralRouteRenovation Link(string source, string destination, string from, string to, params TileCoordinate[] passage) =>
                new StructuralRouteRenovation {
                    Kind = StructuralRouteRenovationKind.Connect, FloorInstanceId = floor,
                    SourceNodeId = floor + ".node." + source, DestinationNodeId = floor + ".node." + destination,
                    Connections = new[] { new AuthoredRouteGeometry { SourcePointId = from, DestinationPointId = to, Passage = passage } }
                };
        }

        [TestCase(false, TestName = "H1FineNativeProcessedCutColdReopensAndCreditsPassiveTickOnce")]
        [TestCase(true, TestName = "H1FineEmptyRootColdTransitionPreservesOwedTickAndPrefix")]
        public void H1FineNativeProcessedCutColdReopensAndCreditsPassiveTickOnce(bool transitionRoot)
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("gd66.test.windows_only");
            string directory = Path.Combine(Application.persistentDataPath, "fine-native-cuts-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.GetFullPath(Path.Combine(directory, "save.json"));
            var preflight = SpatialMigrationFileSystemSelector.Evaluate(path);
            Assert.That(preflight.IsSupported, Is.True, preflight.Reason);
            var files = new ObservedFileSystem(preflight.FileSystem);
            var fixture = Fixture.Create("\"lastSavedUtcUnix\":100", productionTrapRules: true);
            var inputs = WithActiveMana(fixture, traps: true, monsterology: true, revival: RevivalConfiguration(false));
            byte[] manifest = File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
            var wall = new Clock();
            var created = CreateHeld(path, files, new SaveData(), fixture.Production,
                fixture.Profile, fixture.Acquisition, inputs, wall.UtcNow(), manifest);
            Assert.That(created.IsSuccess, Is.True, created.Reason);
            long initialTicks = created.RuntimeProjection.totalTicks;
            double initialMana = created.RuntimeProjection.structureRuntime.ManaReserve;
            var (before, firstClock, firstContext) = ColdOpen();
            wall.Fraction = 10001;
            var firstObservation = firstClock.CaptureForegroundObservation(before.Session);
            var accepted = Accept(before, firstObservation, firstContext);
            Assert.That(accepted.Validation.FinePublication.Reference.AcceptedThrough, Is.EqualTo(1));
            Assert.That(accepted.Validation.FinePublication.Reference.Inputs.Single().Kind, Is.EqualTo(FineForegroundReference.InputKind.Observe));
            Assert.That(accepted.Validation.FinePublication.Execution, Is.Null, "The empty native dungeon cannot seed an opportunity.");
            Assert.That(accepted.Validation.FinePublication.Reference.ClosedThrough, Is.Zero);
            Assert.That(accepted.RuntimeProjection.totalTicks, Is.EqualTo(initialTicks));
            byte[] atAcceptance = files.ReadAllBytes(path);
            string receiptPath = path + ".fine-input.receipt";
            byte[] exactReceipt = files.ReadAllBytes(receiptPath);
            var interrupted = DetachedCanonicalWriteAuthority.PrepareFineNativeCut(path, files, accepted.Session, firstContext, fixture.Profile);
            Assert.That(interrupted, Is.Not.Null);
            Assert.That(interrupted.Continue(1), Is.False);
            Assert.That(interrupted.Publish().IsSuccess, Is.False);
            CollectionAssert.AreEqual(atAcceptance, files.ReadAllBytes(path));

            var stale = DetachedCanonicalWriteAuthority.PrepareFineNativeCut(path, files, accepted.Session, firstContext, fixture.Profile);
            var winner = DetachedCanonicalWriteAuthority.PrepareFineNativeCut(path, files, accepted.Session, firstContext, fixture.Profile);
            Assert.That(stale, Is.Not.Null);
            Assert.That(winner, Is.Not.Null);
            while (!stale.Continue(1)) { }
            while (!winner.Continue(2)) { }
            byte[] contradictory = (byte[])exactReceipt.Clone();
            contradictory[contradictory.Length - 1] ^= 1;
            // External corruption in this isolated Windows fixture, outside the H1 writer.
            File.WriteAllBytes(receiptPath, contradictory);
            Assert.That(stale.Publish().IsSuccess, Is.False, "Identical predecessor bytes with different receipt evidence cannot publish.");
            CollectionAssert.AreEqual(atAcceptance, files.ReadAllBytes(path));
            CollectionAssert.AreEqual(contradictory, files.ReadAllBytes(receiptPath));
            File.WriteAllBytes(receiptPath, exactReceipt);

            var displaced = DetachedCanonicalWriteAuthority.PrepareFineNativeCut(path, files, accepted.Session, firstContext, fixture.Profile);
            Assert.That(displaced, Is.Not.Null);
            while (!displaced.Continue(1)) { }
            var closed = winner.Publish();
            Assert.That(closed.IsSuccess, Is.True, closed.Reason);
            Assert.That(displaced.Publish().IsSuccess, Is.False, "A competing publication consumes the exact predecessor.");
            CollectionAssert.AreEqual(closed.Session.GetCurrentBytes(), files.ReadAllBytes(path));
            Assert.That(closed.Validation.FinePublication.Sequence, Is.EqualTo(3));
            Assert.That(closed.Validation.FinePublication.Reference.ProcessedThrough, Is.EqualTo(new FineOuterTime(1, 0)));

            var (restored, secondClock, secondContext) = ColdOpen();
            CollectionAssert.AreEqual(closed.Session.GetCurrentBytes(), restored.Session.GetCurrentBytes());
            int tick = checked(inputs.Bootstrap.tickSeconds * 1000);
            wall.Seconds = 100 + tick / 1000;
            wall.Fraction = 20001;
            var secondObservation = secondClock.CaptureForegroundObservation(restored.Session);
            var next = Accept(restored, secondObservation, secondContext);
            Assert.That(next.Validation.FinePublication.Reference.AcceptedThrough, Is.EqualTo(tick + 2));
            Assert.That(next.Validation.FinePublication.Reference.Inputs.Count, Is.EqualTo(2));
            Assert.That(next.RuntimeProjection.totalTicks, Is.EqualTo(initialTicks));
            if (transitionRoot)
            {
                var predecessor = next;
                var prior = next.Validation.FinePublication;
                var draft = DetachedCanonicalWriteAuthority.OpenFineStarterDraft(path, files, next.Session, secondContext, fixture.Profile);
                var acknowledged = DungeonDraftFormat.Encode(new DungeonDraftJournal {
                    FormatVersion = FineSuccessorRegistry.DraftJournal, DraftId = Guid.NewGuid().ToString("N"),
                    BaselineFingerprint = FineNativeBootstrap.LayoutIdentity(next.Session.GetCurrentBytes(), secondContext),
                    RuleIdentity = secondContext.FineRecoveryDigest, Commands = Array.Empty<DungeonDraftCommand>()
                });
                Assert.That(draft.Write(null, acknowledged), Is.True);
                Assert.That(DetachedCanonicalWriteAuthority.TransitionEmptyFineRoot(path, files, next.Session,
                    secondContext, fixture.Profile).Reason, Is.EqualTo(TransactionalDungeonDraft.PendingReason));
                CollectionAssert.AreEqual(acknowledged, draft.Read());
                Assert.That(draft.Delete(acknowledged), Is.True);

                next = DetachedCanonicalWriteAuthority.TransitionEmptyFineRoot(path, files, next.Session, secondContext, fixture.Profile);
                Assert.That(next.IsSuccess, Is.True, next.Reason);
                var rebased = next.Validation.FinePublication;
                Assert.That(rebased.Sequence, Is.EqualTo(prior.Sequence + 1));
                Assert.That(rebased.Reference.RootIdentity, Is.Not.EqualTo(prior.Reference.RootIdentity));
                Assert.That(rebased.Reference.Inputs, Is.Empty);
                Assert.That(rebased.Reference.ProcessedThrough, Is.EqualTo(prior.Reference.ProcessedThrough));
                Assert.That(rebased.Reference.AcceptedThrough, Is.EqualTo(prior.Reference.AcceptedThrough));
                Assert.That(rebased.Reference.ConfirmedIdentity, Is.EqualTo(prior.Reference.ConfirmedIdentity));
                Assert.That(rebased.AccountedWall, Is.EqualTo(prior.AccountedWall));
                Assert.That(next.RuntimeProjection.totalTicks, Is.EqualTo(initialTicks));
                Assert.That(DetachedCanonicalWriteAuthority.TransitionEmptyFineRoot(path, files,
                    predecessor.Session, secondContext, fixture.Profile).IsSuccess, Is.False);
                var (coldTransition, _, coldContext) = ColdOpen();
                CollectionAssert.AreEqual(next.Session.GetCurrentBytes(), coldTransition.Session.GetCurrentBytes());
                next = coldTransition;
                secondContext = coldContext;
            }
            var atTick = Process(next, secondContext);
            Assert.That(atTick.Validation.FinePublication.Reference.ProcessedThrough, Is.EqualTo(new FineOuterTime(tick, 0)));
            Assert.That(atTick.RuntimeProjection.totalTicks, Is.EqualTo(initialTicks + 1));
            Assert.That(atTick.RuntimeProjection.structureRuntime.ManaReserve, Is.GreaterThan(initialMana));

            var (owed, _, thirdContext) = ColdOpen();
            Assert.That(owed.Validation.FinePublication.Reference.ClosedThrough, Is.EqualTo(tick));
            Assert.That(owed.Validation.FinePublication.Reference.AcceptedThrough, Is.EqualTo(tick + 2));
            var drained = Process(owed, thirdContext);
            Assert.That(drained.Validation.FinePublication.Reference.ClosedThrough, Is.EqualTo(tick + 2));
            Assert.That(drained.RuntimeProjection.totalTicks, Is.EqualTo(atTick.RuntimeProjection.totalTicks));
            Assert.That(drained.RuntimeProjection.structureRuntime.ManaReserve, Is.EqualTo(atTick.RuntimeProjection.structureRuntime.ManaReserve));
            byte[] saved = files.ReadAllBytes(path);
            var restoredAgain = ColdOpen().Opened;
            CollectionAssert.AreEqual(saved, restoredAgain.Session.GetCurrentBytes());
            Assert.That(DetachedCanonicalWriteAuthority.ProcessFineNativeCut(path, files, next.Session,
                secondContext, fixture.Profile).IsSuccess, Is.False, "Stale closed-cut publication");
            Assert.That(DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(path, files, before.Session,
                firstContext, fixture.Profile, firstObservation).IsSuccess, Is.False, "Already consumed observation");
            CollectionAssert.AreEqual(saved, files.ReadAllBytes(path));
            TestContext.WriteLine($"native cuts through sequence {drained.Validation.FinePublication.Sequence}; " +
                $"native bytes={saved.Length}, transcript bytes={drained.Validation.FinePublication.Reference.Encode(fixture.Profile.Canonical.Serialized).Length}, path={path}");
            int initialTranscriptBytes = drained.Validation.FinePublication.Reference.Encode(fixture.Profile.Canonical.Serialized).Length;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            NativeCanonicalSaveResult sustained = drained;
            for (int i = 0; i < 12; i++)
            {
                var (opened, clock, context) = ColdOpen();
                long previous = opened.Validation.FinePublication.Reference.AcceptedThrough;
                wall.Fraction += 10000;
                var observation = clock.CaptureForegroundObservation(opened.Session);
                sustained = Process(Accept(opened, observation, context), context);
                Assert.That(sustained.Validation.FinePublication.Reference.ClosedThrough, Is.EqualTo(previous + 1));
                Assert.That(sustained.RuntimeProjection.totalTicks, Is.EqualTo(initialTicks + 1));
                Assert.That(sustained.RuntimeProjection.structureRuntime.ManaReserve, Is.EqualTo(atTick.RuntimeProjection.structureRuntime.ManaReserve));
            }
            var retained = sustained.Validation.FinePublication.Reference;
            int finalTranscriptBytes = retained.Encode(fixture.Profile.Canonical.Serialized).Length;
            Assert.That(retained.Inputs.Count, Is.EqualTo(transitionRoot ? 12 : 14));
            Assert.That(finalTranscriptBytes, Is.GreaterThan(initialTranscriptBytes));
            TestContext.WriteLine($"native repeated cold publication through sequence {sustained.Validation.FinePublication.Sequence}; " +
                $"native bytes={files.ReadAllBytes(path).Length}, transcript bytes={initialTranscriptBytes}->{finalTranscriptBytes}, " +
                $"elapsed {watch.Elapsed.TotalMilliseconds:F2} ms, path={path}");
            if (transitionRoot)
            {
                var (closedSuffix, _, finalContext) = ColdOpen();
                byte[] oldReceipt = files.ReadAllBytes(receiptPath);
                bool interruptedReceipt = false;
                files.BeforeReplace = destination =>
                {
                    if (!string.Equals(destination, receiptPath, StringComparison.OrdinalIgnoreCase)) return;
                    interruptedReceipt = true;
                    throw new IOException("Qualification interrupted the root-transition receipt promotion.");
                };
                try
                {
                    var interruptedRoot = DetachedCanonicalWriteAuthority.TransitionEmptyFineRoot(path, files,
                        closedSuffix.Session, finalContext, fixture.Profile);
                    Assert.That(interruptedRoot.IsSuccess, Is.False);
                    Assert.That(interruptedRoot.Reason, Is.EqualTo(DetachedCanonicalWriteAuthority.RecoveryRequiredReason));
                }
                finally { files.BeforeReplace = null; }

                Assert.That(interruptedReceipt, Is.True);
                CollectionAssert.AreEqual(oldReceipt, files.ReadAllBytes(receiptPath));
                byte[] committedRoot = files.ReadAllBytes(path);
                string pendingPath = path + ".fine-input.pending";
                byte[] preparedReceipt = files.ReadAllBytes(pendingPath);
                var (secondRoot, _, recoveredContext) = ColdOpen();
                CollectionAssert.AreEqual(committedRoot, secondRoot.Session.GetCurrentBytes());
                CollectionAssert.AreEqual(preparedReceipt, files.ReadAllBytes(receiptPath));
                Assert.That(files.Exists(pendingPath), Is.False);
                finalContext = recoveredContext;
                Assert.That(secondRoot.Validation.FinePublication.Reference.Inputs, Is.Empty);
                Assert.That(secondRoot.Validation.FinePublication.Reference.RootIdentity, Is.Not.EqualTo(retained.RootIdentity));
                Assert.That(secondRoot.RuntimeProjection.totalTicks, Is.EqualTo(initialTicks + 1));
                CollectionAssert.AreEqual(secondRoot.Session.GetCurrentBytes(), ColdOpen().Opened.Session.GetCurrentBytes());
                const string floor = "compat.floor.00";
                const string room = "legacy-room.00";
                var store = DetachedCanonicalWriteAuthority.OpenFineStarterDraft(path, files, secondRoot.Session, finalContext, fixture.Profile);
                var journal = new DungeonDraftJournal {
                    FormatVersion = FineSuccessorRegistry.DraftJournal, DraftId = Guid.NewGuid().ToString("N"),
                    BaselineFingerprint = FineNativeBootstrap.LayoutIdentity(secondRoot.Session.GetCurrentBytes(), finalContext),
                    RuleIdentity = finalContext.FineRecoveryDigest, Commands = Array.Empty<DungeonDraftCommand>()
                };
                var seed = DungeonDraftFormat.Encode(journal);
                Assert.That(store.Write(null, seed), Is.True);
                journal.PrefixSequence = 1;
                journal.Commands = new[] { FineStarterDraftJournal.Command(new FineStarterIntent { Route = new[] {
                    new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Reset, FloorInstanceId = floor },
                    Move("fixed.entrance", 4, 3), Move(room, 4, 6), Move("fixed.completion", 5, 10),
                    Link("entrance", room, "route", "south", new TileCoordinate(5, 5)),
                    Link(room, "completion", "north", "route")
                } }, 1) };
                var draftBytes = DungeonDraftFormat.Encode(journal);
                Assert.That(store.Write(seed, draftBytes), Is.True);
                var constructed = DetachedCanonicalWriteAuthority.CommitFineStarterDraft(path, files, secondRoot.Session,
                    finalContext, fixture.Profile, draftBytes);
                Assert.That(constructed.IsSuccess, Is.True, constructed.Reason);
                Assert.That(constructed.Validation.FinePublication.Reference.Inputs.Single().Kind,
                    Is.EqualTo(FineForegroundReference.InputKind.StarterDraft));
                var builtReopen = ColdOpen().Opened;
                CollectionAssert.AreEqual(constructed.Session.GetCurrentBytes(), builtReopen.Session.GetCurrentBytes());
                Assert.That(builtReopen.Validation.State.Floors.Single().Layout.Rooms.Single().RoomInstanceId, Is.EqualTo(floor + "." + room));

                StructuralRouteRenovation Move(string structure, int x, int y) => new StructuralRouteRenovation {
                    Kind = StructuralRouteRenovationKind.MoveStructure, FloorInstanceId = floor, TargetId = floor + "." + structure,
                    Anchor = new TileCoordinate(x, y)
                };
                StructuralRouteRenovation Link(string source, string destination, string sourcePoint, string targetPoint,
                    params TileCoordinate[] corridor) => new StructuralRouteRenovation {
                    Kind = StructuralRouteRenovationKind.Connect, FloorInstanceId = floor,
                    SourceNodeId = floor + ".node." + source, DestinationNodeId = floor + ".node." + destination,
                    Connections = new[] { new AuthoredRouteGeometry { SourcePointId = sourcePoint, DestinationPointId = targetPoint, Passage = corridor } }
                };
            }

            NativeCanonicalSaveResult Accept(NativeCanonicalSaveResult predecessor, ForegroundObservation observation,
                DetachedCurrentTargetValidationContext context)
            {
                var result = DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(path, files,
                    predecessor.Session, context, fixture.Profile, observation);
                Assert.That(result.IsSuccess, Is.True, result.Reason);
                return result;
            }

            NativeCanonicalSaveResult Process(NativeCanonicalSaveResult predecessor, DetachedCurrentTargetValidationContext context)
            {
                var result = DetachedCanonicalWriteAuthority.ProcessFineNativeCut(path, files, predecessor.Session, context, fixture.Profile);
                Assert.That(result.IsSuccess, Is.True, result.Reason);
                return result;
            }

            (NativeCanonicalSaveResult Opened, TimeService Clock, DetachedCurrentTargetValidationContext Context) ColdOpen()
            {
                var clock = new TimeService(new SimpleLogger(false), inputs.Bootstrap.tickSeconds, 300, wall,
                    () => wall.Seconds - 100d + wall.Fraction / 10000000d);
                var context = new DetachedCurrentTargetValidationContext(inputs.Compatibility, fixture.Production,
                    LegacyGameplayConfigurationContract.SerializeCanonical(inputs.Configuration),
                    fixture.Profile.Canonical, inputs.Occupancy, monsterRecovery: inputs.Monsters);
                context.BindRecoveryInputs(inputs);
                context.BindFineNative(manifest, clock, rootLimits: FineRootTestLimits.Production);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var result = OpenHeld(path, files, context, fixture.Profile);
                Assert.That(result.IsSuccess, Is.True, result.Reason);
                TestContext.WriteLine($"cold opener sequence {result.Validation.FinePublication.Sequence}: {watch.Elapsed.TotalMilliseconds:F2} ms");
                clock.AdoptFineForeground(result);
                return (result, clock, context);
            }
        }

        // Test-only forger: a self-consistent publication whose occupied root record differs
        // from the verified one. It bypasses no reader; every forged root still has to
        // pass the strict root, envelope and regenerated-primary checks.
        static byte[] Forge(byte[] candidate, DetachedCurrentTargetValidationContext context, Func<string, string> mutate)
        {
            var limits = context.Limits.Serialized;
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
            object Call(string name, params object[] args) => typeof(FineNativeBootstrap).GetMethod(name, flags).Invoke(null, args);
            var root = (ContractJsonNode)Call("ReadRoot", candidate, limits, true);
            var primary = root.Fields[2].Value;
            var owner = root.Fields[3].Value;
            Assert.That(ContractJson.String(owner.Fields[1].Value, out string id), Is.True);
            long sequence = long.Parse(owner.Fields[2].Value.Text, System.Globalization.CultureInfo.InvariantCulture);
            Assert.That(ContractJson.String(owner.Fields[4].Value, out string encoded), Is.True);
            Assert.That(FineForegroundReference.TryDecode(Convert.FromBase64String(encoded), limits, out var reference), Is.True);
            var writer = new ContractJsonWriter(limits);
            DetachedCompleteSaveContract.WriteCanonicalNode(writer, owner.Fields[3].Value);
            string text = Encoding.UTF8.GetString(writer.Finish());
            string changed = mutate(text);
            Assert.That(changed, Is.Not.EqualTo(text), "The forgery must change the root record.");
            var forged = (ContractJsonNode)Call("Parse", Encoding.UTF8.GetBytes(changed), limits);
            var next = FineForegroundReference.Create((string)Call("Identity", forged, limits), reference.RecoveryContext,
                reference.ConfirmedIdentity, reference.AcceptedThrough, reference.ProcessedThrough, reference.ClosedThrough,
                reference.Inputs, limits, reference.SegmentRoot);
            return (byte[])Call("Encode", primary, forged, id, sequence, next, limits);
        }

        [Test]
        public void H1FineInputReceiptDistinguishesAlternativeAcceptedHorizon()
        {
            var test = new FineReceiptFixture();
            Assert.That(test.PublishFirst(), Is.Null);
            byte[] selected = test.Frame(1, 2), alternative = test.Frame(2, 2);
            Assert.That(test.Publish(test.Initial, selected), Is.Null);
            Assert.That(test.Recover(out var cold), Is.EqualTo(ExactCompleteSaveAtomicPersistence.FineOpenState.Confirmed));
            CollectionAssert.AreEqual(selected, cold);
            Assert.That(test.Files.Paths, Is.EquivalentTo(new[] { test.Path, test.ReceiptPath }));

            var receipt = test.Files.ReadAllBytes(test.ReceiptPath);
            test.Files.Seed(test.Path, alternative);
            Assert.That(test.Validate(alternative), Is.Not.Null, "Separate wire-valid candidate.");
            Assert.That(test.Recover(out _), Is.EqualTo(ExactCompleteSaveAtomicPersistence.FineOpenState.RecoveryRequired));
            CollectionAssert.AreEqual(alternative, test.Files.ReadAllBytes(test.Path));
            CollectionAssert.AreEqual(receipt, test.Files.ReadAllBytes(test.ReceiptPath));

            test.Files.Seed(test.Path, selected);
            test.Files.RemoveSeededEvidence(test.ReceiptPath);
            Assert.That(test.Recover(out _), Is.EqualTo(ExactCompleteSaveAtomicPersistence.FineOpenState.RecoveryRequired));
            CollectionAssert.AreEqual(selected, test.Files.ReadAllBytes(test.Path));

            test.Files.Seed(test.ReceiptPath, receipt);
            Assert.That(test.Publish(test.Initial, alternative), Is.EqualTo(DetachedCanonicalWriteAuthority.RecoveryRequiredReason));
            Assert.That(test.Publish(selected, selected), Is.Null, "An exact retry spends no publication sequence.");
            CollectionAssert.AreEqual(receipt, test.Files.ReadAllBytes(test.ReceiptPath));
        }

        [Test]
        public void H1FineInputReceiptColdRecoveryAtEachDurableUpdateBoundary()
        {
            var test = new FineReceiptFixture();
            Assert.That(test.PublishFirst(), Is.Null);
            byte[] selected = test.Frame(1, 2);
            var observed = new ReceiptCrashSnapshots(test.Files);
            Assert.That(test.Publish(test.Initial, selected, observed), Is.Null);

            Assert.That(observed.Snapshots.Count, Is.GreaterThan(10));
            bool sawPrior = false, sawSuccessor = false;
            foreach (var snapshot in observed.Snapshots)
            {
                var cold = new Faults.DeterministicFileSystem();
                foreach (var file in snapshot.Files) cold.Seed(file.Key, file.Value);
                Assert.That(test.Recover(out var active, cold), Is.EqualTo(ExactCompleteSaveAtomicPersistence.FineOpenState.Confirmed),
                    snapshot.Cut);
                // Active-save replacement, rather than receipt promotion,
                // determines whether the shorter observation is accepted.
                CollectionAssert.AreEqual(snapshot.Files[test.Path], active, snapshot.Cut);
                sawPrior |= active.SequenceEqual(test.Initial);
                sawSuccessor |= active.SequenceEqual(selected);
                Assert.That(cold.Paths, Is.EquivalentTo(new[] { test.Path, test.ReceiptPath }), snapshot.Cut);
                Assert.That(test.Recover(out var again, cold),
                    Is.EqualTo(ExactCompleteSaveAtomicPersistence.FineOpenState.Confirmed), snapshot.Cut);
                CollectionAssert.AreEqual(active, again, snapshot.Cut);
            }
            Assert.That(sawPrior && sawSuccessor, Is.True);
        }

        [Test]
        public void H1FineInputReceiptSeparatesCleanCreationFromUnprovedPreparation()
        {
            var test = new FineReceiptFixture();
            Assert.That(test.Recover(out _), Is.EqualTo(ExactCompleteSaveAtomicPersistence.FineOpenState.Missing));
            var observed = new ReceiptCrashSnapshots(test.Files);
            Assert.That(test.PublishFirst(observed), Is.Null);

            foreach (var snapshot in observed.Snapshots)
            {
                var cold = new Faults.DeterministicFileSystem();
                foreach (var file in snapshot.Files) cold.Seed(file.Key, file.Value);
                bool stagedOnly = !snapshot.Files.ContainsKey(test.Path) &&
                    !snapshot.Files.ContainsKey(test.Path + ".fine-input.pending");
                if (stagedOnly)
                {
                    Assert.That(test.Recover(out _, cold), Is.EqualTo(ExactCompleteSaveAtomicPersistence.FineOpenState.RecoveryRequired),
                        snapshot.Cut);
                    Assert.That(cold.Paths, Is.EquivalentTo(snapshot.Files.Keys), snapshot.Cut);
                    continue;
                }
                Assert.That(test.Recover(out var active, cold), Is.EqualTo(ExactCompleteSaveAtomicPersistence.FineOpenState.Confirmed),
                    snapshot.Cut);
                CollectionAssert.AreEqual(test.Initial, active);
                Assert.That(cold.Paths, Is.EquivalentTo(new[] { test.Path, test.ReceiptPath }), snapshot.Cut);
            }
        }

        [Test]
        public void H1FineInputReceiptContradictoryPendingAndTornPreparationPreserveProvenState()
        {
            var test = new FineReceiptFixture();
            Assert.That(test.PublishFirst(), Is.Null);
            string prep = test.Path + ".fine-input.prepare";
            string pending = test.Path + ".fine-input.pending";
            test.Files.EnablePartialWriteFailure(6, path => path == prep);
            Assert.That(test.Publish(test.Initial, test.Frame(1, 2)), Is.EqualTo(DetachedCanonicalWriteAuthority.RecoveryRequiredReason));
            Assert.That(test.Files.Exists(prep), Is.True);
            Assert.That(test.Recover(out var active), Is.EqualTo(ExactCompleteSaveAtomicPersistence.FineOpenState.Confirmed));
            CollectionAssert.AreEqual(test.Initial, active);
            Assert.That(test.Files.Exists(prep), Is.False);

            var existing = test.Files.ReadAllBytes(test.ReceiptPath);
            test.Files.Seed(pending, existing); // A valid receipt with the wrong predecessor and sequence.
            Assert.That(test.Recover(out _), Is.EqualTo(ExactCompleteSaveAtomicPersistence.FineOpenState.RecoveryRequired));
            CollectionAssert.AreEqual(existing, test.Files.ReadAllBytes(pending));
            CollectionAssert.AreEqual(existing, test.Files.ReadAllBytes(test.ReceiptPath));
            CollectionAssert.AreEqual(test.Initial, test.Files.ReadAllBytes(test.Path));
        }

        [Test]
        public void H1FineInputReceiptRetainsUnrelatedCanonicalRecoveryEvidence()
        {
            var test = new FineReceiptFixture();
            Assert.That(test.PublishFirst(), Is.Null);
            string extra = test.Path + ".canonical-write-1111111111111111-2222222222222222.rollback";
            test.Files.Seed(extra, test.Initial);
            var before = test.Files.Paths.ToDictionary(path => path, test.Files.ReadAllBytes);
            Assert.That(test.Recover(out var active), Is.EqualTo(ExactCompleteSaveAtomicPersistence.FineOpenState.RecoveryRequired));
            Assert.That(active, Is.Null);
            Assert.That(test.Files.Paths, Is.EquivalentTo(before.Keys));
            foreach (var file in before) CollectionAssert.AreEqual(file.Value, test.Files.ReadAllBytes(file.Key));
        }

        [Test]
        public void H1FineRootTransitionSelectsExactCommittedPairAtEachDurableBoundary()
        {
            var test = new FineReceiptFixture();
            Assert.That(test.PublishFirst(), Is.Null);
            var prior = test.Frame(2, 2);
            Assert.That(test.Publish(test.Initial, prior), Is.Null);

            for (int index = 0; index < 2; index++)
            {
                var oldReceiptBytes = test.Files.ReadAllBytes(test.ReceiptPath);
                var oldReceipt = FineAcceptedInputReceipt.Read(oldReceiptBytes);
                var next = test.Transition(oldReceipt, new string(index == 0 ? 'd' : 'e', 64));
                var observed = new ReceiptCrashSnapshots(test.Files);
                Assert.That(test.Publish(prior, next, observed, SpatialContractSha256.Compute(oldReceiptBytes)), Is.Null);
                var currentBytes = test.Files.ReadAllBytes(test.ReceiptPath);
                var current = FineAcceptedInputReceipt.Read(currentBytes);
                Assert.That(current.Follows(oldReceipt), Is.True);
                Assert.That(current.RootTransition.PriorRoot, Is.EqualTo(oldReceipt.ReferenceRoot));
                Assert.That(current.RootTransition.PriorTranscript, Is.EqualTo(oldReceipt.Transcript));
                Assert.That(current.Accepted, Is.EqualTo(2), "Accepted but unprocessed time is preserved.");
                Assert.That(current.Processed, Is.EqualTo(new FineOuterTime(0, 0)));
                CollectionAssert.AreEqual(currentBytes, current.Encode());

                bool sawBefore = false, sawAfter = false;
                foreach (var snapshot in observed.Snapshots)
                {
                    var cold = new Faults.DeterministicFileSystem();
                    foreach (var file in snapshot.Files) cold.Seed(file.Key, file.Value);
                    Assert.That(test.Recover(out var active, cold), Is.EqualTo(ExactCompleteSaveAtomicPersistence.FineOpenState.Confirmed),
                        snapshot.Cut);
                    CollectionAssert.AreEqual(snapshot.Files[test.Path], active, snapshot.Cut);
                    bool committed = active.SequenceEqual(next);
                    sawBefore |= !committed;
                    sawAfter |= committed;
                    CollectionAssert.AreEqual(committed ? currentBytes : oldReceiptBytes, cold.ReadAllBytes(test.ReceiptPath), snapshot.Cut);
                    Assert.That(cold.Paths, Is.EquivalentTo(new[] { test.Path, test.ReceiptPath }), snapshot.Cut);
                    Assert.That(test.Recover(out var repeated, cold), Is.EqualTo(ExactCompleteSaveAtomicPersistence.FineOpenState.Confirmed),
                        snapshot.Cut);
                    CollectionAssert.AreEqual(active, repeated, snapshot.Cut);
                }
                Assert.That(sawBefore && sawAfter, Is.True);
                prior = next;
            }
        }

        [Test]
        public void H1FineRootTransitionRejectsStalePredecessorAndChangedState()
        {
            var test = new FineReceiptFixture();
            Assert.That(test.PublishFirst(), Is.Null);
            var prior = test.Frame(2, 2);
            Assert.That(test.Publish(test.Initial, prior), Is.Null);
            var evidence = test.Files.ReadAllBytes(test.ReceiptPath);
            var previous = FineAcceptedInputReceipt.Read(evidence);
            var root = new string('d', 64);
            var next = test.Transition(previous, root);
            string predecessor = SpatialContractSha256.Compute(evidence);
            string required = DetachedCanonicalWriteAuthority.RecoveryRequiredReason;

            Assert.That(test.Publish(prior, next), Is.EqualTo(required));
            Assert.That(test.Publish(prior, next, expectedReceipt: new string('f', 64)), Is.EqualTo(required));
            Assert.That(test.Publish(prior, test.Transition(previous, root, priorTranscript: new string('f', 64)),
                expectedReceipt: predecessor), Is.EqualTo(required));
            Assert.That(test.Publish(prior, test.Transition(previous, root, accepted: 1),
                expectedReceipt: predecessor), Is.EqualTo(required), "A root never moves accepted time backwards.");

            CollectionAssert.AreEqual(prior, test.Files.ReadAllBytes(test.Path));
            CollectionAssert.AreEqual(evidence, test.Files.ReadAllBytes(test.ReceiptPath));
            Assert.That(test.Files.Paths, Is.EquivalentTo(new[] { test.Path, test.ReceiptPath }));
            Assert.That(test.Publish(prior, next, expectedReceipt: predecessor), Is.Null);
            var current = test.Files.ReadAllBytes(test.ReceiptPath);
            test.Files.Seed(test.ReceiptPath, evidence);
            Assert.That(test.Recover(out _), Is.EqualTo(ExactCompleteSaveAtomicPersistence.FineOpenState.RecoveryRequired));
            CollectionAssert.AreEqual(next, test.Files.ReadAllBytes(test.Path));
            CollectionAssert.AreEqual(evidence, test.Files.ReadAllBytes(test.ReceiptPath));
            test.Files.Seed(test.ReceiptPath, current);
            Assert.That(test.Recover(out var reopened), Is.EqualTo(ExactCompleteSaveAtomicPersistence.FineOpenState.Confirmed));
            CollectionAssert.AreEqual(next, reopened);
        }

        [Test]
        public void H1FineRootTransitionReferenceRetainsFractionalBoundaryAndValidatesSuffix()
        {
            var limits = new SpatialSerializedInputLimits(4096, 512, 16, 1024, 4);
            string root = new string('a', 64), context = new string('b', 64), confirmed = new string('c', 64);
            var wall = new UnixTimePoint(100, 20000);
            var at = new FineOuterTime(1, 250);
            var origin = new FineForegroundReference.RootBoundary(24, 2, at, wall);
            var empty = FineForegroundReference.Create(root, context, confirmed, 2, at, 1,
                Array.Empty<FineForegroundReference.RecordedInput>(), limits, origin);
            var bytes = empty.Encode(limits);
            Assert.That(FineForegroundReference.TryDecode(bytes, limits, out var decoded), Is.True);
            Assert.That(decoded.SegmentRoot.Sequence, Is.EqualTo(24));
            Assert.That(decoded.SegmentRoot.Processed, Is.EqualTo(at));
            Assert.That(decoded.SegmentRoot.Accepted, Is.EqualTo(2));
            Assert.That(decoded.SegmentRoot.Wall, Is.EqualTo(wall));
            CollectionAssert.AreEqual(bytes, decoded.Encode(limits));

            var suffix = new[] { FineForegroundReference.RecordedInput.Observe(new FineOuterTime(2, 0), root, 3,
                new UnixTimePoint(100, 30000)) };
            var continued = FineForegroundReference.Create(root, context, confirmed, 3, new FineOuterTime(2, 0),
                2, suffix, limits, origin);
            Assert.That(FineForegroundReference.TryDecode(continued.Encode(limits), limits, out var reopened), Is.True);
            Assert.That(reopened.Inputs.Count, Is.EqualTo(1));
            Assert.That(reopened.SegmentRoot.Processed, Is.EqualTo(at));

            Assert.Throws<InvalidDataException>(() => FineForegroundReference.Create(root, context, confirmed, 3, at, 1,
                suffix, limits, origin), "Owed time must be processed before accepting a new observation.");
            Assert.Throws<InvalidDataException>(() => FineForegroundReference.Create(root, context, confirmed, 3, at, 1,
                Array.Empty<FineForegroundReference.RecordedInput>(), limits, origin), "The empty segment cannot award new time.");
            var staleWall = new[] { FineForegroundReference.RecordedInput.Observe(new FineOuterTime(2, 0), root, 3,
                new UnixTimePoint(100, 19000)) };
            Assert.Throws<InvalidDataException>(() => FineForegroundReference.Create(root, context, confirmed, 3, new FineOuterTime(2, 0),
                2, staleWall, limits, origin));
        }

        private sealed class ReceiptCrashSnapshots : ISpatialMigrationFileSystem
        {
            private readonly Faults.DeterministicFileSystem files;
            internal readonly List<(string Cut, Dictionary<string, byte[]> Files)> Snapshots = new();

            internal ReceiptCrashSnapshots(Faults.DeterministicFileSystem files) => this.files = files;

            public bool Exists(string path) => files.Exists(path);
            public byte[] ReadAllBytes(string path) => files.ReadAllBytes(path);
            public bool IsPathContainedWithoutRedirection(string directory, string path) =>
                files.IsPathContainedWithoutRedirection(directory, path);
            public IReadOnlyList<string> EnumerateFiles(string directory, string pattern, int max) => files.EnumerateFiles(directory, pattern, max);
            public void WriteAllBytesDurable(string path, byte[] bytes)
            { files.WriteAllBytesDurable(path, bytes); Record("durable write", path); }
            public void ReplaceSameDirectoryAtomic(string staging, string active)
            { files.ReplaceSameDirectoryAtomic(staging, active); Record("atomic replacement", active); }
            public void MoveSameDirectoryAtomic(string staging, string destination)
            { files.MoveSameDirectoryAtomic(staging, destination); Record("no-clobber move", destination); }
            public void FlushDirectory(string directory)
            { files.FlushDirectory(directory); Record("directory flush", directory); }
            public void DeleteFile(string path)
            { files.DeleteFile(path); Record("evidence retirement", path); }

            private void Record(string operation, string path) =>
                Snapshots.Add((operation + " " + System.IO.Path.GetFileName(path), files.Paths.ToDictionary(
                    name => name, name => files.ReadAllBytes(name))));
        }

        private sealed class FineReceiptFixture
        {
            private static readonly string Root = new string('a', 64), Context = new string('b', 64), SaveId = new string('c', 32);
            internal readonly Faults.DeterministicFileSystem Files = new();
            internal readonly string Path = System.IO.Path.GetFullPath(System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), "fine-input-receipt-probe", "save.json"));
            internal string ReceiptPath => Path + ".fine-input.receipt";
            private static readonly SpatialSerializedInputLimits Limits = new(4096, 512, 16, 1024, 4);
            private static readonly FineOuterTime Start = new(0, 0);
            internal byte[] Initial => Frame(0, 1);

            // Focused publication fixtures pass reference bytes through the wire
            // validator. They do not open a native save or prove cold replay.
            internal byte[] Frame(long horizon, int sequence)
            {
                var wall = new UnixTimePoint(100, (int)horizon * 10000);
                var inputs = horizon == 0 ? Array.Empty<FineForegroundReference.RecordedInput>() : new[] {
                    FineForegroundReference.RecordedInput.Observe(Start, Root, horizon, wall)
                };
                string state = SpatialContractSha256.Compute(RunCheckpointCodec.Bytes(w => { w.Write(horizon); w.Write(sequence); }));
                return RunCheckpointCodec.Bytes(w =>
                {
                    w.Write(sequence);
                    w.Write(FineForegroundReference.Create(Root, Context, state, horizon, Start, 0, inputs, Limits).Encode(Limits));
                });
            }

            internal byte[] Transition(FineAcceptedInputReceipt previous, string root, string priorTranscript = null,
                string confirmed = null, long? accepted = null)
            {
                return RunCheckpointCodec.Bytes(writer =>
                {
                    // Negative sequences distinguish the synthetic transition fixture only.
                    writer.Write(-checked((int)previous.Sequence + 1));
                    writer.Write(previous.ReferenceRoot);
                    writer.Write(priorTranscript ?? previous.Transcript);
                    long horizon = accepted ?? previous.Accepted;
                    var boundary = new FineForegroundReference.RootBoundary(checked(previous.Sequence + 1), horizon,
                        previous.Processed, new UnixTimePoint(100, (int)horizon * 10000));
                    writer.Write(FineForegroundReference.Create(root, Context, confirmed ?? previous.Confirmed,
                        horizon, previous.Processed, previous.Closed,
                        Array.Empty<FineForegroundReference.RecordedInput>(), Limits, boundary).Encode(Limits));
                });
            }

            internal FineSavePublicationBinding Validate(byte[] data)
            {
                if (data.Length < 4) return null;
                using var reader = new BinaryReader(new MemoryStream(data, writable: false));
                long sequence = reader.ReadInt32();
                var transition = sequence < 0 ? new FineReferenceRootTransition(reader.ReadString(), reader.ReadString()) : null;
                if (!FineForegroundReference.TryDecode(reader.ReadBytes((int)(reader.BaseStream.Length - reader.BaseStream.Position)),
                    Limits, out var reference)) return null;
                return new FineSavePublicationBinding(SaveId, Math.Abs(sequence), reference,
                    new UnixTimePoint(100, (int)reference.AcceptedThrough * 10000), rootTransition: transition);
            }

            internal string PublishFirst(ISpatialMigrationFileSystem files = null) => Publish(null, Initial, files);
            internal string Publish(byte[] prior, byte[] next, ISpatialMigrationFileSystem files = null, string expectedReceipt = null) =>
                ExactCompleteSaveAtomicPersistence.PersistFine(Path, files ?? Files, prior, next, Limits, Validate, expectedReceipt);
            internal ExactCompleteSaveAtomicPersistence.FineOpenState Recover(out byte[] active, ISpatialMigrationFileSystem files = null) =>
                ExactCompleteSaveAtomicPersistence.RecoverFine(Path, files ?? Files, Limits, Validate, out active);
        }


        private static Fixture AuthoredFineTrapFixture(string option, bool corridor, Fixture supplied = null)
        {
            var fixture = supplied ?? MonsterologyStarterRoom();
            fixture.Accept(PhaseSixA4Tests.Writer(fixture).SaveQaMana(fixture.ActivePath, fixture.FileSystem,
                fixture.Session, fixture.Runtime, true));
            var starter = fixture.State.Floors.Single(f => f.FloorIndex == 0);
            var draft = TransactionalDungeonDraft.Create(fixture.State, TransactionalRoomConstructionTests.Context(fixture),
                new PhaseSevenA4TransactionalEditorTests.Store());
            Renovate(new StructuralRouteRenovation { Kind = StructuralRouteRenovationKind.Reset });
            Move(starter.FixedStructures.Single(f => f.Kind == FixedSpatialStructureKind.Entrance).FixedStructureInstanceId, 4, 3);
            Move(starter.Layout.Rooms.Single().RoomInstanceId, 4, corridor ? 6 : 5);
            Move(starter.FixedStructures.Single(f => f.Kind == FixedSpatialStructureKind.CompletionTerminal).FixedStructureInstanceId, 5, corridor ? 10 : 9);
            Link(FloorRouteNodeKind.Entrance, FloorRouteNodeKind.Room, "route", "south", corridor ? new[] { new TileCoordinate(5, 5) } : Array.Empty<TileCoordinate>());
            Link(FloorRouteNodeKind.Room, FloorRouteNodeKind.Completion, "north", "route");
            fixture.Accept(fixture.Authority.CommitDungeonDraft(fixture.ActivePath, fixture.FileSystem,
                fixture.Session, fixture.Runtime, draft));
            if (!corridor) PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.TrapCategoryId, option);
            return fixture;

            void Move(string id, int x, int y) => Renovate(new StructuralRouteRenovation {
                Kind = StructuralRouteRenovationKind.MoveStructure, TargetId = id, Anchor = new TileCoordinate(x, y)
            });
            void Link(FloorRouteNodeKind source, FloorRouteNodeKind destination, string from, string to, TileCoordinate[] passage = null) =>
                Renovate(new StructuralRouteRenovation {
                    Kind = StructuralRouteRenovationKind.Connect,
                    SourceNodeId = starter.Layout.Nodes.Single(n => n.Kind == source).NodeId,
                    DestinationNodeId = starter.Layout.Nodes.Single(n => n.Kind == destination).NodeId,
                    Connections = new[] { new AuthoredRouteGeometry { SourcePointId = from, DestinationPointId = to, Passage = passage ?? Array.Empty<TileCoordinate>() } }
                });
            void Renovate(StructuralRouteRenovation command)
            {
                command.FloorInstanceId = starter.FloorInstanceId;
                Assert.That(draft.AcceptRenovation(command), Is.True, draft.Reason);
                TransactionalRoomConstructionTests.Flush(draft);
            }
        }

        [Test]
        public void FineDetachedForegroundLandsAllSurvivorsBeforeReleasingSource()
        {
            VerifyFineDetachedLanding(false);
        }

        [Test]
        public void FineDetachedForegroundAdmitsAndSettlesTwoRealExpeditions()
        {
            VerifyFineDetachedLanding(true);
        }

        [Test]
        public void FineDetachedForegroundRetainsAuthenticTrapEvidenceAcrossLanding() =>
            VerifyFineDetachedLanding(true, reachBothFloors: true);

        private void VerifyFineDetachedLanding(bool admitSecond, bool reachBothFloors = false)
        {
            var inputs = PhaseFourTestSupport.AuthoredInputs((config, _) => PhaseSixA4Tests.ForceDescent(config, true));
            var prepared = LivingDungeonTwoFloorTests.CreateAmendmentAOwnerFloorTwo(100, inputs, productionTrapRules: true);
            foreach (var floor in prepared.State.Floors.ToArray())
            foreach (var assignment in floor.RoomContents.Assignments.ToArray())
                prepared.Accept(prepared.Execute(DetachedCanonicalMutationRequest.Unassign(assignment.AssignmentId, floor.FloorInstanceId)));
            var fixture = AuthoredFineTrapFixture(MvpDungeonPlacementIds.ChillingSigilOptionId, false, prepared);
            if (admitSecond)
            {
                PhaseSixA4Tests.AddContent(fixture, 1, MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.ChillingSigilOptionId);
                PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId);
                PhaseSixA4Tests.AddContent(fixture, 0, MvpDungeonPlacementIds.LootNodeCategoryId, MvpDungeonPlacementIds.HiddenCacheOptionId);
            }
            var h = new Harness(traps: true, monsterology: true, preparedFixture: fixture, boundInputs: inputs);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            long opportunityDue = -1;
            if (admitSecond)
            {
                var issued = h.Service.AdvanceForeground(h.Current,
                    h.Time.CaptureForegroundObservation(h.Service.CanonicalSession), h.Inputs.Bootstrap.tickSeconds,
                    (_, __) => Assert.Fail("The initial opportunity is issued before the first tick."));
                Assert.That(issued.IsSuccess, Is.True, issued.Reason);
                opportunityDue = h.Current.livingDungeon.Scheduler.NextOpportunityTime.Value;
                h.Service.ConfigureStructuralRemovalPolicy(h.F.RemovalPolicy);
                var entryFloor = h.Current.validatedCanonicalSpatialState.Floors.Single(f => f.FloorIndex == 0);
                foreach (var assignment in entryFloor.RoomContents.Assignments
                    .Where(a => a.CategoryId != MvpDungeonPlacementIds.TrapCategoryId).ToArray())
                {
                    var change = h.Service.ExecuteCanonicalMutation(h.Current,
                        DetachedCanonicalMutationRequest.Unassign(assignment.AssignmentId, entryFloor.FloorInstanceId));
                    Assert.That(change.IsSuccess, Is.True, change.Reason);
                }
                Assert.That(h.Current.livingDungeon.Scheduler.NextOpportunityTime, Is.EqualTo(opportunityDue));
            }
            var floor1 = h.Current.validatedCanonicalSpatialState.Floors.Single(f => f.FloorIndex == 0);
            var floor2 = h.Current.validatedCanonicalSpatialState.Floors.Single(f => f.FloorIndex == 1);
            var trap = floor1.RoomContents.Assignments.Single();
            var sourceLocal = reachBothFloors ? new FineCell(5, 5) : new FineCell(0, 0);
            var addresses = new List<FineDetachedForeground.Address> {
                new FineDetachedForeground.Address(trap.AssignmentId, sourceLocal, CardinalOrientation.Zero)
            };
            var destinationTrap = floor2.RoomContents.Assignments.SingleOrDefault();
            var destinationLocal = new FineCell(5, 5);
            if (destinationTrap != null)
                addresses.Add(new FineDetachedForeground.Address(destinationTrap.AssignmentId, destinationLocal, CardinalOrientation.Zero));
            byte[] root = h.Service.CanonicalSession.GetCurrentBytes();
            var session = h.Service.OpenDetachedFineForeground(
                File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json"), addresses, automaticMovement: false);
            Assert.That(session.OccupiedFloor, Is.EqualTo(floor1.FloorInstanceId));
            int first = session.NextSequence - 1;
            Assert.Throws<InvalidOperationException>(() => session.AdmitManual());
            Assert.That(session.NextSequence, Is.EqualTo(first + 1));
            var geometry = session.Geometry;
            long elapsed = 0;
            if (reachBothFloors)
            {
                var room = floor1.Layout.Rooms.Single();
                var size = h.F.Production.Catalog.Rooms.Single(r => r.RoomDefinitionId == room.RoomDefinitionId).GrossFootprint;
                var sourceTrigger = FineProjection.ToFloor(sourceLocal, size.Width * 5, size.Height * 5, room.Anchor, room.Orientation);
                var leader = session.Roster.OrderByDescending(actor => actor.Anchor.Y)
                    .ThenBy(actor => actor.Id, StringComparer.Ordinal).First();
                WalkActor(first, leader, anchor => leader.Mask.At(anchor).Contains(sourceTrigger));
                Assert.That(session.Ready(trap.AssignmentId), Is.False);
            }
            WalkToTerminal(first, floor1.FloorInstanceId);
            var due = session.TransferDue;
            Assert.That(due.IsInitialized, Is.True);
            var source = session.Roster;
            Assert.That(source.SelectMany(a => a.Mask.At(a.Anchor)).All(cell => geometry.Region(cell) == session.CompletionRegion), Is.True);
            long before = due.SubMillisecond == 0 ? due.Milliseconds - 1 : due.Milliseconds;
            Observe(before);
            Drain(1);
            Assert.That(session.OccupiedFloor, Is.EqualTo(floor1.FloorInstanceId));
            Assert.That(session.LandedAt.IsInitialized, Is.False);
            Assert.Throws<InvalidOperationException>(() => session.StartStep(source[0].Id, 0, 1));

            Observe(due.AddMicroseconds(due.SubMillisecond == 0 ? 0 : 1000 - due.SubMillisecond).Milliseconds);
            int pauses = Drain(1);
            Assert.That(pauses, Is.EqualTo(2), "Pause after destination maintenance and after landing before source maintenance");
            Assert.That(session.OccupiedFloor, Is.EqualTo(floor2.FloorInstanceId));
            Assert.That(session.LandedAt, Is.EqualTo(due));
            Assert.That(session.TerminalCount, Is.Zero);
            var landed = session.Roster;
            Assert.That(landed.Select(a => (a.Id, a.Health)), Is.EqualTo(source.Select(a => (a.Id, a.Health))));
            Assert.That(landed.All(a => a.Visit.EndsWith(floor2.FloorInstanceId, StringComparison.Ordinal)), Is.True);
            var cells = landed.SelectMany(a => a.Mask.At(a.Anchor)).ToArray();
            Assert.That(cells.Distinct().Count(), Is.EqualTo(cells.Length));
            Assert.That(cells.All(cell => session.Geometry.Region(cell) == session.Geometry.EntranceRegion), Is.True);
            if (admitSecond)
            {
                long ordinal = session.OpportunityOrdinal;
                Observe(opportunityDue - 1);
                Drain(1);
                Assert.That(session.OpportunityOrdinal, Is.EqualTo(ordinal));
                Observe(opportunityDue);
                Drain(1);
                Assert.That(session.OpportunityOrdinal, Is.EqualTo(ordinal + 1));
                Assert.That(session.LastOpportunity, Is.EqualTo(opportunityDue));
                Assert.That(session.NextSequence, Is.EqualTo(first + 1), "The authored trap-only route has no lawful demand");
                int second = session.AdmitManual();
                Assert.That(second, Is.EqualTo(first + 1));
                Assert.That(session.OriginFor(second), Is.EqualTo(session.ProcessedThrough));
                Assert.That(session.OriginFor(second), Is.Not.EqualTo(session.OriginFor(first)));
                Assert.That(session.FloorFor(first), Is.EqualTo(floor2.FloorInstanceId));
                Assert.That(session.FloorFor(second), Is.EqualTo(floor1.FloorInstanceId));
                Assert.Throws<InvalidOperationException>(() => session.AdmitManual());
                Assert.That(session.NextSequence, Is.EqualTo(first + 2));

                var firstStep = StartIndependentStep(first);
                var secondStep = StartIndependentStep(second);
                var firstDeadline = session.OriginFor(first).AddMicroseconds(session.LocalDeadlineFor(first).Value);
                var secondDeadline = session.OriginFor(second).AddMicroseconds(session.LocalDeadlineFor(second).Value);
                Assert.That(firstDeadline, Is.EqualTo(secondDeadline));
                Observe(Ceiling(firstDeadline));
                Assert.That(Drain(1), Is.GreaterThanOrEqualTo(1));
                Assert.That(session.RosterFor(first).Single(a => a.Id == firstStep.Actor).Anchor, Is.EqualTo(firstStep.End));
                Assert.That(session.RosterFor(second).Single(a => a.Id == secondStep.Actor).Anchor, Is.EqualTo(secondStep.End));

                WalkToTerminal(second, floor1.FloorInstanceId);
                Assert.That(session.WaitingForVacancy(second), Is.True);
                Assert.That(session.FloorFor(first), Is.EqualTo(floor2.FloorInstanceId));
                Assert.That(session.FloorFor(second), Is.EqualTo(floor1.FloorInstanceId));

                var trapRoom = floor2.Layout.Rooms.Single(room => room.RoomInstanceId == destinationTrap.RoomInstanceId);
                var roomSize = h.F.Production.Catalog.Rooms.Single(room => room.RoomDefinitionId == trapRoom.RoomDefinitionId).GrossFootprint;
                var trigger = FineProjection.ToFloor(destinationLocal, roomSize.Width * FineProjection.Scale,
                    roomSize.Height * FineProjection.Scale, trapRoom.Anchor, trapRoom.Orientation);
                Assert.That(session.Ready(destinationTrap.AssignmentId), Is.True);
                var leading = session.RosterFor(first).OrderByDescending(actor => actor.Anchor.Y)
                    .ThenBy(actor => actor.Id, StringComparer.Ordinal).First();
                WalkActor(first, leading, anchor => leading.Mask.At(anchor).Contains(trigger));
                Assert.That(session.Ready(destinationTrap.AssignmentId), Is.False);
                Assert.That(session.FloorFor(first), Is.EqualTo(floor2.FloorInstanceId));
                Assert.That(session.WaitingForVacancy(second), Is.True);
                double originalPayment = session.PaymentBasis(destinationTrap.AssignmentId);
                double spentBefore = session.RestorationSpent;
                Assert.That(h.Inputs.TrapRestoration.TryRule(destinationTrap.OptionId, out var restorationRule), Is.True);

                WalkToTerminal(first, floor2.FloorInstanceId);
                Assert.That(session.Ready(destinationTrap.AssignmentId), Is.True);
                Assert.That(session.RestorationSpent - spentBefore, Is.EqualTo(restorationRule.Cost));
                Assert.That(session.PaymentBasis(destinationTrap.AssignmentId), Is.EqualTo(originalPayment));
                var departure = session.TerminalFor(first);
                Assert.That(departure, Is.Not.Null);
                if (reachBothFloors)
                    CollectionAssert.AreEqual(new[] { trap.AssignmentId, destinationTrap.AssignmentId }, departure.ActivatedTrapAssignments);
                Assert.That(session.FloorFor(first), Is.Null);
                Assert.That(session.FloorFor(second), Is.EqualTo(floor1.FloorInstanceId));
                Assert.That(session.WaitingForVacancy(second), Is.False);
                var secondDue = session.TransferDueFor(second);
                Assert.That(secondDue.CompareTo(departure.At), Is.GreaterThan(0));
                Observe(Ceiling(secondDue));
                AssertOccupationNeedsMaintenance(second, secondDue);
                Drain(1);
                Assert.That(session.FloorFor(second), Is.EqualTo(floor2.FloorInstanceId));
                Assert.That(session.TerminalFor(first), Is.SameAs(departure));
                Assert.That(session.RestorationSpent - spentBefore, Is.EqualTo(restorationRule.Cost),
                    "Repeated maintenance at authenticated landing cannot debit the same readiness right twice.");

                WalkToTerminal(second, floor2.FloorInstanceId);
                Assert.That(session.TerminalCount, Is.EqualTo(2));
                Assert.That(session.TerminalFor(second).RunId, Is.Not.EqualTo(departure.RunId));
                Assert.That(session.NextSequence, Is.EqualTo(first + 2));
            }
            var timer = System.Diagnostics.Stopwatch.StartNew();
            long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            long monoUsedBefore = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            Assert.That(session.VerifyReference(1, out int cuts, out int retained, out int bytes), Is.True);
            long replayAllocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
            timer.Stop();
            using (var process = System.Diagnostics.Process.GetCurrentProcess())
            {
                string allocation = replayAllocated > 0 ? replayAllocated.ToString() : "counter unavailable";
                TestContext.WriteLine($"reconstruction thread allocation={allocation}, mono-used-before={monoUsedBefore}, " +
                    $"mono-used-after={UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong()}, process-peak={process.PeakWorkingSet64}");
            }
            Assert.That(session.VerifyReference(11, out _, out _, out _, reverseParties: true), Is.True);
            TestContext.WriteLine($"fine landing: due={due.Milliseconds}.{due.SubMillisecond:D3} ms cuts={cuts} inputs={retained} projection-bytes={bytes} replay-ms={timer.Elapsed.TotalMilliseconds:F2}");
            CollectionAssert.AreEqual(root, h.Service.CanonicalSession.GetCurrentBytes());
            CollectionAssert.AreEqual(root, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));

            void AssertOccupationNeedsMaintenance(int run, FineOuterTime at)
            {
                const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
                var token = session.Begin();
                var transaction = typeof(FineDetachedForeground).GetField("current", fields).GetValue(session);
                var working = transaction.GetType().GetField("Working", fields).GetValue(transaction);
                var parties = (System.Collections.IDictionary)working.GetType().GetField("Expeditions", fields).GetValue(working);
                var blocked = Assert.Throws<System.Reflection.TargetInvocationException>(() =>
                    typeof(FineDetachedForeground).GetMethod("Land", fields).Invoke(session,
                        new[] { working, parties[run], (object)new FineForegroundClock.Cut(at, FineForegroundPhase.Occupation, run) }));
                Assert.That(blocked.InnerException?.Message, Is.EqualTo("fine.foreground.maintenance_required"));
                session.Abandon(token);
                Assert.That(session.FloorFor(run), Is.EqualTo(floor1.FloorInstanceId));
            }

            long Ceiling(FineOuterTime at) => at.Milliseconds + (at.SubMillisecond == 0 ? 0 : 1);

            (string Actor, FineCell End) StartIndependentStep(int run)
            {
                var layout = session.GeometryFor(run);
                var actors = session.RosterFor(run);
                foreach (var actor in actors)
                {
                    var blocked = new HashSet<FineCell>(actors.Where(a => a.Id != actor.Id).SelectMany(a => a.Mask.At(a.Anchor)));
                    foreach (var delta in new[] { new FineCell(1, 0), new FineCell(-1, 0), new FineCell(0, 1), new FineCell(0, -1) })
                    {
                        if (!layout.CanStep(actor.Mask, actor.Anchor, delta.X, delta.Y) ||
                            FineTranslation.ExposedCells(actor.Mask, actor.Anchor, delta.X, delta.Y).Overlaps(blocked)) continue;
                        session.StartStep(run, actor.Id, delta.X, delta.Y);
                        return (actor.Id, actor.Anchor.Offset(delta.X, delta.Y));
                    }
                }
                throw new AssertionException("Expected an independent lawful cardinal move inside the entrance");
            }

            void WalkToTerminal(int run, string startingFloor)
            {
                var layout = session.GeometryFor(run);
                var placed = new HashSet<string>(StringComparer.Ordinal);
                while (placed.Count < session.RosterFor(run).Length && !session.TransferDueFor(run).IsInitialized &&
                    !session.WaitingForVacancy(run) && session.FloorFor(run) == startingFloor)
                {
                    var bodies = session.RosterFor(run);
                    var member = bodies.Where(a => !placed.Contains(a.Id)).OrderByDescending(a => a.Anchor.Y)
                        .ThenBy(a => a.Id, StringComparer.Ordinal).First();
                    WalkActor(run, member, anchor =>
                        member.Mask.At(anchor).All(cell => layout.Region(cell) == session.CompletionFor(run)));
                    placed.Add(member.Id);
                }
            }

            void WalkActor(int run, FineMotion.ActorDefinition member, Func<FineCell, bool> isGoal)
            {
                var startingFloor = session.FloorFor(run);
                var layout = session.GeometryFor(run);
                var blocked = new HashSet<FineCell>(session.RosterFor(run).Where(a => a.Id != member.Id).SelectMany(a => a.Mask.At(a.Anchor)));
                var frontier = new Queue<FineCell>();
                var parents = new Dictionary<FineCell, FineCell> { [member.Anchor] = member.Anchor };
                frontier.Enqueue(member.Anchor);
                while (frontier.Count > 0)
                {
                    var from = frontier.Dequeue();
                    for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (dx == 0 && dy == 0 || !layout.CanStep(member.Mask, from, dx, dy)) continue;
                        var to = from.Offset(dx, dy);
                        if (parents.ContainsKey(to) || FineTranslation.ExposedCells(member.Mask, from, dx, dy).Overlaps(blocked)) continue;
                        parents.Add(to, from);
                        frontier.Enqueue(to);
                    }
                }
                var goal = parents.Keys.Where(isGoal).OrderByDescending(a => a.Y).ThenByDescending(a => a.X).First();
                var path = new List<FineCell> { goal };
                while (!path.Last().Equals(member.Anchor)) path.Add(parents[path.Last()]);
                path.Reverse();
                for (int i = 1; i < path.Count; i++)
                {
                    session.StartStep(run, member.Id, path[i].X - path[i - 1].X, path[i].Y - path[i - 1].Y);
                    while (session.LocalDeadlineFor(run) is long deadline)
                    {
                        Observe(Ceiling(session.OriginFor(run).AddMicroseconds(deadline)));
                        Drain(1);
                    }
                    if (session.TransferDueFor(run).IsInitialized || session.WaitingForVacancy(run) ||
                        session.FloorFor(run) != startingFloor) break;
                }
            }

            void Observe(long through)
            {
                Assert.That(through, Is.GreaterThanOrEqualTo(elapsed));
                elapsed = through;
                h.Wall.Seconds = 100 + through / 1000;
                h.Wall.Fraction = (int)((through % 1000) * 10000 + 1);
                session.Observe();
            }

            int Drain(int grant)
            {
                int paused = 0;
                while (!session.ProcessedThrough.Equals(session.AcceptedThrough))
                {
                    var token = session.Begin();
                    string occupied = session.OccupiedFloor;
                    int completed = session.TerminalCount;
                    int allocator = session.NextSequence;
                    string follower = session.FloorFor(allocator - 1);
                    while (!session.Advance(token, grant))
                    {
                        paused++;
                        Assert.That(session.OccupiedFloor, Is.EqualTo(occupied));
                        Assert.That(session.TerminalCount, Is.EqualTo(completed));
                        Assert.That(session.NextSequence, Is.EqualTo(allocator));
                        Assert.That(session.FloorFor(allocator - 1), Is.EqualTo(follower));
                    }
                    session.Promote(token);
                }
                return paused;
            }
        }

        [Test]
        public void FineDetachedForegroundEarnsPaidResearchOnlyOnCompleteTick()
        {
            var fixture = AuthoredFineTrapFixture(MvpDungeonPlacementIds.ChillingSigilOptionId, false);
            var h = new Harness(traps: true, monsterology: true, preparedFixture: fixture);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            var committed = h.Service.CommitPhaseFiveBRun(h.Current,
                new RunSimulationService(h.Inputs.Configuration, h.Inputs.Loot), RunPostureResolver.BalancedId);
            Assert.That(committed.IsSuccess, Is.True, committed.Reason);
            Assert.That(h.Current.runHistory.LatestOutcome.CombatExecutable, Is.EqualTo(ActualLevelCombatRules.Executable));
            using var scope = new RootScope(h);
            scope.Pulse(107);
            var payment = scope.Root.StartConfiguredPaidResearch();
            Assert.That(payment.Succeeded, Is.True, payment.FeedbackLocalizationKey);
            Assert.That(payment.WouldChargeCosts, Is.True);
            var paid = h.Current.researchProgress;
            Assert.That(paid.ProgressUnits, Is.Zero);
            Assert.That(paid.StartClosedThrough, Is.EqualTo(7000));
            Assert.That(paid.RuleSourceIdUsed, Does.Contain(".v2."));
            var original = h.Service.CanonicalSession.GetCurrentBytes();
            var item = h.Current.validatedCanonicalSpatialState.Floors.Single().RoomContents.Assignments.Single();
            var session = h.Service.OpenDetachedFineForeground(
                File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json"),
                new[] { new FineDetachedForeground.Address(item.AssignmentId, new FineCell(0, 0), CardinalOrientation.Zero) }, automaticMovement: false);
            h.Wall.Seconds = 110;
            h.Wall.Fraction = 1;
            session.Observe();
            var token = session.Begin();
            Assert.That(session.Advance(token, 1), Is.True);
            Assert.That(session.PaidResearchUnits, Is.Zero);
            session.Abandon(token);
            token = session.Begin();
            Assert.That(session.Advance(token, 1), Is.True);
            session.Promote(token);
            Assert.That(session.ClosedThrough, Is.EqualTo(10000));
            Assert.That(session.PaidResearchUnits, Is.EqualTo(3000));
            Assert.That(h.Current.researchProgress.ProgressUnits, Is.Zero);
            Assert.That(session.VerifyReference(1, out _, out _, out _), Is.True);
            CollectionAssert.AreEqual(original, h.Service.CanonicalSession.GetCurrentBytes());
            CollectionAssert.AreEqual(original, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
        }

        [Test]
        public void ForegroundTrapPublishesConditionWithCheckpointAndRestoresAfterVacancy()
        {
            var h = new Harness(starterRoute: true, traps: true);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            var context = ResearchContext(h.F, h.Inputs);
            var owned = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(h.Service.CanonicalSession.GetCurrentBytes(), context);
            var plan = ActiveFloorRunSnapshot.Create(owned, h.F.Production, h.Inputs.Configuration,
                h.F.Profile.Canonical, h.Inputs.Loot, executionInputs: h.Current).Floors[0].MaterializePlan();
            var room = plan.RequiredRooms.Single();
            string assignment = null;
            foreach (var tile in IntraroomTraversal.Plan(room.Room, false).Path.Distinct())
            {
                var result = h.Service.ExecuteCanonicalMutation(h.Current, DetachedCanonicalMutationRequest.Place(
                    MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.ChillingSigilOptionId,
                    room.Room.RoomInstanceId, room.FloorInstanceId, tile));
                if (!result.IsSuccess) continue;
                assignment = result.Validation.State.Floors.Single().RoomContents.Assignments
                    .Single(row => row.CategoryId == MvpDungeonPlacementIds.TrapCategoryId).AssignmentId;
                break;
            }
            Assert.That(assignment, Is.Not.Null, "The authored room path has a legal reached trap tile");
            Assert.That(h.Current.trapApparatus.RefundBasis(assignment), Is.EqualTo(20));
            Assert.That(h.Current.trapApparatus.IsReady(assignment), Is.True);
            Assert.That(h.Service.CommitPhaseFiveBRun(h.Current, new RunSimulationService(h.Inputs.Configuration, h.Inputs.Loot),
                RunPostureResolver.BalancedId).IsSuccess, Is.False, "The manual path cannot bypass apparatus authorization");

            using var scope = new RootScope(h);
            bool observedActivation = false;
            for (int wall = 101; wall <= 330; wall++)
            {
                scope.Pulse(wall);
                if (!h.Current.trapApparatus.IsReady(assignment))
                {
                    observedActivation = true;
                    var durable = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(h.Service.CanonicalSession.GetCurrentBytes(), context);
                    Assert.That(durable.IsValid, Is.True, durable.Reason);
                    Assert.That(durable.TrapApparatus.IsReady(assignment), Is.False);
                    var profile = LivingDungeonContracts.Profile(durable.LivingDungeon, context.LivingDungeonProfiles);
                    var execution = LivingDungeonContracts.Restore(durable.LivingDungeon.Parties.Single(), profile);
                    try {
                        Assert.That(execution.TrapDecisions.Single(record => record.AssignmentId == assignment).Authorized, Is.True);
                    } finally { execution.Abandon(); }
                    Assert.That(durable.TrapApparatus.RefundBasis(assignment), Is.EqualTo(20));
                }
                else if (observedActivation)
                {
                    Assert.That(h.Current.livingDungeon.Parties, Is.Empty);
                    Assert.That(scope.Root.LatestTrapRestorationMana, Is.EqualTo(4));
                    Assert.That(h.Current.trapApparatus.RefundBasis(assignment), Is.EqualTo(20));
                    byte[] committed = h.Service.CanonicalSession.GetCurrentBytes();
                    var reopened = h.Service.LoadOrCreate("trap-restored", out var reason);
                    Assert.That(reopened, Is.Not.Null, reason);
                    Assert.That(reopened.trapApparatus.IsReady(assignment), Is.True);
                    CollectionAssert.AreEqual(committed, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
                    return;
                }
            }
            Assert.Fail("The floor should demonstrate both a committed activation and a later restoration");
        }

        [SetCulture("en-US")]
        [TestCase("baseline", null)]
        [TestCase("snare", MvpDungeonPlacementIds.SnareTrapOptionId)]
        [TestCase("spike", MvpDungeonPlacementIds.SpikeTrapOptionId)]
        [TestCase("sigil", MvpDungeonPlacementIds.ChillingSigilOptionId)]
        public void PhaseEightStarterEconomyMeasuresAcceptedForegroundSettlements(string name, string option)
        {
            var h = new Harness(starterRoute: true, traps: true);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            if (option != null) AcquireEconomyRoomTrap(h, option);
            MeasureTrapEconomy(h, name, startingWallet: 80, windowSeconds: 600, sampleSeconds: 5);
        }

        [Test]
        public void CrossDomainTrapMoveKeepsSpentIdentityAndWalletAcrossDraftRecovery()
        {
            var f = LivingDungeonTwoFloorTests.CreateAmendmentAOwnerFloorTwo(100, productionTrapRules: true);
            var h = new Harness(traps: true, preparedFixture: f);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            AcquireEconomyRoomTrap(h, MvpDungeonPlacementIds.SpikeTrapOptionId);
            var sourceFloor = h.Current.validatedCanonicalSpatialState.Floors.Single(floor => floor.FloorIndex == 0);
            var before = sourceFloor.RoomContents.Assignments.Single(row => row.CategoryId == MvpDungeonPlacementIds.TrapCategoryId);
            var destination = h.Current.validatedCanonicalSpatialState.Floors.Single(floor => floor.FloorIndex == 1);
            var completion = destination.Layout.Nodes.Single(node => node.Kind == FloorRouteNodeKind.Completion);
            var edge = destination.Layout.Edges.Single(link => link.DestinationNodeId == completion.NodeId);
            var tile = edge.AuthoredGeometry.Passage[0];
            using var scope = new RootScope(h);
            for (int wall = 101; wall <= 190 && h.Current.trapApparatus.IsReady(before.AssignmentId); wall++) scope.Pulse(wall);
            Assert.That(h.Current.trapApparatus.IsReady(before.AssignmentId), Is.False);
            Assert.That(h.Current.trapApparatus.RefundBasis(before.AssignmentId), Is.EqualTo(20));
            double wallet = h.Current.structureRuntime.ManaReserve;
            var checkpoint = h.Current.livingDungeon.Parties.Single().CheckpointIdentity;

            var draft = NewDraft();
            var move = new DungeonDraftCorridorTrap { Operation = CorridorTrapOperation.Move, FloorInstanceId = destination.FloorInstanceId,
                EdgeId = edge.EdgeId, AssignmentId = before.AssignmentId, Tile = new TileCoordinate(-100, -100) };
            var bytes = h.Service.CanonicalSession.GetCurrentBytes();
            Assert.That(h.Service.AcceptCorridorTrapDraft(h.Current, draft, move, out var invalid), Is.False);
            Assert.That(invalid, Is.EqualTo(CorridorContentMutationService.TileReason));
            Assert.That(draft.CommandCount, Is.Zero);
            CollectionAssert.AreEqual(bytes, f.FileSystem.ReadAllBytes(h.Service.SavePath));
            move.Tile = tile;
            Assert.That(h.Service.AcceptCorridorTrapDraft(h.Current, draft, move, out var reason), Is.True, reason);
            TransactionalRoomConstructionTests.Flush(draft);
            var store = h.Service.CreateDungeonDraftStore();
            draft = TransactionalDungeonDraft.Recover(store.Read(), h.Current.validatedCanonicalSpatialState,
                h.Service.DungeonDraftContext, store, out reason);
            Assert.That(draft, Is.Not.Null, reason);
            var quote = h.Service.PreviewDungeonDraft(h.Current, draft);
            Assert.That(quote.ContentAcquisitionCost, Is.Zero);
            Assert.That(quote.TrapRetirementCredit, Is.Zero);
            Assert.That(h.Service.CommitDungeonDraft(h.Current, draft).IsSuccess, Is.True);
            Assert.That(h.Current.corridorContent.Assignments.Single().AssignmentId, Is.EqualTo(before.AssignmentId));
            Assert.That(h.Current.livingDungeon.Parties.Single().CheckpointIdentity, Is.EqualTo(checkpoint));
            var captured = TrapApparatusState.Deployed(sourceFloorState(), new CorridorContentAuthority()).Single();
            Assert.That(h.Current.trapApparatus.Authorize(captured, h.Current.validatedCanonicalSpatialState, h.Current.corridorContent),
                Is.EqualTo(TrapAuthorization.Moved));
            VerifyUnreadyAndWallet();

            draft = NewDraft();
            var returnMove = new DungeonDraftCorridorTrap { Operation = CorridorTrapOperation.MoveToRoom, FloorInstanceId = sourceFloor.FloorInstanceId,
                EdgeId = before.RoomInstanceId, AssignmentId = before.AssignmentId,
                Tile = sourceFloor.RoomContents.Assignments.Single(row => row.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId).RoomLocalPosition };
            Assert.That(h.Service.AcceptCorridorTrapDraft(h.Current, draft, returnMove, out reason), Is.False);
            Assert.That(reason, Is.EqualTo(DetachedCanonicalSpatialMutation.PositionInvalidReason));
            Assert.That(draft.CommandCount, Is.Zero);
            returnMove.Tile = before.RoomLocalPosition;
            Assert.That(h.Service.AcceptCorridorTrapDraft(h.Current, draft, returnMove, out reason), Is.True, reason);
            TransactionalRoomConstructionTests.Flush(draft);
            Assert.That(h.Service.CommitDungeonDraft(h.Current, draft).IsSuccess, Is.True);
            Assert.That(h.Current.corridorContent.Assignments, Is.Empty);
            Assert.That(h.Current.validatedCanonicalSpatialState.Floors[0].RoomContents.Assignments
                .Single(row => row.AssignmentId == before.AssignmentId).OptionId, Is.EqualTo(before.OptionId));
            VerifyUnreadyAndWallet();
            var reopened = h.Service.LoadOrCreate("cross-domain-trap-reopen", out reason);
            Assert.That(reopened, Is.Not.Null, reason);
            Assert.That(reopened.trapApparatus.IsReady(before.AssignmentId), Is.False);
            Assert.That(reopened.trapApparatus.RefundBasis(before.AssignmentId), Is.EqualTo(20));
            Assert.That(reopened.structureRuntime.ManaReserve, Is.EqualTo(wallet));

            DetachedCanonicalSpatialSaveState sourceFloorState() => new DetachedCanonicalSpatialSaveState { Floors = new[] { sourceFloor } };
            TransactionalDungeonDraft NewDraft() => TransactionalDungeonDraft.Create(h.Current.validatedCanonicalSpatialState,
                h.Service.DungeonDraftContext, h.Service.CreateDungeonDraftStore());
            void VerifyUnreadyAndWallet()
            {
                Assert.That(h.Current.trapApparatus.IsReady(before.AssignmentId), Is.False);
                Assert.That(h.Current.trapApparatus.RefundBasis(before.AssignmentId), Is.EqualTo(20));
                Assert.That(h.Current.structureRuntime.ManaReserve, Is.EqualTo(wallet));
            }
        }

        [Test]
        public void PassiveManaRestoresSpentTrapAfterTemporaryFundingShortage()
        {
            var h = new Harness(starterRoute: true, traps: true);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            h.Service.ConfigureStructuralRemovalPolicy(h.F.RemovalPolicy);
            AcquireEconomyRoomTrap(h, MvpDungeonPlacementIds.ChillingSigilOptionId);
            var floor = h.Current.validatedCanonicalSpatialState.Floors.Single();
            var trap = floor.RoomContents.Assignments.Single(row => row.CategoryId == MvpDungeonPlacementIds.TrapCategoryId);
            var monster = floor.RoomContents.Assignments.Single(row => row.CategoryId == MvpDungeonPlacementIds.MonsterCategoryId);
            h.Current.structureRuntime.ManaReserve = 0;
            Assert.That(h.Service.Save(h.Current, SaveReason.StateChange), Is.True, "Test starts at an exact depleted but valid wallet.");
            var online = new CanonicalPassiveManaService(h.Inputs.Passive, h.Inputs.Economy, new FormulaEngine(),
                h.F.Profile.Canonical.Spatial, h.Inputs.Bootstrap.tickSeconds);
            double passive = 0, recovery = 0, trapDebit = 0, active = 0;
            int firstVacant = 0;
            int nextVisit = 0;
            for (int wall = 100; wall <= 330; wall++)
            {
                h.Wall.Seconds = wall;
                var write = h.Service.AdvanceForeground(h.Current, h.Time.CaptureForegroundObservation(h.Service.CanonicalSession),
                    h.Inputs.Bootstrap.tickSeconds, (candidate, tick) =>
                    {
                        var award = online.ApplyTick(candidate, h.Inputs.Configuration, tick);
                        Assert.That(award.Applied, Is.True);
                        passive += award.AwardedMana;
                    });
                Assert.That(write.IsSuccess, Is.True, write.Reason);
                recovery += write.RecoveryManaSpent;
                trapDebit += write.TrapRestorationManaSpent;
                if (firstVacant == 0 && !h.Current.trapApparatus.IsReady(trap.AssignmentId) && h.Current.livingDungeon.Parties.Count == 0)
                {
                    firstVacant = wall;
                    Assert.That(write.TrapRestorationManaSpent, Is.Zero);
                    Assert.That(recovery, Is.Positive, "Monster recovery used available funds before the trap could be restored.");
                    double wallet = h.Current.structureRuntime.ManaReserve;
                    Assert.That(wallet - h.Service.ResearchProtectedReserve(h.Current), Is.LessThan(4));
                    active = h.Current.runHistory.RecentOutcomes.Sum(outcome => outcome.ActiveMana?.Credited ?? 0);
                    nextVisit = h.Current.runHistory.NextRunSequence;
                    var suspendTraffic = h.Service.ExecuteCanonicalMutation(h.Current,
                        DetachedCanonicalMutationRequest.Unassign(monster.AssignmentId, floor.FloorInstanceId));
                    Assert.That(suspendTraffic.IsSuccess, Is.True, suspendTraffic.Reason);
                    Assert.That(h.Current.structureRuntime.ManaReserve, Is.EqualTo(wallet));
                    Assert.That(h.Current.validatedCanonicalSpatialState.LifecycleAndOwnership.ReturnedContents
                        .Any(row => row.AssignmentId == monster.AssignmentId), Is.True);
                }
                if (firstVacant == 0 || !h.Current.trapApparatus.IsReady(trap.AssignmentId)) continue;
                Assert.That(wall, Is.GreaterThan(firstVacant));
                Assert.That(h.Current.runHistory.NextRunSequence, Is.EqualTo(nextVisit));
                Assert.That(trapDebit, Is.EqualTo(4));
                Assert.That(h.Current.structureRuntime.ManaReserve, Is.EqualTo(active + passive - recovery - trapDebit).Within(1e-8));
                var durable = h.Service.CanonicalSession.GetCurrentBytes();
                var reopened = h.Service.LoadOrCreate("traps-restored-from-passive", out var reason);
                Assert.That(reopened, Is.Not.Null, reason);
                Assert.That(reopened.trapApparatus.IsReady(trap.AssignmentId), Is.True);
                CollectionAssert.AreEqual(durable, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
                return;
            }
            Assert.Fail("Vacating the floor and allowing normal passive generation must fund a later restoration.");
        }

        [TestCase(CanonicalSaveSchemaVersions.IndependentResearchSlotsIntroduction)]
        [TestCase(CanonicalSaveSchemaVersions.ActiveExpeditionEconomyIntroduction)]
        public void HistoricalUnprovenTrapRemainsUnprovenThroughCrossDomainMove(int sourceSchema)
        {
            var f = LivingDungeonTwoFloorTests.CreateAmendmentAOwnerFloorTwo(100);
            PhaseSixA4Tests.AddContent(f, 1, MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SnareTrapOptionId);
            var floor = f.State.Floors.Single(value => value.FloorIndex == 1);
            var original = floor.RoomContents.Assignments.Single(row => row.CategoryId == MvpDungeonPlacementIds.TrapCategoryId);
            string legacy = Encoding.UTF8.GetString(f.Session.GetCurrentBytes()).Replace(
                "\"schemaVersion\":" + CanonicalSaveSchemaVersions.TrapApparatusIntroduction + ",",
                "\"schemaVersion\":" + sourceSchema + ",");
            int start = legacy.IndexOf(",\"trapApparatus\":", StringComparison.Ordinal);
            int end = legacy.IndexOf(",\"timeProvenance\":", start, StringComparison.Ordinal);
            Assert.That(end, Is.GreaterThan(start));
            // These predecessor schemas have the assignment and no historical payment ledger.
            legacy = legacy.Remove(start, end - start);
            if (sourceSchema == CanonicalSaveSchemaVersions.ActiveExpeditionEconomyIntroduction)
            {
                var legacyBinding = f.Runtime.timeProvenance.RecoveryContextSha256;
                Assert.That(legacy, Does.Contain("\"RecoveryContextSha256\":\"" + legacyBinding + "\""));
                legacy = legacy.Replace("\"RecoveryContextSha256\":\"" + legacyBinding + "\"",
                    "\"RecoveryContextSha256\":\"" + WithActiveMana(f).Identity.Digest + "\"");
            }
            f.FileSystem.Seed(f.ActivePath, Encoding.UTF8.GetBytes(legacy));
            var h = new Harness(traps: true, preparedFixture: f);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            Assert.That(h.Current.trapApparatus.RefundBasis(original.AssignmentId), Is.Zero);
            var exit = floor.Layout.Nodes.Single(node => node.Kind == FloorRouteNodeKind.Completion);
            var edge = floor.Layout.Edges.Single(link => link.DestinationNodeId == exit.NodeId);
            var draft = TransactionalDungeonDraft.Create(h.Current.validatedCanonicalSpatialState, h.Service.DungeonDraftContext,
                h.Service.CreateDungeonDraftStore());
            Assert.That(h.Service.AcceptCorridorTrapDraft(h.Current, draft, new DungeonDraftCorridorTrap
            {
                Operation = CorridorTrapOperation.Move, FloorInstanceId = floor.FloorInstanceId, EdgeId = edge.EdgeId,
                AssignmentId = original.AssignmentId, Tile = edge.AuthoredGeometry.Passage[0]
            }, out string reason), Is.True, reason);
            TransactionalRoomConstructionTests.Flush(draft);
            double wallet = h.Current.structureRuntime.ManaReserve;
            var committed = h.Service.CommitDungeonDraft(h.Current, draft);
            Assert.That(committed.IsSuccess, Is.True, committed.Reason);
            Assert.That(h.Current.trapApparatus.RefundBasis(original.AssignmentId), Is.Zero);
            Assert.That(h.Current.trapApparatus.IsReady(original.AssignmentId), Is.True);
            Assert.That(h.Current.structureRuntime.ManaReserve, Is.EqualTo(wallet));
            var moved = h.Current.corridorContent.Assignments.Single();
            Assert.That(moved.AssignmentId, Is.EqualTo(original.AssignmentId));
            Assert.That(moved.OptionId, Is.EqualTo(original.OptionId));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OverlappingForegroundCaptureUsesLiveApparatusAfterVacancy(bool funded)
        {
            var f = LivingDungeonTwoFloorTests.CreateAmendmentAOwnerFloorTwo(100, productionTrapRules: true);
            var h = new Harness(traps: true, preparedFixture: f);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            var floor = h.Current.validatedCanonicalSpatialState.Floors.Single(value => value.FloorIndex == 1);
            var entrance = floor.Layout.Nodes.Single(node => node.Kind == FloorRouteNodeKind.Entrance);
            var edge = floor.Layout.Edges.Single(link => link.SourceNodeId == entrance.NodeId);
            var placed = h.Service.ExecuteCanonicalMutation(h.Current, DetachedCanonicalMutationRequest.PlaceCorridor(
                MvpDungeonPlacementIds.TrapCategoryId, MvpDungeonPlacementIds.SpikeTrapOptionId,
                floor.FloorInstanceId, edge.EdgeId, edge.AuthoredGeometry.Passage[0]));
            Assert.That(placed.IsSuccess, Is.True, placed.Reason);
            string assignment = h.Current.corridorContent.Assignments.Single().AssignmentId;
            h.Current.structureRuntime.ManaReserve = 300;
            Assert.That(h.Service.Save(h.Current, SaveReason.StateChange), Is.True);
            var online = new CanonicalPassiveManaService(h.Inputs.Passive, h.Inputs.Economy, new FormulaEngine(),
                f.Profile.Canonical.Spatial, h.Inputs.Bootstrap.tickSeconds);
            var context = ResearchContext(f, h.Inputs);
            var seen = new HashSet<int>();
            var overlapping = new HashSet<string>(StringComparer.Ordinal);
            double restorationWhileOccupied = 0;
            int priorNextVisit = h.Current.runHistory.NextRunSequence;
            bool clearedWallet = false, injected = false;
            void Passive(SaveData candidate, long tick) => online.ApplyTick(candidate, h.Inputs.Configuration, tick);
            for (int wall = 100; wall <= 400; wall++)
            {
                h.Wall.Seconds = wall;
                var cut = h.Time.CaptureForegroundObservation(h.Service.CanonicalSession);
                var prior = h.Current;
                if (funded && !injected && prior.trapApparatus.IsReady(assignment) &&
                    prior.livingDungeon.Parties.Count > 0 && overlapping.Count > 0)
                {
                    var activeProfile = LivingDungeonContracts.Profile(prior.livingDungeon, context.LivingDungeonProfiles);
                    foreach (var party in prior.livingDungeon.Parties.Where(row => overlapping.Contains("run-" + row.Sequence)))
                    {
                        var execution = LivingDungeonContracts.Restore(party, activeProfile);
                        try
                        {
                            var due = execution.NextDueTime();
                            if (!due.HasValue || party.AdmittedAt + due.Value > cut.CapturedThrough ||
                                execution.AnnouncedTrap?.AssignmentId != assignment) continue;
                            var before = h.Service.CanonicalSession.GetCurrentBytes();
                            f.FileSystem.EnableTargetedFailure(Faults.OperationType.Write,
                                paths => paths[0].EndsWith(".candidate", StringComparison.Ordinal), 1, false);
                            try
                            {
                                var failed = h.Service.AdvanceForeground(prior, cut, h.Inputs.Bootstrap.tickSeconds, Passive);
                                Assert.That(failed.Reason, Is.EqualTo(DetachedCanonicalWriteAuthority.AtomicSaveFailedReason));
                                CollectionAssert.AreEqual(before, f.FileSystem.ReadAllBytes(h.Service.SavePath));
                                Assert.That(h.Current, Is.SameAs(prior));
                                Assert.That(h.Current.trapApparatus.IsReady(assignment), Is.True);
                            }
                            finally { f.FileSystem.DisableFailure(); }
                            cut = h.Time.CaptureForegroundObservation(h.Service.CanonicalSession);
                            injected = true;
                            break;
                        }
                        finally { execution.Abandon(); }
                    }
                }
                var write = h.Service.AdvanceForeground(h.Current, cut, h.Inputs.Bootstrap.tickSeconds, Passive);
                Assert.That(write.IsSuccess, Is.True, write.Reason);
                var living = h.Current.livingDungeon;
                if (living.Parties.Count == 2 && h.Current.runHistory.NextRunSequence > priorNextVisit &&
                    !h.Current.trapApparatus.IsReady(assignment))
                {
                    var profile = LivingDungeonContracts.Profile(living, context.LivingDungeonProfiles);
                    var first = LivingDungeonContracts.Restore(living.Parties[0], profile);
                    var second = LivingDungeonContracts.Restore(living.Parties[1], profile);
                    try
                    {
                        if (first.OccupiedFloor == floor.FloorInstanceId && first.TrapDecisions.Any(decision =>
                            decision.AssignmentId == assignment && decision.Authorized) && second.Snapshot.TrapCandidate(assignment) != null &&
                            second.TrapDecisions.All(decision => decision.AssignmentId != assignment))
                        {
                            overlapping.Add(second.Party.RunId);
                            if (!funded && !clearedWallet)
                            {
                                // Both real visits were admitted on the shared starting
                                // economy. Deplete their live wallet only at the exact
                                // overlap, before either party can vacate the floor.
                                var depleted = h.Service.SetQaMana(h.Current, false);
                                Assert.That(depleted.IsSuccess, Is.True, depleted.Reason);
                                Assert.That(h.Current.structureRuntime.ManaReserve, Is.Zero);
                                clearedWallet = true;
                            }
                        }
                    }
                    finally { first.Abandon(); second.Abandon(); }
                }
                priorNextVisit = h.Current.runHistory.NextRunSequence;
                if (living.Parties.Count > 0 && overlapping.Any(id => living.Parties.Any(p => "run-" + p.Sequence == id)))
                    restorationWhileOccupied += write.TrapRestorationManaSpent;
                if (overlapping.Count == 0) continue;
                var replayProfile = LivingDungeonContracts.Profile(living, context.LivingDungeonProfiles);
                foreach (var party in living.Parties.Where(p => !seen.Contains(p.Sequence) && overlapping.Contains("run-" + p.Sequence)))
                {
                    var execution = LivingDungeonContracts.Restore(party, replayProfile);
                    try
                    {
                        var decisions = execution.TrapDecisions.Where(decision => decision.AssignmentId == assignment).ToArray();
                        if (decisions.Length == 0) continue;
                        Assert.That(decisions, Has.Length.EqualTo(1));
                        seen.Add(party.Sequence);
                        if (decisions[0].Authorized != funded) continue;
                        Assert.That(decisions[0].ReasonCode, Is.EqualTo(funded ? "run.trap.activated" : "run.trap.unready"));
                        Assert.That(h.Current.trapApparatus.IsReady(assignment), Is.False);
                        if (funded)
                        {
                            Assert.That(restorationWhileOccupied, Is.GreaterThanOrEqualTo(4));
                            Assert.That(injected, Is.True, "The exact-prefix activation was retried after a proven write rollback.");
                        }
                        else Assert.That(clearedWallet, Is.True);
                        var bytes = h.Service.CanonicalSession.GetCurrentBytes();
                        var durable = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(bytes, context);
                        Assert.That(durable.IsValid, Is.True, durable.Reason);
                        Assert.That(durable.TrapApparatus.IsReady(assignment), Is.False);
                        var persistedParty = durable.LivingDungeon.Parties.Single(record => record.Sequence == party.Sequence);
                        CollectionAssert.AreEqual(party.Checkpoint, persistedParty.Checkpoint);
                        CollectionAssert.AreEqual(bytes, f.FileSystem.ReadAllBytes(h.Service.SavePath));
                        return;
                    }
                    finally { execution.Abandon(); }
                }
            }
            Assert.Fail($"A later visit must reach the captured apparatus. Overlapping captures: {overlapping.Count}, reached: {seen.Count}.");
        }

        [SetCulture("en-US")]
        [TestCase("deep-baseline")]
        [TestCase("deep-entry-spike")]
        [TestCase("deep-mixed-capacity-ii")]
        public void PhaseEightTwoFloorEconomyComparesTheSameResearchedRoute(string group)
        {
            var f = LivingDungeonTwoFloorTests.CreateAmendmentAOwnerFloorTwo(100, productionTrapRules: true);
            // Test-only completed progression for an otherwise shared, legal starting save.
            f.Runtime.completedResearch = new CompletedResearchState { ProjectIds = f.Runtime.completedResearch.ProjectIds
                .Concat(new[] { f.Configuration.MvpFirstSessionObjective.AnalysisResearchProjectId, CapacityI, CapacityII })
                .Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal).ToArray() };
            PhaseSixA4Tests.AddContent(f, 1, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.SkeletonOptionId);
            var h = new Harness(traps: true, preparedFixture: f);
            h.Start(); h.Accept(100); h.Accept(100); h.Accept(100);
            Assert.That(h.Inputs.TrapPermission(h.Current.completedResearch)?.MaximumSlots, Is.EqualTo(3));
            if (group != "deep-baseline")
            {
                var floor = h.Current.validatedCanonicalSpatialState.Floors.Single(value => value.FloorIndex == 1);
                var entrance = floor.Layout.Nodes.Single(node => node.Kind == FloorRouteNodeKind.Entrance);
                var inbound = floor.Layout.Edges.Single(edge => edge.SourceNodeId == entrance.NodeId);
                var completion = floor.Layout.Nodes.Single(node => node.Kind == FloorRouteNodeKind.Completion);
                var outbound = floor.Layout.Edges.Single(edge => edge.DestinationNodeId == completion.NodeId);
                var draft = TransactionalDungeonDraft.Create(h.Current.validatedCanonicalSpatialState, h.Service.DungeonDraftContext,
                    new FileDungeonDraftStore(h.Service.SavePath + ".editor-draft", f.FileSystem, f.Profile));
                const string spike = MvpDungeonPlacementIds.SpikeTrapOptionId;
                void Add(FloorRouteEdge edge, int tile, string option)
                {
                    Assert.That(h.Service.AcceptCorridorTrapDraft(h.Current, draft, new DungeonDraftCorridorTrap
                    {
                        Operation = CorridorTrapOperation.Add, FloorInstanceId = floor.FloorInstanceId, EdgeId = edge.EdgeId,
                        Tile = edge.AuthoredGeometry.Passage[tile], OptionId = option
                    }, out var reason), Is.True, reason);
                    TransactionalRoomConstructionTests.Flush(draft);
                }
                Add(inbound, 0, spike);
                if (group == "deep-mixed-capacity-ii")
                {
                    Assert.That(outbound.AuthoredGeometry.Passage.Length, Is.EqualTo(6));
                    Add(outbound, 0, spike);
                    Add(outbound, 2, MvpDungeonPlacementIds.ChillingSigilOptionId);
                    Add(outbound, 5, spike);
                }
                var purchase = new GateEvaluationInput(RestrictedActionType.Purchase, true, false);
                var committed = h.Service.CommitDungeonDraft(h.Current, draft, purchase);
                Assert.That(committed.IsSuccess, Is.True, committed.Reason);
                if (group == "deep-mixed-capacity-ii") AcquireEconomyRoomTrap(h, MvpDungeonPlacementIds.SnareTrapOptionId);
            }
            MeasureTrapEconomy(h, group, startingWallet: 300, windowSeconds: 600, sampleSeconds: 5);
        }

        private static void AcquireEconomyRoomTrap(Harness h, string option)
        {
            var start = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(h.Service.CanonicalSession.GetCurrentBytes(),
                ResearchContext(h.F, h.Inputs));
            Assert.That(start.IsValid, Is.True, start.Reason);
            var route = ActiveFloorRunSnapshot.Create(start, h.F.Production, h.Inputs.Configuration, h.F.Profile.Canonical,
                h.Inputs.Loot, executionInputs: h.Current).Floors[0].MaterializePlan();
            var room = route.RequiredRooms.Single();
            foreach (var tile in IntraroomTraversal.Plan(room.Room, false).Path.Distinct())
            {
                var acquired = h.Service.ExecuteCanonicalMutation(h.Current, DetachedCanonicalMutationRequest.Place(
                    MvpDungeonPlacementIds.TrapCategoryId, option, room.Room.RoomInstanceId, room.FloorInstanceId, tile));
                if (acquired.IsSuccess) return;
            }
            Assert.Fail("The authored room traversal must offer a legal reached trap tile.");
        }

        private static void MeasureTrapEconomy(Harness h, string name, double startingWallet, int windowSeconds, int sampleSeconds)
        {
            var traps = TrapApparatusState.Deployed(h.Current.validatedCanonicalSpatialState, h.Current.corridorContent).ToArray();
            double acquisition = traps.Sum(trap => h.Current.trapApparatus.RefundBasis(trap.AssignmentId));
            // Normalize operating capital after purchasing. Acquisition is recorded separately.
            h.Current.structureRuntime.ManaReserve = startingWallet;
            Assert.That(h.Service.Save(h.Current, SaveReason.StateChange), Is.True);
            Assert.That(h.Current.livingDungeon.Parties, Is.Empty);
            int firstSequence = h.Current.runHistory.NextRunSequence;
            int tickSeconds = h.Inputs.Bootstrap.tickSeconds;
            var passive = new CanonicalPassiveManaService(h.Inputs.Passive, h.Inputs.Economy, new FormulaEngine(),
                h.F.Profile.Canonical.Spatial, tickSeconds);
            var outcomes = new Dictionary<string, RunOutcomeRecord>(StringComparer.Ordinal);
            double passivePotential = 0, passiveCredited = 0, restoration = 0, monsterRecovery = 0;
            int unreadySampleSeconds = 0, vacantUnreadySamples = 0;
            void PassiveTick(SaveData candidate, long tick)
            {
                var awarded = passive.ApplyTick(candidate, h.Inputs.Configuration, tick);
                Assert.That(awarded.Applied, Is.True, awarded.Rate.Error.ToString());
                passivePotential += awarded.PotentialMana;
                passiveCredited += awarded.AwardedMana;
            }

            for (int seconds = 0; seconds <= windowSeconds; seconds += sampleSeconds)
            {
                h.Wall.Seconds = 100 + seconds;
                var write = h.Service.AdvanceForeground(h.Current, h.Time.CaptureForegroundObservation(h.Service.CanonicalSession),
                    tickSeconds, PassiveTick);
                Assert.That(write.IsSuccess, Is.True, write.Reason);
                Assert.That(write.ForegroundAdmissionReason, Is.Null, write.ForegroundAdmissionReason);
                Assert.That(h.Current.livingDungeon.IsClosed, Is.True);
                restoration += write.TrapRestorationManaSpent;
                monsterRecovery += write.RecoveryManaSpent;
                foreach (var outcome in h.Current.runHistory.RecentOutcomes.Where(row => row.ActiveMana != null))
                    outcomes.TryAdd(outcome.RunId, outcome);
                if (seconds > 0)
                {
                    int unready = traps.Count(trap => !h.Current.trapApparatus.IsReady(trap.AssignmentId));
                    unreadySampleSeconds += unready * sampleSeconds;
                    if (h.Current.livingDungeon.Parties.Count == 0) vacantUnreadySamples += unready;
                }
            }
            var rows = outcomes.Values.ToArray();
            var activations = rows.SelectMany(outcome => outcome.PresentationSteps)
                .Where(step => step.Kind == RunStepKind.TrapTrigger).ToArray();
            double active = rows.Sum(outcome => outcome.ActiveMana.Credited);
            int started = h.Current.runHistory.NextRunSequence - firstSequence;
            Assert.That(started, Is.EqualTo(rows.Length + h.Current.livingDungeon.Parties.Count));
            Assert.That(rows.Length, Is.GreaterThanOrEqualTo(4));
            if (traps.Length != 0)
            {
                Assert.That(activations.Any(step => step.Encounter != null), Is.True);
                Assert.That(restoration, Is.Positive);
            }
            else Assert.That(activations, Is.Empty);
            double netRecurring = active - restoration - monsterRecovery;
            Assert.That(h.Current.structureRuntime.ManaReserve, Is.EqualTo(startingWallet + passiveCredited + netRecurring).Within(1e-7));
            TestContext.WriteLine(
                $"PHASE8-ECONOMY group={name} window={windowSeconds} wallet-start={startingWallet} wallet-end={h.Current.structureRuntime.ManaReserve:F6} " +
                $"run-sequence-start={firstSequence} admitted={started} settled={rows.Length} incomplete={h.Current.livingDungeon.Parties.Count} " +
                $"wipes={rows.Count(outcome => outcome.Party.IsWiped)} clears={rows.Count(outcome => outcome.FinalRouteOutcomeKey == RunSimulationService.RouteClearedKey)} " +
                $"retreats={rows.Count(outcome => !outcome.Party.IsWiped && outcome.FinalRouteOutcomeKey != RunSimulationService.RouteClearedKey)} " +
                $"deaths={rows.Sum(outcome => outcome.Party.Members.Count(member => !member.IsActive))} " +
                $"triggers={activations.Count(step => step.Encounter != null)} suppressed={activations.Count(step => step.Encounter == null)} " +
                $"deeper-runs={rows.Count(outcome => outcome.PresentationSteps.Any(step => step.Kind == RunStepKind.FloorTransfer))} " +
                $"zero-hp-triggers={activations.Count(step => step.Encounter?.Damage == 0)} " +
                $"trap-hp-lost={activations.Where(step => step.Encounter != null).Sum(step => step.Encounter.HealthBefore - step.Encounter.HealthAfter)} " +
                $"active-credited={active:F6} death-mana={rows.Sum(outcome => outcome.ActiveMana.DeathMana):F6} " +
                $"damage-mana={rows.Sum(outcome => outcome.ActiveMana.DamageMana):F6} " +
                $"passive-credited={passiveCredited:F6} passive-potential={passivePotential:F6} " +
                $"trap-restoration={restoration:F6} monster-recovery={monsterRecovery:F6} acquisition={acquisition:F6} " +
                $"sampled-unready-apparatus-seconds={unreadySampleSeconds} vacant-unready-samples={vacantUnreadySamples} net-recurring={netRecurring:F6}");
            foreach (var group in activations.GroupBy(step => step.TrapOptionId).OrderBy(group => group.Key, StringComparer.Ordinal))
                TestContext.WriteLine($"PHASE8-TRAP group={name} option={group.Key} triggers={group.Count(step => step.Encounter != null)} " +
                    $"suppressed={group.Count(step => step.Encounter == null)}");
        }

        [Test]
        public void ActiveManaUsesEliteLevelHeatAndStorageWithoutCountingIncomingDamage()
        {
            var h = new Harness(activeMana: true);
            var config = h.Inputs.Configuration;
            var phase = config.PhaseFiveB;
            var behavior = phase.Behaviors[0];
            var elite = new RunPartyMember(0, phase.Classes[0], behavior, 2, isElite: true);
            var regular = new RunPartyMember(1, phase.Classes[1], behavior, 1);
            var survivor = new RunPartyMember(2, phase.Classes[2], behavior, 3);
            var party = new RunParty("test-run", phase.PartyRuleSourceId, 0, new[] { elite, regular, survivor },
                new[] { behavior, behavior, behavior }, phase.IntelligenceBands[0]);
            elite.ApplyDamage(elite.CurrentHealth);
            regular.ApplyDamage(regular.CurrentHealth);
            string monster = CombatC0Kernel.MonsterId(party, "test-monster");
            var attacks = new[] {
                new CombatC0Event(party.RunId, "encounter", 0, 0, 1, "floor", "room",
                    CombatC0EventKind.Attack, CombatC0Reason.Legal, CombatC0Kernel.MemberId(party, 0), monster, before: 5, after: 1),
                new CombatC0Event(party.RunId, "encounter", 1, 1, 1, "floor", "room",
                    CombatC0EventKind.Attack, CombatC0Reason.Legal, monster, CombatC0Kernel.MemberId(party, 0), before: 8)
            };
            var outcome = new RunOutcomeRecord { RunId = party.RunId, Party = party, CombatEvents = attacks,
                CombatExecutable = MonsterRecoveryRules.Executable,
                CombatMonsters = new[] { new CombatC0MonsterState(
                    new CombatC0MonsterPlacement("test-monster", "test-option", "floor", "room", 0), 5, 1) } };
            h.Current.structureRuntime.Heat = config.HeatConcernMinimum;
            h.Current.structureRuntime.ManaReserve = h.Inputs.Economy.ManaCapacity - 1;
            var earned = h.Inputs.ActiveMana.Stage(h.Current, outcome, config, h.Inputs.Passive, h.Inputs.Economy);
            Assert.That(earned.DeathMana, Is.EqualTo(30 * 0.85).Within(1e-9));
            Assert.That(earned.DamageMana, Is.EqualTo(4 * 0.15 * 2.5 * 0.85).Within(1e-9));
            Assert.That(earned.Credited, Is.EqualTo(1));
            Assert.That(h.Current.structureRuntime.ManaReserve, Is.EqualTo(h.Inputs.Economy.ManaCapacity));
            Assert.Throws<InvalidOperationException>(() => h.Inputs.ActiveMana.Stage(h.Current, outcome, config, h.Inputs.Passive, h.Inputs.Economy));
        }

        [Test]
        public void GeneralAndBlueprintResearchOccupyAndReleaseIndependentDurableSlots()
        {
            var h = PreparePaidStart(native: true, projectCatalog: true);
            using var scope = new RootScope(h);
            scope.Pulse(107);
            var root = scope.Root;
            double initial = root.Save.structureRuntime.ManaReserve;
            Assert.That(root.StartProductionResearch("research.project.unknown").Succeeded, Is.False);
            Assert.That(root.StartProductionResearch(CapacityI).Succeeded, Is.False);
            Assert.That(root.StartConfiguredPaidResearch().Succeeded, Is.True);
            Assert.That(root.StartProductionResearch(TestBlueprintId).Succeeded, Is.True);
            Assert.That(root.StartProductionResearch(TestBlueprintId).Succeeded, Is.False);
            Assert.That(root.Save.structureRuntime.ManaReserve, Is.EqualTo(initial - 15));
            Assert.That(root.Save.researchProgress.StartClosedThrough, Is.EqualTo(7000));
            Assert.That(root.Save.researchBlueprint.Progress.StartClosedThrough, Is.EqualTo(7000));

            var both = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(
                h.Service.CanonicalSession.GetCurrentBytes(), ResearchContext(h.F, h.Inputs));
            Assert.That(CanonicalMvpRouteProjection.TryPublishValidated(both, h.F.Production, out var reloaded, out _), Is.True);
            Assert.That(reloaded.researchPending.ProjectId, Is.EqualTo(root.Save.researchPending.ProjectId));
            Assert.That(reloaded.researchBlueprint.Pending.ProjectId, Is.EqualTo(TestBlueprintId));

            scope.Pulse(200);
            Assert.That(root.Save.researchProgress.ProgressUnits, Is.EqualTo(93000));
            Assert.That(root.Save.researchBlueprint.Progress.CompletionPending, Is.True);
            Assert.That(root.StartProductionResearch(TestBlueprintId).Succeeded, Is.False);
            Assert.That(root.ClaimProductionResearch(TestBlueprintId).Succeeded, Is.True);
            Assert.That(root.ClaimProductionResearch(TestBlueprintId).Succeeded, Is.False);
            Assert.That(root.Save.researchBlueprint, Is.Null);
            Assert.That(root.Save.researchProgress.ProgressUnits, Is.EqualTo(93000));
            Assert.That(root.StartProductionResearch(CapacityI).Succeeded, Is.False);

            scope.Pulse(230);
            Assert.That(root.StartProductionResearch(CapacityI).Succeeded, Is.False, "Claim Analysis first.");
            Assert.That(root.ClaimConfiguredPlayerResearch().Succeeded, Is.True);
            double available = root.Save.structureRuntime.ManaReserve;
            Assert.That(root.StartProductionResearch(CapacityI).Succeeded, Is.True);
            Assert.That(root.Save.structureRuntime.ManaReserve, Is.EqualTo(available - 25));
            scope.Pulse(530);
            var reopened = h.Service.LoadOrCreate("phase8-independent-research", out string reason);
            Assert.That(reopened, Is.Not.Null, reason);
            Assert.That(reopened.researchProgress.CompletionPending, Is.True);
            Assert.That(reopened.researchProgress.ProjectId, Is.EqualTo(CapacityI));
            Assert.That(reopened.researchBlueprint, Is.Null);
            Assert.That(h.Inputs.ResearchProjects.CorridorTrapCapacity(6, reopened.completedResearch), Is.EqualTo(1));
            Assert.That(root.StartProductionResearch(CapacityII).Succeeded, Is.False, "Claim Capacity I first.");
            Assert.That(root.ClaimProductionResearch(CapacityI).Succeeded, Is.True);
            Assert.That(h.Inputs.ResearchProjects.CorridorTrapCapacity(6, root.Save.completedResearch), Is.EqualTo(2));
        }

        [Test]
        public void SchemaNineteenPaidResearchUpgradesWithoutRepinningOrCreditingAbsence()
        {
            var h = PreparePaidStart(native: true);
            using var scope = new RootScope(h);
            scope.Pulse(107);
            Assert.That(scope.Root.StartConfiguredPaidResearch().Succeeded, Is.True);
            scope.Pulse(110);
            var predecessor = scope.Root.Save;
            string modern = Encoding.UTF8.GetString(h.Service.CanonicalSession.GetCurrentBytes());
            string currentHeader = "\"schemaVersion\":" + CanonicalSaveSchemaVersions.TrapApparatusIntroduction + ",";
            string historical = modern.Replace(currentHeader, "\"schemaVersion\":19,")
                .Replace(",\"trapApparatus\":[]", string.Empty)
                .Replace(",\"researchBlueprint\":null", "");
            Assert.That(historical, Is.Not.EqualTo(modern));
            h.F.FileSystem.Seed(h.Service.SavePath, Encoding.UTF8.GetBytes(historical));

            var reopened = h.Service.LoadOrCreate("phase8-schema-upgrade", out string reason);
            Assert.That(reopened, Is.Not.Null, reason);
            Assert.That(reopened.researchBlueprint, Is.Null);
            Assert.That(reopened.researchProgress.RuleSourceIdUsed, Is.EqualTo(predecessor.researchProgress.RuleSourceIdUsed));
            Assert.That(reopened.researchProgress.StartClosedThrough, Is.EqualTo(7000));
            Assert.That(reopened.researchProgress.ProgressUnits, Is.EqualTo(3000));
            Assert.That(reopened.researchProgress.UsesOfflineTiming, Is.False);
            Assert.That(reopened.structureRuntime.ManaReserve, Is.EqualTo(predecessor.structureRuntime.ManaReserve));
            CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(historical.Replace("\"schemaVersion\":19,", currentHeader)
                    .Replace(",\"timeProvenance\":", ",\"trapApparatus\":[],\"timeProvenance\":")),
                h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
        }

        [Test]
        public void CorridorCapacityUsesSequentialClaimsAndPhysicalLength()
        {
            var inputs = CatalogBundle(Fixture.Create(null));
            var catalog = inputs.ResearchProjects;
            string analysis = inputs.Configuration.MvpFirstSessionObjective.AnalysisResearchProjectId;
            int[][] capacities = { new[] { 1, 1, 1, 1, 1, 1 }, new[] { 1, 1, 2, 2, 2, 2 },
                new[] { 1, 1, 2, 2, 3, 3 } };
            string[] all = { analysis, CapacityI, CapacityII };
            for (int tier = 0; tier < capacities.Length; tier++)
            {
                var completed = new CompletedResearchState { ProjectIds = all.Take(tier + 1).ToArray() };
                for (int length = 1; length <= 6; length++)
                    Assert.That(catalog.CorridorTrapCapacity(length, completed), Is.EqualTo(capacities[tier][length - 1]));
            }
            var nonsequential = new CompletedResearchState { ProjectIds = new[] { analysis, CapacityII } };
            Assert.That(catalog.CorridorTrapCapacity(6, nonsequential), Is.EqualTo(1));
            string bad = File.ReadAllText("Assets/_Project/Resources/research_projects.json").Replace(
                "\"tilesPerPotentialTrapSlot\": 2", "\"tilesPerPotentialTrapSlot\": 0");
            Assert.Throws<ArgumentException>(() => new ResearchProjectCatalog(Encoding.UTF8.GetBytes(bad),
                inputs.ResearchTiming, Fixture.Create(null).Profile.Canonical.Serialized));
        }

        [Test]
        public void PaidStartClosesPartialTickAndReopensUnderOriginalRule()
        {
            var h = PreparePaidStart(native: true);
            Assert.That(h.Service.LastLoadCreatedNative, Is.True);
            byte[] productionProfiles = File.ReadAllBytes(SpatialLayoutCompatibilityProfiles.ProductionPath);
            CollectionAssert.AreEqual(productionProfiles, h.Inputs.Identity.GetInput(9));
            CollectionAssert.AreEqual(productionProfiles, h.Inputs.Compatibility.CanonicalBytes);
            var invalidRegistration = h.Inputs.Compatibility.Value;
            invalidRegistration.ContractSelections.Single(item =>
                item.TargetSchemaVersion == CanonicalSaveSchemaVersions.AtomicRecoveryIntroduction)
                .TargetSchemaVersion = CanonicalSaveSchemaVersions.ResearchTimingIntroduction;
            Assert.That(CompatibilityReleasePolicy.IsAuthorized(invalidRegistration), Is.False);
            using var scope = new RootScope(h);
            scope.Pulse(107);
            double before = scope.Root.Save.structureRuntime.ManaReserve;
            var start = scope.Root.StartConfiguredPaidResearch();
            Assert.That(start.Succeeded, Is.True, start.FeedbackLocalizationKey);
            Assert.That(scope.Root.Save.structureRuntime.ManaReserve, Is.EqualTo(before - 10));
            string reference = scope.Root.Save.researchProgress.RuleSourceIdUsed;
            Assert.That(scope.Root.Save.researchProgress.StartClosedThrough, Is.EqualTo(7000));
            var startedBytes = h.F.FileSystem.ReadAllBytes(h.Service.SavePath);
            Assert.That(scope.Root.StartConfiguredPaidResearch().Succeeded, Is.False);
            CollectionAssert.AreEqual(startedBytes, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));

            long DisplaySeconds() => PlayerResearchStatusTextPresenter.DisplayElapsedSeconds(
                scope.Root.Save.researchProgress, 1000, 120, scope.Root.ReadResearchPresentationHorizon());
            Assert.That(DisplaySeconds(), Is.Zero);
            h.Wall.Seconds = 108;
            Assert.That(DisplaySeconds(), Is.EqualTo(1));
            h.Wall.Seconds = 109;
            Assert.That(DisplaySeconds(), Is.EqualTo(2));
            h.Wall.Seconds = 106;
            Assert.That(scope.Root.ReadResearchPresentationHorizon(), Is.Null);
            Assert.That(DisplaySeconds(), Is.Zero);
            CollectionAssert.AreEqual(startedBytes, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));

            scope.Pulse(110);
            Assert.That(scope.Root.Save.researchProgress.ProgressUnits, Is.EqualTo(3000));

            var changed = PaidBundle(h.F, updatedDefault: true);
            Assert.That(changed.Identity.Digest, Is.EqualTo(h.Inputs.Identity.Digest));
            var reopened = CreateService(h.F, changed, h.Time);
            var current = reopened.LoadOrCreate("paid-reopen", out string banner);
            Assert.That(current, Is.Not.Null, banner);
            Assert.That(current.researchProgress.RuleSourceIdUsed, Is.EqualTo(reference));
            Assert.That(current.researchProgress.ProgressUnits, Is.EqualTo(3000));
            scope.Rebind(reopened, h.Time, current);
            scope.Pulse(220);
            Assert.That(scope.Root.Save.researchProgress.ProgressUnits, Is.EqualTo(113000));
            Assert.That(scope.Root.Save.researchProgress.CompletionPending, Is.False);
            scope.Pulse(227);
            Assert.That(DisplaySeconds(), Is.EqualTo(120));
            Assert.That(PlayerResearchStatusTextPresenter.PresentCountdown(120, 120, key => key, null),
                Is.EqualTo(PlayerResearchStatusTextPresenter.AwaitingTickKey));
            Assert.That(scope.Root.ResolveProductionResearchState().CanClaimLocalMvp, Is.False);
            Assert.That(scope.Root.Save.researchProgress.CompletionPending, Is.False);
            scope.Pulse(230);
            Assert.That(scope.Root.Save.researchProgress.ProgressUnits, Is.EqualTo(120000));
            Assert.That(scope.Root.ClaimConfiguredPlayerResearch().Succeeded, Is.True);
            Assert.That(scope.Root.ClaimConfiguredPlayerResearch().Succeeded, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PaidStartPublicationRequiresExactDebitAndPendingProof(bool uncertain)
        {
            var h = PreparePaidStart();
            using var scope = new RootScope(h);
            scope.Pulse(107);
            var fs = new ObservedFileSystem(h.F.FileSystem);
            var service = CreateService(h.F, h.Inputs, h.Time, fs);
            var current = service.LoadOrCreate("paid-start-fault", out var reason);
            Assert.That(current, Is.Not.Null, reason);
            scope.Rebind(service, h.Time, current);
            h.Time.AttachSave(current);
            var before = service.CanonicalSession.GetCurrentBytes();
            double wallet = current.structureRuntime.ManaReserve;
            if (uncertain) fs.InterruptReplacement = true;
            else h.F.FileSystem.EnableTargetedFailure(Faults.OperationType.Read,
                paths => paths[0] == service.SavePath, 3, false);

            var result = scope.Root.StartConfiguredPaidResearch();
            Assert.That(result.Succeeded || result.StateChanged || result.WouldChargeCosts, Is.False);
            Assert.That(result.PersistenceReason, Is.EqualTo(uncertain
                ? DetachedCanonicalWriteAuthority.RecoveryRequiredReason
                : DetachedCanonicalWriteAuthority.AtomicSaveFailedReason));
            Assert.That(scope.Root.Save.researchPending, Is.Null);
            Assert.That(scope.Root.Save.structureRuntime.ManaReserve, Is.EqualTo(wallet));
            CollectionAssert.AreEqual(before, service.CanonicalSession.GetCurrentBytes());
            fs.InterruptReplacement = false;
            h.F.FileSystem.DisableFailure();

            if (!uncertain) {
                CollectionAssert.AreEqual(before, fs.ReadAllBytes(service.SavePath));
                Assert.That(scope.Root.StartConfiguredPaidResearch().Succeeded, Is.True);
                Assert.That(scope.Root.Save.structureRuntime.ManaReserve, Is.EqualTo(wallet - 10));
                return;
            }

            var surviving = fs.ReadAllBytes(service.SavePath);
            Assert.That(surviving, Is.Not.EqualTo(before));
            int operations = h.F.FileSystem.Operations.Count();
            Assert.That(scope.Root.StartConfiguredPaidResearch().RecoveryRequired, Is.True);
            Assert.That(h.F.FileSystem.Operations.Count(), Is.EqualTo(operations));
            var proof = service.ResolveUncertainRecoveryPublication();
            Assert.That(proof.IsSuccess, Is.True, proof.Reason);
            CollectionAssert.AreEqual(surviving, proof.GetPersistedBytes());
            Assert.That(proof.RuntimeProjection.researchPending.ProjectId, Is.Not.Empty);
            Assert.That(proof.RuntimeProjection.researchProgress.StartClosedThrough, Is.EqualTo(7000));
            Assert.That(proof.RuntimeProjection.structureRuntime.ManaReserve, Is.EqualTo(wallet - 10));
            Assert.That(service.ResolveUncertainRecoveryPublication().IsSuccess, Is.False);
            CollectionAssert.AreEqual(surviving, fs.ReadAllBytes(service.SavePath));
        }

        [Test]
        public void PaidStartRequiresBarrierEnabledSelectionAndProtectedReserve()
        {
            var h = PreparePaidStart(starterRoute: true);
            using var scope = new RootScope(h);
            scope.Pulse(107);
            long reserve = h.Service.ResearchProtectedReserve(scope.Root.Save);
            Assert.That(reserve, Is.Positive);
            scope.Root.Save.structureRuntime.ManaReserve = reserve + 9;
            Assert.That(h.Service.Save(scope.Root.Save, SaveReason.StateChange), Is.True);
            var before = h.Service.CanonicalSession.GetCurrentBytes();
            var result = scope.Root.StartConfiguredPaidResearch();
            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.FeedbackLocalizationKey, Is.EqualTo("ui.player_research.insufficient_usable_mana"));
            Assert.That(scope.Root.Save.researchPending, Is.Null);
            CollectionAssert.AreEqual(before, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));

            var disabled = CreateService(h.F, PaidBundle(h.F, enabled: false), h.Time);
            var current = disabled.LoadOrCreate("disabled-selection", out var banner);
            Assert.That(current, Is.Not.Null, banner);
            scope.Rebind(disabled, h.Time, current);
            h.Time.AttachSave(current);
            var barrier = disabled.BeforeForegroundAction;
            disabled.BeforeForegroundAction = null;
            Assert.That(scope.Root.StartConfiguredPaidResearch().PersistenceReason, Is.EqualTo("living.foreground.boundary_pending"));
            disabled.BeforeForegroundAction = barrier;
            Assert.That(scope.Root.StartConfiguredPaidResearch().PersistenceReason, Is.EqualTo(ResearchTimingRules.Disabled));
            CollectionAssert.AreEqual(before, h.F.FileSystem.ReadAllBytes(disabled.SavePath));
        }

        [Test]
        public void FailedPaidTickLeavesClosureWalletAndProgressUnpublished()
        {
            var h = PreparePaidStart();
            using var scope = new RootScope(h);
            scope.Pulse(107);
            Assert.That(scope.Root.StartConfiguredPaidResearch().Succeeded, Is.True);
            var before = h.Service.CanonicalSession.GetCurrentBytes();
            var prior = scope.Root.Save;
            h.F.FileSystem.EnableTargetedFailure(Faults.OperationType.Write,
                paths => paths[0].EndsWith(".candidate", StringComparison.Ordinal), 1, false);
            h.Wall.Seconds = 110;
            var failed = h.Service.AdvanceForeground(prior, h.Time.CaptureForegroundObservation(h.Service.CanonicalSession),
                h.Inputs.Bootstrap.tickSeconds, scope.PassiveTick);
            Assert.That(failed.Reason, Is.EqualTo(DetachedCanonicalWriteAuthority.AtomicSaveFailedReason));
            Assert.That(h.F.FileSystem.FailedOperation, Is.Not.Null);
            Assert.That(scope.Root.Save, Is.SameAs(prior));
            Assert.That(prior.livingDungeon.Scheduler.ClosedThrough, Is.EqualTo(7000));
            Assert.That(prior.researchProgress.ProgressUnits, Is.Zero);
            CollectionAssert.AreEqual(before, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
            h.F.FileSystem.DisableFailure();
        }

        [Test]
        public void PaidCreditSurvivesOpportunityAndSettlementStagesWithoutChangingExpeditionResults()
        {
            (string History, string Monsters, double Wallet, long Closed) Play(bool paid)
            {
                var h = PreparePaidStart(starterRoute: true);
                using var scope = new RootScope(h);
                scope.Pulse(110);
                if (paid) {
                    Assert.That(scope.Root.StartConfiguredPaidResearch().Succeeded, Is.True);
                    Assert.That(scope.Root.Save.researchProgress.StartClosedThrough, Is.EqualTo(10000));
                    Assert.That(scope.Root.Save.researchProgress.ProgressUnits, Is.Zero);
                } else {
                    // Compare expedition outcomes at the same wallet after debit.
                    scope.Root.Save.structureRuntime.ManaReserve -= 10;
                    Assert.That(h.Service.Save(scope.Root.Save, SaveReason.StateChange), Is.True);
                }

                bool enabled = ForegroundQualificationMetrics.Enabled;
                bool detailed = ForegroundQualificationMetrics.DetailedEnabled;
                ForegroundQualificationMetrics.ResetDetailed();
                try {
                    ForegroundQualificationMetrics.Enabled = ForegroundQualificationMetrics.DetailedEnabled = true;
                    for (int wall = 120; wall <= 230; wall += 10) {
                        scope.Pulse(wall);
                        var save = scope.Root.Save;
                        Assert.That(save.livingDungeon.Scheduler.ClosedThrough, Is.EqualTo((wall - 100) * 1000L));
                        if (paid) {
                            Assert.That(save.researchProgress.ProgressUnits, Is.EqualTo((wall - 110) * 1000L));
                            Assert.That(save.researchProgress.CompletionPending, Is.EqualTo(wall == 230));
                        }
                    }
                    var origins = ForegroundQualificationMetrics.OriginCalls;
                    int stage = (int)ForegroundQualificationMetrics.Boundary.StagePreparation;
                    Assert.That(origins[stage, (int)ForegroundQualificationMetrics.Origin.Opportunity], Is.Positive);
                    Assert.That(origins[stage, (int)ForegroundQualificationMetrics.Origin.Settlement], Is.Positive);
                    var final = scope.Root.Save;
                    var writer = new ContractJsonWriter(h.F.Profile.Canonical.Serialized);
                    MonsterContinuity.Write(writer, final.monsterContinuity);
                    return (UnityEngine.JsonUtility.ToJson(final.runHistory), Encoding.UTF8.GetString(writer.Finish()),
                        final.structureRuntime.ManaReserve, final.livingDungeon.Scheduler.ClosedThrough);
                } finally {
                    ForegroundQualificationMetrics.Enabled = enabled;
                    ForegroundQualificationMetrics.DetailedEnabled = detailed;
                    ForegroundQualificationMetrics.ResetDetailed();
                }
            }

            Assert.That(Play(true), Is.EqualTo(Play(false)));
        }

        [Test]
        public void OriginalAndResidualAbsenceDoNotCreditAnUnfinishedPaidProject()
        {
            var h = PreparePaidStart();
            using var scope = new RootScope(h);
            scope.Pulse(107);
            Assert.That(scope.Root.StartConfiguredPaidResearch().Succeeded, Is.True);
            scope.Pulse(110);
            Assert.That(scope.Root.Save.researchProgress.ProgressUnits, Is.EqualTo(3000));
            string reference = scope.Root.Save.researchProgress.RuleSourceIdUsed;
            h.Wall.Seconds = 410;
            h.Start();
            h.Accept(410);
            Assert.That(h.Current.timeProvenance.Episode.Phase, Is.EqualTo(RecoveryEpisode.OriginalPending));
            h.Accept(414);
            Assert.That(h.Current.timeProvenance.Episode.Phase, Is.EqualTo(RecoveryEpisode.ResidualPending));
            h.Accept(420);
            Assert.That(h.Current.timeProvenance.Episode, Is.Null);
            Assert.That(h.Current.researchProgress.RuleSourceIdUsed, Is.EqualTo(reference));
            Assert.That(h.Current.researchProgress.ProgressUnits, Is.EqualTo(3000));
            Assert.That(h.Current.researchProgress.CompletionPending, Is.False);
            Assert.That(h.Current.livingDungeon.Scheduler.ClosedThrough, Is.EqualTo(10000));
            Assert.That(h.Current.timeProvenance.RecoveryContextSha256, Is.EqualTo(h.Inputs.Identity.Digest));
        }

        [Test]
        public void OfflinePaidResearchSettlesOriginalAndResidualOnceAndReopensReady()
        {
            var h = PreparePaidStart(offlineResearch: true);
            using var scope = new RootScope(h);
            scope.Pulse(107);
            Assert.That(scope.Root.StartConfiguredPaidResearch().Succeeded, Is.True);
            scope.Pulse(110);
            Assert.That(h.Current.researchProgress.ProgressUnits, Is.EqualTo(3000));
            Assert.That(h.Current.researchProgress.OfflineEligible100ns, Is.Zero);

            h.Wall.Seconds = 224;
            h.Start();
            h.Accept(224);
            Assert.That(h.Current.researchProgress.ProgressUnits, Is.EqualTo(3000), "Entry is not settlement.");
            h.Accept(226);
            Assert.That(h.Current.timeProvenance.Episode.Phase, Is.EqualTo(RecoveryEpisode.ResidualPending));
            Assert.That(h.Current.researchProgress.OfflineEligible100ns, Is.EqualTo(1140000000));
            Assert.That(h.Current.researchProgress.ProgressUnits, Is.EqualTo(117000));
            Assert.That(h.Current.researchProgress.CompletionPending, Is.False);
            h.Accept(227);
            Assert.That(h.Current.timeProvenance.Episode, Is.Null);
            Assert.That(h.Current.researchProgress.OfflineEligible100ns, Is.EqualTo(1170000000));
            Assert.That(h.Current.researchProgress.ProgressUnits, Is.EqualTo(120000));
            Assert.That(h.Current.researchProgress.CompletionPending, Is.True);
            Assert.That(h.Current.livingDungeon.Scheduler.ClosedThrough, Is.EqualTo(10000));

            byte[] committed = h.Service.CanonicalSession.GetCurrentBytes();
            var context = ResearchContext(h.F, h.Inputs);
            var reopened = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(committed, context);
            Assert.That(reopened.CurrentTargetValidated, Is.True);
            Assert.That(CanonicalMvpRouteProjection.TryPublishValidated(reopened, h.F.Production,
                out var restored, out _), Is.True);
            Assert.That(restored.researchProgress.CompletionPending, Is.True);
            Assert.That(restored.researchProgress.OfflineEligible100ns, Is.EqualTo(1170000000));

            h.Current.researchProgress.OfflineEligible100ns++;
            Assert.That(h.Service.Save(h.Current, SaveReason.StateChange), Is.False,
                "Ordinary writes must not rewrite accepted absence, even when the ready flag stays true.");
            CollectionAssert.AreEqual(committed, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
        }

        [Test]
        public void PaidWireValidationAndWritesRejectContradictionsAndActiveRebinding()
        {
            var h = PreparePaidStart();
            using var scope = new RootScope(h);
            scope.Pulse(107);
            var beforeStart = h.Service.CanonicalSession.GetCurrentBytes();
            string project = h.Inputs.Configuration.MvpFirstSessionObjective.AnalysisResearchProjectId;
            Assert.That(h.Inputs.ResearchTiming.Select(project, out var paidRule), Is.Null);
            scope.Root.Save.researchPending = new ResearchPendingState { SlotId = paidRule.SlotId, ProjectId = project };
            scope.Root.Save.researchProgress = new ResearchProgressState {
                SlotId = paidRule.SlotId, ProjectId = project, RuleSourceIdUsed = paidRule.Reference, StartClosedThrough = 7000
            };
            Assert.That(h.Service.Save(scope.Root.Save, SaveReason.StateChange), Is.False,
                "A direct save cannot start a project without the debit transaction");
            CollectionAssert.AreEqual(beforeStart, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
            scope.Root.Save.researchPending = null;
            scope.Root.Save.researchProgress = null;
            Assert.That(scope.Root.StartConfiguredPaidResearch().Succeeded, Is.True);
            var before = h.Service.CanonicalSession.GetCurrentBytes();
            string json = Encoding.UTF8.GetString(before);
            string reference = scope.Root.Save.researchProgress.RuleSourceIdUsed;
            var context = ResearchContext(h.F, h.Inputs);
            var mutations = new[] {
                (reference, reference.Replace(".v1", ".v9"), ResearchTimingRules.Missing),
                (reference, reference.Replace(".v1", ".v01"), ResearchTimingRules.Invalid),
                (reference, ReleaseKey + "." + new string('0', 64), ResearchTimingRules.Mismatch),
                ("\"StartClosedThrough\":7000", "\"StartClosedThrough\":7001", ResearchTimingRules.StateInvalid),
                ("\"StartClosedThrough\":7000", "\"StartClosedThrough\":7000.0", ResearchTimingRules.StateInvalid),
                (",\"StartClosedThrough\":7000", "", ResearchTimingRules.StateInvalid),
                ("\"ProgressUnits\":0", "\"ProgressUnits\":0.5", ResearchTimingRules.StateInvalid),
                ("\"ProgressUnits\":0", "\"ProgressUnits\":1", ResearchTimingRules.StateInvalid),
                ("\"ProgressUnits\":0", "\"ProgressUnits\":9007199254740992", ResearchTimingRules.StateInvalid),
                ("\"CompletionPending\":false", "\"CompletionPending\":true", ResearchTimingRules.StateInvalid)
            };
            foreach (var (oldValue, newValue, expected) in mutations) {
                string invalid = json.Replace(oldValue, newValue);
                Assert.That(invalid, Is.Not.EqualTo(json));
                Assert.That(DetachedCompleteSaveContract.ParseValidateAndRoundTrip(Encoding.UTF8.GetBytes(invalid), context).Reason,
                    Is.EqualTo(expected), newValue);
            }
            // A matching accumulator cannot legitimize a negative Start boundary.
            long closed = scope.Root.Save.livingDungeon.Scheduler.ClosedThrough;
            Assert.That(closed, Is.EqualTo(7000));
            Assert.That(paidRule.EarnedThrough(-1, closed, 10000), Is.EqualTo(1));
            var negativeStart = json.Replace("\"StartClosedThrough\":7000", "\"StartClosedThrough\":-1")
                .Replace("\"ProgressUnits\":0", "\"ProgressUnits\":1");
            Assert.That(negativeStart, Does.Contain("\"StartClosedThrough\":-1").And.Contain("\"ProgressUnits\":1"));
            Assert.That(DetachedCompleteSaveContract.ParseValidateAndRoundTrip(Encoding.UTF8.GetBytes(negativeStart), context).Reason,
                Is.EqualTo(ResearchTimingRules.StateInvalid));
            Assert.That(DetachedCompleteSaveContract.ParseValidateAndRoundTrip(before, ResearchContext(h.F, Bundle(h.F))).Reason,
                Is.EqualTo(ResearchTimingRules.Missing));

            // Each replacement is individually well-formed. Only predecessor
            // comparison can prevent rewriting these immutable paid terms.
            var current = scope.Root.Save;
            var updated = PaidBundle(h.F, updatedDefault: true);
            Assert.That(updated.ResearchTiming.Select(current.researchProgress.ProjectId, out var later), Is.Null);
            current.researchProgress.RuleSourceIdUsed = later.Reference;
            Assert.That(h.Service.Save(current, SaveReason.StateChange), Is.False);
            current.researchProgress.RuleSourceIdUsed = reference;
            current.researchProgress.StartClosedThrough = 6000;
            Assert.That(h.Service.Save(current, SaveReason.StateChange), Is.False);
            current.researchProgress.StartClosedThrough = 7000;
            var pending = current.researchPending;
            var progress = current.researchProgress;
            current.researchPending = null;
            current.researchProgress = null;
            Assert.That(h.Service.Save(current, SaveReason.StateChange), Is.False,
                "A direct save cannot clear the active project and allow another charge");
            current.researchPending = pending;
            current.researchProgress = progress;
            current.completedResearch = new CompletedResearchState { ProjectIds = new[] { current.researchProgress.ProjectId } };
            Assert.That(h.Service.Save(current, SaveReason.StateChange), Is.False);
            CollectionAssert.AreEqual(before, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
        }

        [Test]
        public void CurrentPaidRecordRetainsFullWidthIntegersAndNestedExtensions()
        {
            var h = PreparePaidStart();
            using var scope = new RootScope(h);
            scope.Pulse(107);
            Assert.That(scope.Root.StartConfiguredPaidResearch().Succeeded, Is.True);
            var existing = scope.Root.Save.researchProgress.RuleSourceIdUsed;
            string key = "research.timing." + new string('a', 32) + ".v2147483647";
            long seconds = ResearchTimingRule.MaximumExactUnits / h.Inputs.OneFloor.UnitsPerSecond;
            long earned = seconds * h.Inputs.OneFloor.UnitsPerSecond;
            const long start = 4611686018427387905;
            long closed = (start + earned + 9999) / 10000 * 10000;
            var archive = Encoding.UTF8.GetBytes(File.ReadAllText(ResearchRulePath)
                .Replace(ReleaseKey, key).Replace(":120", ":" + seconds));
            string reference = key + "." + SpatialContractSha256.Compute(archive);
            Assert.That(reference.Length, Is.EqualTo(125));
            string input = Encoding.UTF8.GetString(h.Service.CanonicalSession.GetCurrentBytes())
                .Replace(existing, reference)
                .Replace("\"AcceptedThrough\":7000", "\"AcceptedThrough\":" + closed)
                .Replace("\"ClosedThrough\":7000", "\"ClosedThrough\":" + closed)
                .Replace("\"ProgressUnits\":0", "\"ProgressUnits\":" + earned)
                .Replace("\"CompletionPending\":false", "\"CompletionPending\":true")
                .Replace("\"StartClosedThrough\":7000", "\"extension\":{\"n\":[null,1.00]},\"StartClosedThrough\":" + start);
            var inputs = WithResearchArchive(h.F, new[] { archive }, Array.Empty<string>());
            h.F.FileSystem.Seed(h.Service.SavePath, Encoding.UTF8.GetBytes(input));
            var reopened = CreateService(h.F, inputs, h.Time);
            var current = reopened.LoadOrCreate("paid-full-width", out var banner);
            Assert.That(current, Is.Not.Null, banner);
            Assert.That(current.researchProgress.StartClosedThrough, Is.EqualTo(start));
            Assert.That(current.researchProgress.ProgressUnits, Is.EqualTo((double)earned));
            Assert.That(current.researchProgress.CompletionPending, Is.True);
            Assert.That(reopened.Save(current, SaveReason.StateChange), Is.True);
            var roundTrip = reopened.CanonicalSession.GetCurrentBytes();
            Assert.That(Encoding.UTF8.GetString(roundTrip), Does.Contain(
                "\"extension\":{\"n\":[null,1.00]},\"StartClosedThrough\":" + start));
            Assert.That(Encoding.UTF8.GetString(roundTrip), Does.Contain("\"ProgressUnits\":" + earned));
            Assert.That(RawSavePayloadClassifier.TryValidateWorkload(roundTrip, h.F.Profile.Raw, out var reason), Is.True, reason);
        }

        [TestCase(CanonicalSaveSchemaVersions.AtomicRecoveryIntroduction)]
        [TestCase(CanonicalSaveSchemaVersions.ResearchTimingIntroduction)]
        public void ObsoleteSchemaRefusalPreservesOriginalBytes(int earlierSchema)
        {
            var h = new Harness();
            var obsolete = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(h.Service.CanonicalSession.GetCurrentBytes())
                .Replace("\"schemaVersion\":" + CanonicalSaveSchemaVersions.TrapApparatusIntroduction + ",",
                    "\"schemaVersion\":" + earlierSchema + ","));
            h.F.FileSystem.Seed(h.Service.SavePath, obsolete);
            var service = CreateService(h.F, h.Inputs, h.Time);
            Assert.That(service.LoadOrCreate("obsolete", out var banner), Is.Null);
            Assert.That(banner, Is.EqualTo("ui.save.obsolete_development_version"));
            CollectionAssert.AreEqual(obsolete, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
        }

        [Test] public void ReportingCombinesOnlyProvenFractionalSettlementsWithoutWritingDisplayState()
        {
            var h = new Harness(); h.Wall.Fraction = 1; h.Start(); h.Accept(100);
            Assert.That(h.Service.RecoveryReport.Closed, Is.False);
            h.Wall.Fraction = 3333334; var original = h.Step(101);
            Assert.That(original.IsSuccess, Is.True, original.Reason);
            Assert.That(original.RecoveryReceipt, Is.Not.Null);
            Assert.That(h.Service.RecoveryReport.Complete, Is.False);
            h.Wall.Fraction = 6666667; var residual = h.Step(102);
            Assert.That(residual.IsSuccess, Is.True, residual.Reason);
            var report = h.Service.RecoveryReport;
            Assert.That(report.Complete, Is.True);
            Assert.That(report.Eligible100ns, Is.EqualTo(original.RecoveryReceipt.Eligible100ns + residual.RecoveryReceipt.Eligible100ns));
            Assert.That(report.Awarded, Is.EqualTo(original.RecoveryReceipt.Awarded + residual.RecoveryReceipt.Awarded));
            Assert.That(report.Spent, Is.EqualTo(original.RecoveryManaSpent + residual.RecoveryManaSpent));
            Assert.That(report.ClosingWallet, Is.EqualTo(h.Current.structureRuntime.ManaReserve));
            byte[] before = h.F.FileSystem.ReadAllBytes(h.Service.SavePath);
            int operations = h.F.FileSystem.Operations.Count();
            string Localize(string key) => key == "ui.recovery.summary_format" ? "Eligible {0}; {1}; award {2}; wallet {3}/{4}" :
                key == "ui.recovery.rate_format" ? "Rate {0}" : key;
            string text = OfflinePassiveManaPresenter.BuildRecovery(report, report.ClosingWallet, report.Capacity,
                System.Globalization.CultureInfo.InvariantCulture, Localize);
            Assert.That(text, Does.Contain("101.6666667"));
            report.Observe(original.GetPersistedBytes(), residual, residual.RecoveryReceipt);
            Assert.That(report.Awarded, Is.EqualTo(original.RecoveryReceipt.Awarded + residual.RecoveryReceipt.Awarded), "Duplicate proof cannot add awards");
            Assert.That(OfflinePassiveManaPresenter.BuildRecovery(report, report.ClosingWallet, report.Capacity, null, key => key), Is.Empty);
            Assert.That(h.F.FileSystem.Operations.Count(), Is.EqualTo(operations));
            CollectionAssert.AreEqual(before, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
        }

        [Test] public void UncertainPredecessorProofDiscardsAttemptedReceiptAndRetryReportsOnce()
        {
            var h = new Harness(); var fs = new ObservedFileSystem(h.F.FileSystem);
            var service = CreateService(h.F, h.Inputs, h.Time, fs);
            var current = service.LoadOrCreate("report-predecessor", out _);
            service.CanonicalRuntimePublished += value => current = value;
            service.BeginCanonicalRecovery(current);
            Assert.That(service.AdvanceCanonicalRecovery(current, h.Mana, (_, __) => Assert.Fail()).IsSuccess, Is.True);
            var predecessor = service.CanonicalSession.GetCurrentBytes();
            fs.InterruptReplacement = true;
            Assert.That(service.AdvanceCanonicalRecovery(current, h.Mana, (_, __) => Assert.Fail()).IsSuccess, Is.False);
            Assert.That(service.RecoveryReport.Complete, Is.False);
            h.F.FileSystem.Seed(service.SavePath, predecessor); fs.InterruptReplacement = false;
            Assert.That(service.ResolveUncertainRecoveryPublication().IsSuccess, Is.True);
            Assert.That(service.RecoveryReport.Complete, Is.False);
            var original = service.AdvanceCanonicalRecovery(current, h.Mana, (_, __) => Assert.Fail());
            var residual = service.AdvanceCanonicalRecovery(current, h.Mana, (_, __) => Assert.Fail());
            Assert.That(original.IsSuccess && residual.IsSuccess, Is.True);
            Assert.That(service.RecoveryReport.Complete, Is.True);
            Assert.That(service.RecoveryReport.Awarded, Is.EqualTo(original.RecoveryReceipt.Awarded + residual.RecoveryReceipt.Awarded));
            Assert.That(service.ResolveUncertainRecoveryPublication().IsSuccess, Is.False);
        }

        [Test] public void LostPendingSpendingEvidenceCannotBecomeAZeroSpendingReceipt()
        {
            var h = new Harness(); var fs = new ObservedFileSystem(h.F.FileSystem);
            var service = CreateService(h.F, h.Inputs, h.Time, fs);
            var current = service.LoadOrCreate("report-missing-receipt", out _);
            service.CanonicalRuntimePublished += value => current = value;
            service.BeginCanonicalRecovery(current);
            Assert.That(service.AdvanceCanonicalRecovery(current, h.Mana, (_, __) => Assert.Fail()).IsSuccess, Is.True);
            Assert.That(service.AdvanceCanonicalRecovery(current, h.Mana, (_, __) => Assert.Fail()).IsSuccess, Is.True);
            fs.InterruptReplacement = true;
            Assert.That(service.AdvanceCanonicalRecovery(current, h.Mana, (_, __) => Assert.Fail()).IsSuccess, Is.False);
            // Explicitly model loss of display-only evidence, not save/time state.
            typeof(SaveService).GetField("pendingRecoveryReceipt", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(service, null);
            fs.InterruptReplacement = false;
            var proof = service.ResolveUncertainRecoveryPublication();
            Assert.That(proof.IsSuccess, Is.True, proof.Reason);
            Assert.That(proof.RecoveryManaSpent, Is.Zero, "Reconstructed proof's default is not historical spending evidence");
            Assert.That(service.RecoveryReport.Closed, Is.True);
            Assert.That(service.RecoveryReport.Complete, Is.False);
        }

        [Test] public void SyntheticPresentationKeepsDistinctRatesCapacityAndSpendingWithoutWalletInference()
        {
            // Pure presentation unit inputs. These synthetic receipts never enter
            // SaveService and do not claim a gameplay settlement occurred.
            var h = new Harness(); h.Start(); h.Accept(100);
            var predecessor = h.Service.CanonicalSession.GetCurrentBytes();
            var firstEpisode = h.Current.timeProvenance.Episode;
            var first = h.Step(102); Assert.That(first.IsSuccess, Is.True);
            var secondEpisode = h.Current.timeProvenance.Episode;
            var second = h.Step(105); Assert.That(second.IsSuccess, Is.True);
            var original = new RecoveryGrantReceipt(predecessor, first.GetPersistedBytes(), h.Inputs.Identity.Digest,
                firstEpisode, 1, new OfflinePassiveManaResult { EffectiveOfflineManaPerHour = 18, CalculatedPreCapacityAward = 20,
                    ActualAwardedMana = 10, CapacityLimited = true, Capacity = 1000 }, 3, first.RuntimeProjection.structureRuntime.ManaReserve);
            var residual = new RecoveryGrantReceipt(first.GetPersistedBytes(), second.GetPersistedBytes(), h.Inputs.Identity.Digest,
                secondEpisode, 2, new OfflinePassiveManaResult { EffectiveOfflineManaPerHour = 27, CalculatedPreCapacityAward = 7,
                    ActualAwardedMana = 7, Capacity = 1000 }, 2, second.RuntimeProjection.structureRuntime.ManaReserve);
            var report = new RecoveryEpisodeReport(predecessor, firstEpisode);
            report.Observe(predecessor, first, original); report.Observe(first.GetPersistedBytes(), second, residual);
            Assert.That(report.Complete, Is.True);
            Assert.That(report.Calculated, Is.EqualTo(27)); Assert.That(report.Awarded, Is.EqualTo(17));
            Assert.That(report.Spent, Is.EqualTo(5)); Assert.That(report.CapacityLimited, Is.True);
            string Localize(string key) => key == "ui.recovery.summary_format" ? "Eligible {0}; {1}; earned {2}; current {3}/{4}" :
                key == "ui.recovery.rates_format" ? "Original {0}; residual {1}" :
                key == OfflinePassiveManaPresenter.CapacityLimitedKey ? "Capacity limited" :
                key == "combat.c2.recovery_spent" ? "Healing cost {0}" : key;
            string text = OfflinePassiveManaPresenter.BuildRecovery(report, 23, 1000, System.Globalization.CultureInfo.InvariantCulture, Localize);
            Assert.That(text, Does.Contain("0.0000003")); Assert.That(text, Does.Contain("Original 18; residual 27"));
            Assert.That(text, Does.Contain("earned 17; current 23/1000"));
            Assert.That(text, Does.Contain("Capacity limited")); Assert.That(text, Does.Contain("Healing cost 5"));
        }

        sealed class ObservedFileSystem : IFineStoreFileSystem
        {
            readonly ISpatialMigrationFileSystem inner;
            internal Action AfterFlush;
            internal Action<string> BeforeReplace;
            internal bool InterruptReplacement;
            int replacements;
            internal ObservedFileSystem(ISpatialMigrationFileSystem value) { inner = value; }

            // The record store's directory operations, delegated to the real file system (test wrapper only).
            IFineStoreFileSystem Store => inner as IFineStoreFileSystem ?? throw new IOException("The wrapped file system has no record store support.");
            public bool DirectoryExists(string path) => Store.DirectoryExists(path);
            public void CreateDirectoryContained(string containingDirectory, string path) => Store.CreateDirectoryContained(containingDirectory, path);
            public void DeleteEmptyDirectoryContained(string containingDirectory, string path) => Store.DeleteEmptyDirectoryContained(containingDirectory, path);
            public IDisposable OpenExclusive(string path) => Store.OpenExclusive(path);
            public bool Exists(string path) => inner.Exists(path);
            public byte[] ReadAllBytes(string path) => inner.ReadAllBytes(path);
            public void WriteAllBytesDurable(string path, byte[] bytes) => inner.WriteAllBytesDurable(path, bytes);
            public void ReplaceSameDirectoryAtomic(string staging, string active) {
                BeforeReplace?.Invoke(active);
                if (InterruptReplacement && replacements++ > 0) throw new IOException("Test rollback interruption");
                inner.ReplaceSameDirectoryAtomic(staging, active);
                if (InterruptReplacement) throw new IOException("Test replacement acknowledgement interruption");
            }
            public void MoveSameDirectoryAtomic(string source, string destination) => inner.MoveSameDirectoryAtomic(source, destination);
            public void DeleteFile(string path) => inner.DeleteFile(path);
            public void FlushDirectory(string path) { inner.FlushDirectory(path); AfterFlush?.Invoke(); }
            public IReadOnlyList<string> EnumerateFiles(string directory, string pattern, int maximum) => inner.EnumerateFiles(directory, pattern, maximum);
            public bool IsPathContainedWithoutRedirection(string directory, string path) => inner.IsPathContainedWithoutRedirection(directory, path);
        }
        static (Clock Clock, TimeService Time, SaveService Service) NativeService(Harness h, ObservedFileSystem fs)
        {
            h.F.FileSystem.RemoveSeededEvidence(h.Service.SavePath);
            var clock = new Clock();
            var time = new TimeService(new SimpleLogger(false), 10, 300, clock, () => clock.Seconds - 100d);
            time.BeginRecoveryForeground(h.Inputs.TwoFloor.UnitsPerSecond);
            return (clock, time, CreateService(h.F, h.Inputs, time, fs, clock));
        }

        [Test] public void ActualNativeCreationUsesDurableSAndHandsOnlySuccessfulMonotonicSuffixToForeground()
        {
            var h = new Harness(); var fs = new ObservedFileSystem(h.F.FileSystem); var native = NativeService(h, fs);
            fs.AfterFlush = () => native.Clock.Seconds = 105;
            var created = native.Service.LoadOrCreate("native-test", out var reason);
            Assert.That(created, Is.Not.Null, reason); Assert.That(native.Service.LastLoadCreatedNative, Is.True);
            Assert.That(created.timeProvenance.Episode, Is.Null); Assert.That(created.timeProvenance.AccountedBoundary.Seconds, Is.EqualTo(100));
            Assert.That(native.Time.ForegroundThrough, Is.EqualTo(5000));
            Assert.That(native.Time.PendingRecoveryPublication, Is.Null); Assert.That(native.Time.RetainedRecoveryEntry, Is.Null);
        }
        [Test] public void ActualNativePauseBeforeSaveAttachmentProducesNoForegroundCredit()
        {
            var h = new Harness(); var fs = new ObservedFileSystem(h.F.FileSystem); var native = NativeService(h, fs);
            native.Time.OnPause(); fs.AfterFlush = () => native.Clock.Seconds = 105;
            Assert.That(native.Service.LoadOrCreate("native-paused", out _), Is.Not.Null);
            Assert.That(native.Time.ForegroundThrough, Is.Zero); Assert.That(native.Time.HasDeferredRecovery, Is.True);
            Assert.That(native.Time.RecoveryDeferredEligible100nsForClockTest, Is.EqualTo(50000000));
        }
        [Test] public void NativeFailedFlushRemainsUncertainUntilFreshProofAndDoesNotBecomeNewOfflineAbsence()
        {
            var h = new Harness(); var fs = new ObservedFileSystem(h.F.FileSystem); var native = NativeService(h, fs);
            h.F.FileSystem.EnableFailure(Faults.OperationType.Flush, 1);
            Assert.That(native.Service.LoadOrCreate("native-flush", out _), Is.Null);
            Assert.That(native.Time.ForegroundThrough, Is.Zero); Assert.That(native.Time.PendingRecoveryPublication, Is.Not.Null);
            Assert.That(h.F.FileSystem.Exists(native.Service.SavePath), Is.True);
            h.F.FileSystem.DisableFailure(); native.Clock.Seconds = 110;
            var resolved = native.Service.LoadOrCreate("native-flush", out var reason);
            Assert.That(resolved, Is.Not.Null, reason); Assert.That(native.Service.LastLoadCreatedNative, Is.True);
            Assert.That(resolved.timeProvenance.Episode, Is.Null); Assert.That(resolved.timeProvenance.AccountedBoundary.Seconds, Is.EqualTo(100));
            Assert.That(native.Time.ForegroundThrough, Is.Zero); Assert.That(native.Time.RecoveryClockActive, Is.False);
        }
        [Test] public void FailedNativeWriteCannotStartASecondCandidateInTheSameProcess()
        {
            var h = new Harness(); var native = NativeService(h, new ObservedFileSystem(h.F.FileSystem));
            h.F.FileSystem.EnableFailure(Faults.OperationType.Write, 1);
            Assert.That(native.Service.LoadOrCreate("native-before-write", out _), Is.Null);
            var retained = native.Time.PendingRecoveryPublication;
            h.F.FileSystem.DisableFailure(); native.Clock.Seconds = 110;
            Assert.That(native.Service.LoadOrCreate("native-before-write", out _), Is.Null);
            Assert.That(native.Time.PendingRecoveryPublication, Is.SameAs(retained));
            Assert.That(h.F.FileSystem.Exists(native.Service.SavePath), Is.False); Assert.That(native.Time.ForegroundThrough, Is.Zero);
        }
        // Inactive delivery (gameplay decision log, 2026-12-15 PR #285 entry). Production configuration
        // creates, saves and reopens only the schema-23 authority. It refuses a schema-24 publication made by the
        // qualification-only creator without granting time, opening a lease or changing any file.
        [Test] public void ProductionAuthorityCannotReachTheInactiveNativeSuccessor()
        {
            var h = new Harness(native: true, traps: true, monsterology: true, revival: RevivalConfiguration(false));
            Assert.That(h.Service.LastLoadCreatedNative, Is.True);
            void CurrentAuthority(SaveService service)
            {
                byte[] bytes = service.CanonicalSession.GetCurrentBytes();
                Assert.That(JsonUtility.FromJson<SaveRoot>(Encoding.UTF8.GetString(bytes)).schemaVersion,
                    Is.EqualTo(CanonicalSaveSchemaVersions.CurrentWritableTarget));
                CollectionAssert.AreEqual(bytes, h.F.FileSystem.ReadAllBytes(service.SavePath));
                Assert.That(service.CanonicalSession.NativeFineContinuation, Is.Null);
                Assert.That(h.F.FileSystem.Paths.Any(path => path.EndsWith(".fine-input.receipt", StringComparison.Ordinal)), Is.False);
            }
            CurrentAuthority(h.Service);
            Assert.That(h.Service.Save(h.Current, SaveReason.StateChange), Is.True);
            CurrentAuthority(h.Service);
            var reopened = h.Service.LoadOrCreate("inactive-native-reopen", out var reopenReason);
            Assert.That(reopened, Is.Not.Null, reopenReason);
            CurrentAuthority(h.Service);
            var coldTime = new TimeService(new SimpleLogger(false), h.Inputs.Bootstrap.tickSeconds, 300, h.Wall,
                () => h.Wall.Seconds - 100d);
            coldTime.BeginRecoveryForeground(h.Inputs.TwoFloor.UnitsPerSecond);
            var cold = CreateService(h.F, h.Inputs, coldTime);
            Assert.That(cold.LoadOrCreate("inactive-native-cold", out var coldReason), Is.Not.Null, coldReason);
            CurrentAuthority(cold);

            var workload = SaveSpatialMigrationLimitsLoader.Load(File.ReadAllBytes(SaveSpatialMigrationLimitsLoader.ProductionPath)).Profile;
            var fixture = Fixture.Create("\"lastSavedUtcUnix\":100", workloadProfile: workload, productionTrapRules: true);
            var inputs = WithActiveMana(fixture, traps: true, monsterology: true, revival: RevivalConfiguration(false));
            byte[] manifest = File.ReadAllBytes("Assets/_Project/Data/Production/DungeonSpatial/FineGeometry/fine_geometry_content.json");
            fixture.FileSystem.DeleteFile(fixture.ActivePath);
            var created = CreateHeld(fixture.ActivePath, fixture.FileSystem, new SaveData(),
                fixture.Production, fixture.Profile, fixture.Acquisition, inputs, new UnixTimePoint(100, 0), manifest);
            Assert.That(created.IsSuccess, Is.True, created.Reason);
            Assert.That(created.Session.NativeFineContinuation, Is.Not.Null, "Only the qualification-only entry opens a lease.");
            var before = fixture.FileSystem.Paths.ToDictionary(path => path, path => fixture.FileSystem.ReadAllBytes(path));
            Assert.That(before.Keys.Count(path => path.EndsWith(".fine-input.receipt", StringComparison.Ordinal)), Is.EqualTo(1));
            var wall = new Clock(); wall.Seconds = 200;
            var time = new TimeService(new SimpleLogger(false), inputs.Bootstrap.tickSeconds, 300, wall, () => wall.Seconds - 100d);
            time.BeginRecoveryForeground(inputs.TwoFloor.UnitsPerSecond);
            var production = CreateService(fixture, inputs, time, fixture.FileSystem, wall);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                Assert.That(production.LoadOrCreate("inactive-native-refusal", out var banner), Is.Null);
                Assert.That(banner, Is.Not.Empty);
                TestContext.WriteLine("Production refusal of the schema-24 publication: " + banner);
                Assert.That(production.CanonicalSession, Is.Null);
                Assert.That(production.LastLoadCreatedNative, Is.False);
                Assert.That(time.ForegroundThrough, Is.Zero);
                CollectionAssert.AreEqual(before.Keys.ToArray(), fixture.FileSystem.Paths.ToArray());
                foreach (var entry in before)
                    CollectionAssert.AreEqual(entry.Value, fixture.FileSystem.ReadAllBytes(entry.Key), entry.Key);
            }
        }
        // Transcript-limit refusal at the real production serialized limit (gameplay decision log, 2026-12-15
        // PR #285 entry). Genuine authenticated observations fill the accepted-input transcript to its record
        // limit. The next observation is refused without any file, canonical, time or effect change, and the
        // retained publication cold reopens exactly. Since native retention the refusal carries the player-facing
        // capacity reason; recovery from the cap by a root is covered in H1F4RecoveryIntegrationTests.RetentionCap.cs.
        [Test, Category(TestTiers.Soak), Timeout(10800000)]
        public void InactiveNativeTranscriptLimitRefusesAtTheRealCapWithoutEffectAndColdReopens()
        {
            TestTiers.RequireEditModeRunner();
            // Soak cost lever L7 (2026-12-17, owner decision): the fill to the real transcript limit is the one the
            // bench cap case builds (H1F4RecoveryIntegrationTests.CapFill.cs), on the built two-floor bench state, not
            // the minimal native save this case used when it was accepted in #285. Every assertion below is unchanged
            // except that the in-memory file listing becomes the bench directory's files, and the cold reopens are
            // compared with the state that was built live at the cap.
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var state = BenchAtTheCap();
            var bench = state.Bench;
            var serialized = bench.Limits;
            int cap = serialized.MaximumCollectionRecords;
            Assert.That(cap, Is.EqualTo(5392), "Qualify the actual production record limit.");
            string path = bench.Path, directory = System.IO.Path.GetDirectoryName(path), receiptPath = path + ".fine-input.receipt";
            var files = bench.Files;
            var time = bench.Time;
            var live = bench.Live;
            var full = live.Validation.FinePublication;
            byte[] save = File.ReadAllBytes(path), receipt = File.ReadAllBytes(receiptPath), session = live.Session.GetCurrentBytes();
            CollectionAssert.AreEqual(save, session);
            Assert.That(full.Reference.Inputs.Count, Is.EqualTo(cap), "The transcript is filled to exactly the real limit.");
            Assert.That(save.Length, Is.LessThan(serialized.MaximumInputBytes), "The record limit binds before the byte limit.");
            var before = DirectoryState(directory);
            void DirectoryUnchanged()
            {
                var after = DirectoryState(directory);
                CollectionAssert.AreEquivalent(before.Keys.ToArray(), after.Keys.ToArray());
                foreach (var entry in before) CollectionAssert.AreEqual(entry.Value, after[entry.Key], entry.Key);
            }
            long foreground = time.ForegroundThrough;
            Assert.That(foreground, Is.EqualTo(full.Reference.AcceptedThrough));
            TestContext.WriteLine($"cap={cap} transcript={full.Reference.Inputs.Count} accepted={full.Reference.AcceptedThrough} " +
                $"sequence={full.Sequence} saveBytes={save.Length} receiptBytes={receipt.Length} " +
                $"limitBytes={serialized.MaximumInputBytes} fillRestored={state.Restored} fillS={state.FillSeconds:F0}");

            for (int attempt = 0; attempt < 2; attempt++)
            {
                bench.Wall.Seconds += 1;
                var over = time.CaptureForegroundObservation(live.Session);
                Assert.That(over.CapturedThrough, Is.GreaterThan(full.Reference.AcceptedThrough));
                Assert.Throws<InvalidDataException>(() => FineNativeBootstrap.Accept(session, full, over, serialized),
                    "Appending one record beyond the real limit is refused by the reference encoder.");
                var refused = DetachedCanonicalWriteAuthority.AcceptFineBootstrapObservation(path, files, live.Session,
                    bench.Context, bench.Profile, over);
                Assert.That(refused.IsSuccess, Is.False);
                // Native retention: the transcript cap is a capacity refusal with a player-facing reason,
                // not an invalid recovery state.
                Assert.That(refused.Reason, Is.EqualTo(DetachedCanonicalWriteAuthority.RetentionCapacityReason));
                Assert.That(refused.Session, Is.Null);
                CollectionAssert.AreEqual(session, live.Session.GetCurrentBytes());
                // The clock only observed the new wall horizon. Accepted time stays at the retained publication.
                Assert.That(time.ForegroundThrough, Is.EqualTo(over.CapturedThrough));
                Assert.That(time.FineClockFor(live.Session), Is.SameAs(full.Reference), "A refusal grants no accepted time.");
                Assert.That(time.FineClockFor(live.Session).AcceptedThrough, Is.EqualTo(foreground));
                DirectoryUnchanged();
            }

            var built = state.Live.Validation.FinePublication;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var coldTime = new TimeService(new SimpleLogger(false), bench.Inputs.Bootstrap.tickSeconds,
                    bench.Inputs.Bootstrap.timeRules.detectClockSkewSeconds, bench.Wall,
                    () => bench.Wall.Seconds - 100d + bench.Wall.Fraction / 10000000d);
                var cold = OpenHeld(path, files, bench.NewContext(coldTime), bench.Profile);
                Assert.That(cold.IsSuccess, Is.True, cold.Reason);
                CollectionAssert.AreEqual(save, cold.Session.GetCurrentBytes());
                var reopened = cold.Validation.FinePublication;
                Assert.That(reopened.Sequence, Is.EqualTo(built.Sequence));
                Assert.That(reopened.Reference.Inputs.Count, Is.EqualTo(cap));
                Assert.That(reopened.Reference.AcceptedThrough, Is.EqualTo(built.Reference.AcceptedThrough));
                Assert.That(reopened.Reference.ClosedThrough, Is.EqualTo(built.Reference.ClosedThrough));
                Assert.That(reopened.AccountedWall, Is.EqualTo(built.AccountedWall));
                Assert.That(cold.RuntimeProjection.totalTicks, Is.EqualTo(state.Live.RuntimeProjection.totalTicks));
                Assert.That(cold.RuntimeProjection.structureRuntime.ManaReserve, Is.EqualTo(state.Live.RuntimeProjection.structureRuntime.ManaReserve));
                DirectoryUnchanged();
            }
            TestContext.WriteLine($"refusal and cold reopen verified totalMs={watch.ElapsedMilliseconds}");
        }
        [TestCase(false)] [TestCase(true)]
        public void WriterRejectsConfigurationOrLootOutsideItsValidatedConsumedBundle(bool wrongLoot)
        {
            var h = new Harness(); var bytes = h.Service.CanonicalSession.GetCurrentBytes();
            var bound = h.F.Context.RecoveryInputs;
            var config = bound.Configuration;
            if (!wrongLoot) {
                string changed = Encoding.UTF8.GetString(bound.Identity.GetInput(0)).Replace("\"MaxHealth\": 8,", "\"MaxHealth\": 10,");
                Assert.That(BootstrapConfigValidationService.TryParseRunSimulationConfig(changed, out config), Is.True);
                Assert.That(config.CombatC0, Is.Not.Null);
            }
            var loot = wrongLoot ? UnityEngine.JsonUtility.FromJson<LootConfig>(UnityEngine.JsonUtility.ToJson(bound.Loot)) : bound.Loot;
            var writer = new DetachedCanonicalWriteAuthority(h.F.Production, h.F.Compatibility, config, h.F.Context, h.F.Profile,
                economy: bound.Economy, runLoot: loot);
            var result = writer.SaveRecognizedState(h.Service.SavePath, h.F.FileSystem, h.Service.CanonicalSession, h.Current);
            Assert.That(result.IsSuccess, Is.False); CollectionAssert.AreEqual(bytes, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));

            // A retained reference is not proof that its mutable DTO still
            // represents the immutable bytes consumed before owner creation.
            double threshold = bound.Configuration.SuccessThreshold;
            int value = bound.Loot.items[0].worldValue;
            string digest = bound.Identity.Digest;
            try {
                if (wrongLoot) bound.Loot.items[0].worldValue = checked(value + 1);
                else bound.Configuration.SuccessThreshold = threshold == 0d ? .01d : 0d;
                var sameReference = new DetachedCanonicalWriteAuthority(h.F.Production, h.F.Compatibility,
                    bound.Configuration, h.F.Context, h.F.Profile, economy: bound.Economy, runLoot: bound.Loot);
                var changedResult = sameReference.SaveRecognizedState(h.Service.SavePath, h.F.FileSystem,
                    h.Service.CanonicalSession, h.Current);
                TestContext.WriteLine("Same consumed reference: loot=" + wrongLoot + ", digestUnchanged=" +
                    (bound.Identity.Digest == digest) + ", published=" + changedResult.IsSuccess + ", reason=" + changedResult.Reason);
                Assert.That(changedResult.IsSuccess, Is.False, "Mutable consumed DTO must not authorize publication under the old digest");
                CollectionAssert.AreEqual(bytes, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
            }
            finally {
                bound.Configuration.SuccessThreshold = threshold;
                bound.Loot.items[0].worldValue = value;
            }

            for (int phase = 0; phase < 3; phase++) {
                var owned = new Harness();
                if (phase > 0) { owned.Start(); owned.Accept(100); }
                if (phase > 1) owned.Accept(102);
                var serviceContext = (DetachedCurrentTargetValidationContext)typeof(SaveService)
                    .GetField("_validationContext", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owned.Service);
                var inputs = serviceContext.RecoveryInputs;
                void RejectMutation(Action change, Action restore)
                {
                    byte[] before = owned.Service.CanonicalSession.GetCurrentBytes();
                    var entry = owned.Time.RetainedRecoveryEntry;
                    var boundary = owned.Current.timeProvenance.AccountedBoundary;
                    int writes = owned.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Write);
                    // Construct first: late DTO mutation must also invalidate an
                    // existing writer, not only a newly constructed one.
                    var existing = new DetachedCanonicalWriteAuthority(owned.F.Production, owned.F.Compatibility,
                        inputs.Configuration, serviceContext, owned.F.Profile, economy: inputs.Economy, runLoot: inputs.Loot);
                    try {
                        change();
                        Assert.That(DetachedCompleteSaveContract.ParseValidateAndRoundTrip(before, serviceContext).IsValid, Is.False);
                        Assert.That(existing.SaveRecognizedState(owned.Service.SavePath, owned.F.FileSystem,
                            owned.Service.CanonicalSession, owned.Current).IsSuccess, Is.False);
                        Assert.Throws<InvalidOperationException>(() => owned.Service.BeginCanonicalRecovery(owned.Current));
                        Assert.That(owned.Time.RetainedRecoveryEntry, Is.SameAs(entry));
                        Assert.That(owned.Current.timeProvenance.AccountedBoundary, Is.EqualTo(boundary));
                        Assert.That(owned.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Write), Is.EqualTo(writes));
                        CollectionAssert.AreEqual(before, owned.F.FileSystem.ReadAllBytes(owned.Service.SavePath));
                    }
                    finally { restore(); }
                    Assert.That(DetachedCompleteSaveContract.ParseValidateAndRoundTrip(before, serviceContext).IsValid, Is.True);
                }
                if (wrongLoot) {
                    int original = inputs.Loot.items[0].worldValue;
                    RejectMutation(() => inputs.Loot.items[0].worldValue++, () => inputs.Loot.items[0].worldValue = original);
                } else {
                    var goblin = inputs.Configuration.CombatC0.Monsters.Single(m => m.Id == MvpDungeonPlacementIds.GoblinOptionId);
                    int health = goblin.MaxHealth, tick = inputs.Bootstrap.tickSeconds;
                    double progress = inputs.Bootstrap.researchProgressScaffold.progressPerActiveSecond;
                    int occupancyVersion = inputs.Occupancy.Value.SchemaVersion;
                    int contextVersion = serviceContext.RoomContentOccupancy.Value.SchemaVersion;
                    RejectMutation(() => goblin.MaxHealth++, () => goblin.MaxHealth = health);
                    RejectMutation(() => inputs.Bootstrap.tickSeconds++, () => inputs.Bootstrap.tickSeconds = tick);
                    RejectMutation(() => inputs.Bootstrap.researchProgressScaffold.progressPerActiveSecond++,
                        () => inputs.Bootstrap.researchProgressScaffold.progressPerActiveSecond = progress);
                    RejectMutation(() => inputs.Occupancy.Value.SchemaVersion++, () => inputs.Occupancy.Value.SchemaVersion = occupancyVersion);
                    RejectMutation(() => serviceContext.RoomContentOccupancy.Value.SchemaVersion++,
                        () => serviceContext.RoomContentOccupancy.Value.SchemaVersion = contextVersion);
                }
            }
        }
        [Test] public void UnsupportedRuntimeProfileCannotBeBoundUnderProductionContextIdentity()
        {
            var h = new Harness(); var unsupported = new LivingDungeonProfile("unsupported-test-executable", 1, 1, 100, 100, 100, 100, 100);
            var context = new DetachedCurrentTargetValidationContext(h.F.Compatibility, h.F.Production,
                LegacyGameplayConfigurationContract.SerializeCanonical(h.Inputs.Configuration), h.F.Profile.Canonical, h.Inputs.Occupancy,
                livingDungeonProfiles: new[] { unsupported }, monsterRecovery: h.Inputs.Monsters);
            Assert.Throws<ArgumentException>(() => context.BindRecoveryInputs(h.Inputs));
        }
        [Test] public void SharedFloorContentWriterUsesTheValidatedLootOwner()
        {
            var h = new Harness();
            h.F.Accept(h.F.Execute(DetachedCanonicalMutationRequest.Place(MvpDungeonPlacementIds.RoomCategoryId,
                MvpDungeonPlacementIds.BasicRoomOptionId)));
            PhaseSixA4Tests.AddContent(h.F, 0, MvpDungeonPlacementIds.MonsterCategoryId, MvpDungeonPlacementIds.GoblinOptionId);
            Assert.That(h.F.State.Floors.SelectMany(f => f.RoomContents.Assignments)
                .Any(a => a.OptionId == MvpDungeonPlacementIds.GoblinOptionId), Is.True);
            Assert.That(h.F.Runtime.timeProvenance.RecoveryContextSha256, Is.EqualTo(h.Inputs.Identity.Digest));
        }
        [Test] public void SharedResearchServiceRetainsBoundContextAndTheMetadataTimeBoundary()
        {
            var h = new Harness();
            var service = DungeonBuilder.Tests.EditMode.ResearchDurableAcknowledgementTests.OpenService(h.F, out var current);
            var prior = current.timeProvenance.AccountedBoundary;
            Assert.That(service.Save(current, SaveReason.StateChange), Is.True);
            var reopened = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(service.CanonicalSession.GetCurrentBytes(), h.F.Context);
            Assert.That(reopened.IsValid, Is.True, reopened.Reason);
            Assert.That(reopened.TimeProvenance.AccountedBoundary, Is.EqualTo(prior));
            Assert.That(reopened.TimeProvenance.RecoveryContextSha256, Is.EqualTo(h.Inputs.Identity.Digest));
        }
        [Test] public void LifecycleSaveDuringEntryPublicationCannotReenterTheCanonicalWriter()
        {
            var h = new Harness(); var fs = new ObservedFileSystem(h.F.FileSystem);
            var service = CreateService(h.F, h.Inputs, h.Time, fs);
            var current = service.LoadOrCreate("h1f4-owned-reentrant-test", out var banner);
            Assert.That(current, Is.Not.Null, banner);
            using var scope = new RootScope(h);
            scope.Rebind(service, h.Time, current);
            service.BeginCanonicalRecovery(current);
            int before = h.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Write);
            int callbacks = 0;
            bool nestedSaveAllowed = true;
            fs.AfterFlush = () => {
                if (callbacks++ != 0) return;
                Assert.That(service.ForegroundWriting, Is.True);
                scope.Focus(false, 101);
                nestedSaveAllowed = service.Save(scope.Root.Save, SaveReason.StateChange);
            };
            scope.Pulse(100);
            Assert.That(callbacks, Is.GreaterThan(0));
            Assert.That(scope.Root.Save.timeProvenance.Episode.Phase, Is.EqualTo(RecoveryEpisode.OriginalPending));
            Assert.That(scope.Root.Save.timeProvenance.AccountedBoundary, Is.EqualTo(new UnixTimePoint(100, 0)));
            Assert.That(scope.Root.Save.livingDungeon.IsDormant, Is.True);
            Assert.That(h.Time.RecoveryClockActive, Is.True);
            Assert.That(nestedSaveAllowed, Is.False);
            var writes = h.F.FileSystem.Operations.Where(o => o.Type == Faults.OperationType.Write).Skip(before).ToArray();
            Assert.That(writes.Length, Is.EqualTo(2), "The existing protocol writes one rollback and one candidate");
            Assert.That(writes.Count(o => o.Paths[0].EndsWith(".rollback", StringComparison.Ordinal)), Is.EqualTo(1));
            Assert.That(writes.Count(o => o.Paths[0].EndsWith(".candidate", StringComparison.Ordinal)), Is.EqualTo(1));
        }
        [TestCase(false)] [TestCase(true)]
        public void CommittedSettlementWithInterruptedAcknowledgementResolvesWithoutAnotherGrant(bool residual)
        {
            var h = new Harness(); var fs = new ObservedFileSystem(h.F.FileSystem);
            var time = h.Time; var service = CreateService(h.F, h.Inputs, time, fs);
            var current = service.LoadOrCreate("uncertain-settlement", out _);
            service.CanonicalRuntimePublished += value => current = value;
            service.BeginCanonicalRecovery(current);
            Assert.That(service.AdvanceCanonicalRecovery(current, h.Mana, (_, __) => Assert.Fail()).IsSuccess, Is.True);
            if (residual) { h.Wall.Seconds = 102; Assert.That(service.AdvanceCanonicalRecovery(current, h.Mana, (_, __) => Assert.Fail()).IsSuccess, Is.True); }
            h.Wall.Seconds = residual ? 104 : 102; fs.InterruptReplacement = true;
            var failed = service.AdvanceCanonicalRecovery(current, h.Mana, (_, __) => Assert.Fail());
            Assert.That(failed.Reason, Is.EqualTo(DetachedCanonicalWriteAuthority.RecoveryRequiredReason));
            Assert.That(service.RecoveryReport.Complete, Is.False, "Provisional receipts are not committed");
            var committed = h.F.FileSystem.ReadAllBytes(service.SavePath);
            var committedState = DetachedCompleteSaveContract.ParseValidateAndRoundTrip(committed, h.F.Context);
            Assert.That(committedState.CurrentTargetValidated, Is.True);
            int writes = h.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Write);
            int replaces = h.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Replace);
            int deletes = h.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Delete);
            h.F.FileSystem.Seed(service.SavePath, Encoding.UTF8.GetBytes("test-only unrecognized authority"));
            Assert.That(service.ResolveUncertainRecoveryPublication().IsSuccess, Is.False);
            Assert.That(service.RequiresCanonicalRecovery, Is.True);
            Assert.That(h.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Write), Is.EqualTo(writes));
            Assert.That(h.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Replace), Is.EqualTo(replaces));
            Assert.That(h.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Delete), Is.EqualTo(deletes));
            h.F.FileSystem.Seed(service.SavePath, committed);
            fs.InterruptReplacement = false; h.Wall.Seconds = 110;
            var proof = service.ResolveUncertainRecoveryPublication(); Assert.That(proof.IsSuccess, Is.True, proof.Reason);
            CollectionAssert.AreEqual(committed, proof.GetPersistedBytes());
            Assert.That(h.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Write), Is.EqualTo(writes));
            Assert.That(h.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Replace), Is.EqualTo(replaces));
            Assert.That(proof.Validation.LivingDungeon.Scheduler?.AcceptedThrough ?? -1,
                Is.EqualTo(committedState.LivingDungeon.Scheduler?.AcceptedThrough ?? -1));
            Assert.That(proof.Validation.LivingDungeon.Scheduler?.ClosedThrough ?? -1,
                Is.EqualTo(committedState.LivingDungeon.Scheduler?.ClosedThrough ?? -1));
            Assert.That(current.timeProvenance.Episode?.Phase, Is.EqualTo(residual ? null : RecoveryEpisode.ResidualPending));
            var once = h.F.FileSystem.ReadAllBytes(service.SavePath);
            Assert.That(service.ResolveUncertainRecoveryPublication().IsSuccess, Is.False);
            CollectionAssert.AreEqual(once, h.F.FileSystem.ReadAllBytes(service.SavePath));
            Assert.That(time.ForegroundThrough, Is.Zero);
            if (!residual)
                Assert.That(service.AdvanceCanonicalRecovery(current, h.Mana, (_, __) => Assert.Fail()).IsSuccess, Is.True);
            Assert.That(service.RecoveryReport.Complete, Is.True, "Retained receipt survives exact candidate-authority proof");
        }
        [TestCase(false)] [TestCase(true)]
        public void ReopenedPendingPhaseRetainsOriginalEntryAndOnlyAddsUnknownSuffix(bool originalComplete)
        {
            var h = new Harness(); h.Start(); h.Accept(100); if (originalComplete) h.Accept(102);
            var r = h.Current.timeProvenance.Episode.Entry;
            long persisted = h.Current.lastSavedUtcUnix;
            var clock = new Clock { Seconds = 110 }; var time = new TimeService(new SimpleLogger(false), 10, 300, clock, () => 0);
            time.BeginRecoveryForeground(h.Inputs.TwoFloor.UnitsPerSecond); var reopened = CreateService(h.F, h.Inputs, time);
            var current = reopened.LoadOrCreate("reopen-pending", out var reason); Assert.That(current, Is.Not.Null, reason);
            time.BindLoadedForegroundHorizon(current.livingDungeon.Scheduler?.AcceptedThrough ?? -1);
            reopened.BeginCanonicalRecovery(current);
            Assert.That(time.RetainedRecoveryEntry, Is.Null); Assert.That(current.timeProvenance.Episode.Entry, Is.EqualTo(r));
            Assert.That(time.RecoveryEligible100nsForClockTest, Is.EqualTo((110 - persisted) * 10000000));
            var result = reopened.AdvanceCanonicalRecovery(current, h.Mana, (_, __) => Assert.Fail()); Assert.That(result.IsSuccess, Is.True, result.Reason);
            Assert.That(result.RuntimeProjection.timeProvenance.Episode?.Entry, Is.EqualTo(originalComplete ? null : r));
            if (!originalComplete) {
                current = result.RuntimeProjection;
                result = reopened.AdvanceCanonicalRecovery(current, h.Mana, (_, __) => Assert.Fail());
                Assert.That(result.IsSuccess, Is.True, result.Reason);
            }
            Assert.That(reopened.RecoveryReport.Closed, Is.True);
            Assert.That(reopened.RecoveryReport.Complete, Is.EqualTo(!originalComplete));
            if (originalComplete) {
                string neutral = OfflinePassiveManaPresenter.BuildRecovery(reopened.RecoveryReport,
                    result.RuntimeProjection.structureRuntime.ManaReserve, h.Mana.ResolveRecoveryDuration(result.RuntimeProjection, h.Inputs.Configuration, 0, false).Capacity,
                    null, key => key == "ui.recovery.completed_format" ? "Recovery complete. Current mana: {0}/{1}" : key);
                Assert.That(neutral, Does.Contain("Recovery complete. Current mana:"));
                Assert.That(neutral, Does.Not.Contain("No offline mana"));
            }
        }
        [Test] public void DigestAloneCannotGrantCurrentWriterAuthorityWithoutValidatedInputs()
        {
            var h = new Harness(); var context = new DetachedCurrentTargetValidationContext(h.F.Compatibility, h.F.Production,
                LegacyGameplayConfigurationContract.SerializeCanonical(h.Inputs.Configuration), h.F.Profile.Canonical, h.Inputs.Occupancy,
                monsterRecovery: h.Inputs.Monsters);
            context.BindRecoveryContext(h.Inputs.Identity);
            Assert.That(DetachedCanonicalSaveSession.Open(h.Service.CanonicalSession.GetCurrentBytes(), context, h.F.Profile).IsSuccess, Is.False);
        }
        [TestCase(false)] [TestCase(true)]
        public void ForegroundRejectsForeignPolicyOrTickCadenceBeforeAcceptedWork(bool wrongTick)
        {
            var h = new Harness(); var bound = h.F.Context.RecoveryInputs;
            var policy = wrongTick ? bound.TwoFloor : LivingDungeonForegroundConfig.Parse(bound.Identity.GetInput(7));
            var before = h.F.FileSystem.ReadAllBytes(h.Service.SavePath);
            var result = h.F.Authority.AdvanceForeground(h.Service.SavePath, h.F.FileSystem, h.Service.CanonicalSession,
                h.Current, policy, 100, bound.Bootstrap.tickSeconds + (wrongTick ? 1 : 0), (_, __) => Assert.Fail(), h.Current.lastSavedUtcUnix);
            Assert.That(result.IsSuccess, Is.False); Assert.That(result.Reason, Is.EqualTo(RecoveryEpisode.ContextMismatch));
            CollectionAssert.AreEqual(before, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
        }
        [TestCase(false)] [TestCase(true)]
        public void RecoveryRejectsForeignPassiveRateOrCapacityBeforeGrant(bool wrongCapacity)
        {
            var h = new Harness(); h.Start(); h.Accept(100); var bound = h.F.Context.RecoveryInputs;
            var passive = bound.Passive; var economy = bound.Economy;
            if (wrongCapacity) {
                var bytes = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bound.Identity.GetInput(2)).Replace("\"ManaCapacity\": 1000", "\"ManaCapacity\": 2000"));
                Assert.That(StructuralEconomySnapshot.TryParse(bytes, h.F.Production.Catalog, h.F.Profile.Canonical, out economy), Is.True);
            } else {
                var bytes = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bound.Identity.GetInput(1)).Replace("\"ManaPerCoreLevelPerMinute\": 2", "\"ManaPerCoreLevelPerMinute\": 3"));
                passive = PassiveOnlineManaConfigurationSnapshot.Load(bytes, h.F.Profile.Canonical).Value;
            }
            var online = new CanonicalPassiveManaService(passive, economy, new FormulaEngine(), h.F.Profile.Canonical.Spatial, bound.Bootstrap.tickSeconds);
            var foreign = new CanonicalOfflinePassiveManaService(passive, online);
            var before = h.F.FileSystem.ReadAllBytes(h.Service.SavePath);
            var transition = CanonicalTimeTransition.Recover(before, h.Current.timeProvenance, new UnixTimePoint(102, 0), 20000000,
                h.Current.livingDungeon, settleOriginal: true);
            Assert.That(h.F.Authority.PublishRecovery(h.Service.SavePath, h.F.FileSystem, h.Service.CanonicalSession, transition, foreign).IsSuccess, Is.False);
            CollectionAssert.AreEqual(before, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
        }
        sealed class RootScope : IDisposable
        {
            const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
            readonly UnityEngine.GameObject host = new UnityEngine.GameObject("H1F4-owned-root-integration");
            readonly Harness harness;
            SaveService attached;
            internal readonly GameRoot Root;
            internal RootScope(Harness h, bool bootPending = false)
            {
                harness = h; Root = host.AddComponent<GameRoot>();
                var content = new ContentService(); content.BindRecoveryBootstrap(h.Inputs);
                typeof(ContentService).GetProperty("ProductionSpatialContent").SetValue(content, h.F.Production);
                Property("Logger", new SimpleLogger(false, (_, __) => { })); Property("Content", content);
                Property("Save", h.Current); Property("TimeService", h.Time);
                Field("recoveryRuntimeInputs", h.Inputs); Field("bootRecoveryPending", bootPending);
                Field("_configuredSimulationTickSeconds", h.Inputs.Bootstrap.tickSeconds);
                Field("_offlineHeatConfiguration", h.Inputs.Configuration); Field("_offlinePassiveManaService", h.Mana);
                Field("_passiveManaConfiguration", h.Inputs.Passive); Field("_structuralEconomy", h.Inputs.Economy);
                Field("_passiveManaService", new CanonicalPassiveManaService(h.Inputs.Passive, h.Inputs.Economy, new FormulaEngine(),
                    h.F.Profile.Canonical.Spatial, h.Inputs.Bootstrap.tickSeconds));
                Rebind(h.Service, h.Time, h.Current);
            }
            internal Action<SaveData, long> PassiveTick => (Action<SaveData, long>)Delegate.CreateDelegate(typeof(Action<SaveData, long>), Root,
                typeof(GameRoot).GetMethod("ApplyForegroundPassiveTick", Private));
            internal void Rebind(SaveService service, TimeService time, SaveData current)
            {
                if (attached != null) { attached.BeforeForegroundAction = null; attached.ForegroundCurrent = null; }
                Root.AttachSaveServiceForTests(service); attached = service;
                Property("Save", current); Property("TimeService", time);
                service.BeforeForegroundAction = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), Root,
                    typeof(GameRoot).GetMethod("FlushForeground", Private));
                service.ForegroundCurrent = () => Root.Save;
            }
            void Property(string name, object value) => typeof(GameRoot).GetProperty(name).SetValue(Root, value);
            void Field(string name, object value) => typeof(GameRoot).GetField(name, Private).SetValue(Root, value);
            internal void Pulse(long seconds) {
                harness.Wall.Seconds = seconds;
                typeof(GameRoot).GetMethod("UpdateForeground", Private).Invoke(Root, null);
                Assert.That(typeof(GameRoot).GetField("foregroundFailure", Private).GetValue(Root), Is.Null,
                    $"Foreground sample {seconds}");
            }
            internal void Focus(bool value, long seconds) {
                harness.Wall.Seconds = seconds;
                typeof(GameRoot).GetMethod("OnApplicationFocus", Private).Invoke(Root, new object[] { value });
            }
            internal void Disable(long seconds) {
                harness.Wall.Seconds = seconds;
                typeof(GameRoot).GetMethod("OnDisable", Private).Invoke(Root, null);
            }
            public void Dispose() {
                attached.BeforeForegroundAction = null; attached.ForegroundCurrent = null;
                Root.AttachSaveServiceForTests(null); Property("TimeService", null);
                UnityEngine.Object.DestroyImmediate(host);
            }
        }
        [Test] public void RootCoordinatorKeepsActionsBehindEntryOriginalAndResidualClosure()
        {
            var h = new Harness(); h.Start(); using var scope = new RootScope(h);
            Assert.That(h.Service.Save(h.Current, SaveReason.ManualDev), Is.False);
            scope.Pulse(100); Assert.That(scope.Root.Save.timeProvenance.Episode.Phase, Is.EqualTo(RecoveryEpisode.OriginalPending));
            Assert.That(h.Service.Save(h.Current, SaveReason.ManualDev), Is.False);
            scope.Pulse(102); Assert.That(scope.Root.Save.timeProvenance.Episode.Phase, Is.EqualTo(RecoveryEpisode.ResidualPending));
            Assert.That(h.Time.ForegroundThrough, Is.Zero);
            scope.Pulse(105); Assert.That(scope.Root.Save.timeProvenance.Episode, Is.Null);
            Assert.That(h.Service.Save(h.Current, SaveReason.ManualDev), Is.True);
            Assert.That(scope.Root.Save.timeProvenance.AccountedBoundary.Seconds, Is.EqualTo(105));
        }
        [Test] public void OrdinaryMetadataRollbackHoldsForegroundWithoutInventingBackground()
        {
            var h = new Harness(); h.Start(); h.Accept(100); h.Accept(102); h.Accept(105);
            using var scope = new RootScope(h); scope.Pulse(105);
            var before = h.F.FileSystem.ReadAllBytes(h.Service.SavePath);
            double wallet = scope.Root.Save.structureRuntime.ManaReserve;
            scope.Root.Save.lastPausedUtcUnix = 104; // Test-only metadata change; no physical pause is claimed.
            h.F.FileSystem.EnableTargetedFailure(Faults.OperationType.Write,
                paths => paths[0].EndsWith(".candidate", StringComparison.Ordinal), 1, false);
            Assert.That(h.Service.Save(scope.Root.Save, SaveReason.StateChange), Is.False);
            Assert.That(h.F.FileSystem.FailedOperation, Is.Not.Null);
            CollectionAssert.AreEqual(before, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
            h.F.FileSystem.DisableFailure();
            int writes = h.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Write);
            scope.Pulse(110);
            Assert.That(h.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Write), Is.EqualTo(writes));
            Assert.That(h.Time.RecoveryClockActive, Is.False);
            Assert.That(scope.Root.Save.timeProvenance.Episode, Is.Null);
            Assert.That(h.Service.Save(scope.Root.Save, SaveReason.ManualDev), Is.True);
            Assert.That(scope.Root.Save.timeProvenance.AccountedBoundary, Is.EqualTo(new UnixTimePoint(105, 0)));
            Assert.That(h.Time.HasDeferredRecovery, Is.False);
            Assert.That(scope.Root.Save.structureRuntime.ManaReserve, Is.EqualTo(wallet));
            scope.Pulse(111);
            Assert.That(h.Time.ForegroundThrough, Is.EqualTo(1000));
            Assert.That(h.Service.Save(scope.Root.Save, SaveReason.ManualDev), Is.True,
                "The explicit barrier publishes captured time before checking durable acceptance");
            Assert.That(scope.Root.Save.livingDungeon.Scheduler.AcceptedThrough, Is.EqualTo(1000));
            Assert.That(scope.Root.Save.structureRuntime.ManaReserve, Is.EqualTo(wallet));
            var clock = new Clock { Seconds = 111 };
            var time = new TimeService(new SimpleLogger(false), h.Inputs.Bootstrap.tickSeconds,
                h.Inputs.Bootstrap.timeRules.detectClockSkewSeconds, clock, () => 0);
            time.BeginRecoveryForeground(h.Inputs.TwoFloor.UnitsPerSecond);
            var reopened = CreateService(h.F, h.Inputs, time);
            var current = reopened.LoadOrCreate("h1f4-known-stall-reopen", out var reason);
            Assert.That(current, Is.Not.Null, reason);
            Assert.That(current.timeProvenance.Episode, Is.Null);
            Assert.That(current.livingDungeon.Scheduler.AcceptedThrough, Is.EqualTo(1000));
            Assert.That(current.structureRuntime.ManaReserve, Is.EqualTo(wallet));
        }
        [TestCase(false)] [TestCase(true)]
        public void DormantOrdinaryRetryOrCommittedCandidateProofClosesOnlyTheZeroPrefix(bool uncertain)
        {
            var h = new Harness(); h.Start(); h.Accept(100); h.Accept(102); h.Accept(105);
            var fs = new ObservedFileSystem(h.F.FileSystem);
            var service = CreateService(h.F, h.Inputs, h.Time, fs);
            var current = service.LoadOrCreate("h1f4-dormant-acknowledgement", out var reason);
            Assert.That(current, Is.Not.Null, reason); h.Time.AttachSave(current);
            service.CanonicalRuntimePublished += value => current = value;
            double wallet = current.structureRuntime.ManaReserve;
            current.lastPausedUtcUnix = 104;
            if (uncertain) fs.InterruptReplacement = true;
            else h.F.FileSystem.EnableTargetedFailure(Faults.OperationType.Write,
                paths => paths[0].EndsWith(".candidate", StringComparison.Ordinal), 1, false);
            Assert.That(service.Save(current, SaveReason.StateChange), Is.False);
            fs.InterruptReplacement = false; h.F.FileSystem.DisableFailure(); h.Wall.Seconds = 110;
            if (uncertain) {
                int writes = h.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Write);
                int replaces = h.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Replace);
                var proof = service.ResolveUncertainRecoveryPublication();
                Assert.That(proof.IsSuccess, Is.True, proof.Reason);
                Assert.That(h.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Write), Is.EqualTo(writes));
                Assert.That(h.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Replace), Is.EqualTo(replaces));
            } else Assert.That(service.Save(current, SaveReason.StateChange), Is.True);
            Assert.That(current.livingDungeon.IsDormant, Is.True);
            Assert.That(current.structureRuntime.ManaReserve, Is.EqualTo(wallet));
            Assert.That(current.timeProvenance.AccountedBoundary, Is.EqualTo(new UnixTimePoint(105, 0)));
            Assert.That(h.Time.HasDeferredRecovery, Is.False);
            Assert.That(h.Time.ForegroundThrough, Is.Zero);
            h.Wall.Seconds = 111;
            var cut = h.Time.CaptureForegroundObservation(service.CanonicalSession);
            Assert.That(cut.CapturedThrough, Is.EqualTo(1000));
            Assert.That(cut.AcceptedThrough, Is.EqualTo(-1));
        }
        [TestCase(false)] [TestCase(true)]
        public void LifecycleObservationDuringOrdinaryPublicationCannotStartAnotherWriter(bool disable)
        {
            var h = new Harness(); h.Start(); h.Accept(100); h.Accept(102); h.Accept(105);
            using var scope = new RootScope(h); scope.Pulse(105);
            var fs = new ObservedFileSystem(h.F.FileSystem);
            var service = CreateService(h.F, h.Inputs, h.Time, fs);
            var current = service.LoadOrCreate("h1f4-ordinary-reentrancy", out var reason);
            Assert.That(current, Is.Not.Null, reason); h.Time.AttachSave(current);
            scope.Rebind(service, h.Time, current); current.lastPausedUtcUnix = 104;
            int before = h.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Write);
            int callbacks = 0;
            fs.AfterFlush = () => {
                if (callbacks++ == 0) { if (disable) scope.Disable(106); else scope.Focus(false, 106); }
            };
            Assert.That(service.Save(current, SaveReason.StateChange), Is.True);
            Assert.That(callbacks, Is.GreaterThan(0));
            scope.Pulse(106);
            Assert.That(h.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Write), Is.EqualTo(before + 2));
            Assert.That(scope.Root.Save.timeProvenance.AccountedBoundary, Is.EqualTo(new UnixTimePoint(105, 0)));
            Assert.That(scope.Root.Save.livingDungeon.Scheduler.AcceptedThrough, Is.Zero);
            Assert.That(h.Time.HasDeferredBackground, Is.True);
            Assert.That(h.Time.ForegroundThrough, Is.EqualTo(1000));
        }
        [Test] public void KnownForegroundStallThenObservedBackgroundGrantsOnlyItsEligibleTimeAndReopens()
        {
            var h = new Harness(); h.Start(); h.Accept(100); h.Accept(102); h.Accept(105);
            using var scope = new RootScope(h); scope.Pulse(105);
            double wallet = scope.Root.Save.structureRuntime.ManaReserve;
            scope.Root.Save.lastPausedUtcUnix = 104;
            h.F.FileSystem.EnableTargetedFailure(Faults.OperationType.Write,
                paths => paths[0].EndsWith(".candidate", StringComparison.Ordinal), 1, false);
            Assert.That(h.Service.Save(scope.Root.Save, SaveReason.StateChange), Is.False);
            h.F.FileSystem.DisableFailure();
            scope.Pulse(110); // Five known stalled foreground seconds: no grant or automatic retry.
            Assert.That(h.Time.HasForegroundPersistenceStall, Is.True);
            scope.Focus(false, 110); // Explicit lifecycle retry proves the held foreground prefix.
            Assert.That(h.Time.RecoveryClockActive, Is.False);
            Assert.That(h.Time.HasDeferredBackground, Is.True);
            int writes = h.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Write);
            scope.Pulse(115);
            Assert.That(h.F.FileSystem.Operations.Count(o => o.Type == Faults.OperationType.Write), Is.EqualTo(writes));
            Assert.That(scope.Root.Save.structureRuntime.ManaReserve, Is.EqualTo(wallet));
            scope.Focus(true, 120);
            Assert.That(h.Time.RecoveryClockActive, Is.True);
            Assert.That(h.Time.RecoveryOriginalEligible100ns, Is.EqualTo(100000000));
            scope.Pulse(120);
            Assert.That(scope.Root.Save.timeProvenance.Episode.EntryContext, Is.EqualTo(RecoveryEpisode.KnownBackground));
            double original = h.Mana.ResolveRecoveryDuration(scope.Root.Save, h.Inputs.Configuration, 100000000, false).WalletAfter;
            scope.Pulse(121);
            Assert.That(scope.Root.Save.structureRuntime.ManaReserve, Is.EqualTo(original));
            double residual = h.Mana.ResolveRecoveryDuration(scope.Root.Save, h.Inputs.Configuration, 20000000, false).WalletAfter;
            scope.Pulse(122);
            Assert.That(scope.Root.Save.structureRuntime.ManaReserve, Is.EqualTo(residual));
            Assert.That(scope.Root.Save.timeProvenance.Episode, Is.Null);
            Assert.That(scope.Root.Save.livingDungeon.Scheduler.AcceptedThrough, Is.Zero);
            Assert.That(h.Service.RecoveryReport.Complete, Is.True);
            Assert.That(h.Service.RecoveryReport.Eligible100ns, Is.EqualTo(120000000), "The five known stalled seconds are excluded");
            var clock = new Clock { Seconds = 130 };
            var time = new TimeService(new SimpleLogger(false), h.Inputs.Bootstrap.tickSeconds,
                h.Inputs.Bootstrap.timeRules.detectClockSkewSeconds, clock, () => 0);
            time.BeginRecoveryForeground(h.Inputs.TwoFloor.UnitsPerSecond);
            var reopened = CreateService(h.F, h.Inputs, time);
            var current = reopened.LoadOrCreate("h1f4-background-after-stall-reopen", out var reason);
            Assert.That(current, Is.Not.Null, reason);
            Assert.That(current.structureRuntime.ManaReserve, Is.EqualTo(residual));
            time.BindLoadedForegroundHorizon(current.livingDungeon.Scheduler.AcceptedThrough);
            reopened.BeginCanonicalRecovery(current);
            Assert.That(time.RecoveryOriginalEligible100ns, Is.EqualTo(80000000)); // Only the unrecorded W=122 -> R=130 suffix.
            Assert.That(time.ForegroundThrough, Is.Zero);
        }
        [Test] public void RootRetainsOneBackgroundObligationUntilObservedReturnAndBlocksActions()
        {
            var h = new Harness(); h.Start(); h.Accept(100); h.Accept(102); h.Accept(105);
            using var scope = new RootScope(h); scope.Focus(false, 106);
            Assert.That(h.Time.HasDeferredRecovery, Is.True); Assert.That(h.Time.RecoveryClockActive, Is.False);
            var before = h.F.FileSystem.ReadAllBytes(h.Service.SavePath);
            scope.Pulse(110); scope.Pulse(115); scope.Pulse(120);
            CollectionAssert.AreEqual(before, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
            Assert.That(h.Service.Save(h.Current, SaveReason.ManualDev), Is.False);
            scope.Focus(true, 120);
            Assert.That(h.Time.RecoveryClockActive, Is.True);
            scope.Pulse(120); scope.Pulse(121); scope.Pulse(122);
            Assert.That(scope.Root.Save.timeProvenance.Episode, Is.Null); Assert.That(h.Time.HasDeferredRecovery, Is.False);
            Assert.That(h.Time.ForegroundThrough, Is.EqualTo(1000), "Only the full foreground prefix before focus loss advances adventurers.");
        }
        [Test] public void RootDoesNotCreateRecoveryEpisodesEveryFrameWhileBootRemainsBackground()
        {
            var h = new Harness(); h.Start(); h.Time.SetForegroundFocus(false);
            using var scope = new RootScope(h, bootPending: true);
            scope.Pulse(100); scope.Pulse(102); scope.Pulse(105);
            Assert.That(h.Time.HasDeferredRecovery, Is.True); Assert.That(h.Time.RecoveryClockActive, Is.False);
            var before = h.F.FileSystem.ReadAllBytes(h.Service.SavePath);
            scope.Pulse(110); scope.Pulse(120);
            CollectionAssert.AreEqual(before, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
            Assert.That(scope.Root.GameplayServicesInitializedForTests, Is.False);
            Assert.That(h.Time.ForegroundThrough, Is.Zero);
        }
        [TestCase(false)]
        [TestCase(true)]
        public void AcceptedTicksAndResearchDrainAcrossTwoCrashesWithoutReplayingClosedPrefix(bool paid)
        {
            var h = new Harness(paidResearch: paid); h.Start(); h.Accept(100); h.Accept(102); h.Accept(105);
            // A declared synthetic prior confirmed record supplies this fixture's
            // Research prerequisite. It is never historical producer evidence.
            h.Current.runHistory.NextRunSequence = 2;
            h.Current.runHistory.AppendOutcome(new RunOutcomeRecord { RunId = "run-1" }, 5);
            Assert.That(h.Service.Save(h.Current, SaveReason.StateChange), Is.True);
            using var scope = new RootScope(h);
            if (paid) {
                h.Current.structureRuntime.ManaReserve = 1000;
                Assert.That(h.Service.Save(h.Current, SaveReason.StateChange), Is.True);
            }
            var started = paid ? scope.Root.StartConfiguredPaidResearch() : scope.Root.StartUnpaidResearchForTests();
            Assert.That(started.Succeeded, Is.True, started.FeedbackLocalizationKey);
            string startedRule = scope.Root.Save.researchProgress.RuleSourceIdUsed;
            var ticks = new List<long>(); var passive = scope.PassiveTick;
            void Tick(SaveData candidate, long tick) { ticks.Add(tick); passive(candidate, tick); }
            h.Wall.Seconds = 2105;
            var accepted = h.Service.AdvanceForeground(h.Current, h.Time.CaptureForegroundObservation(h.Service.CanonicalSession),
                h.Inputs.Bootstrap.tickSeconds, Tick);
            Assert.That(accepted.IsSuccess, Is.True, accepted.Reason);
            long acceptedHorizon = h.Current.livingDungeon.Scheduler.AcceptedThrough;
            long firstClosed = h.Current.livingDungeon.Scheduler.ClosedThrough;
            long firstTicks = h.Current.totalTicks;
            Assert.That(acceptedHorizon, Is.EqualTo(2000000)); Assert.That(firstClosed, Is.LessThan(acceptedHorizon));
            Assert.That(h.Current.researchProgress.CompletionPending, Is.True);

            SaveService Open(Clock clock, out TimeService time, out SaveData current, out CanonicalOfflinePassiveManaService mana) {
                time = new TimeService(new SimpleLogger(false), 10, 300, clock, () => 0);
                time.BeginRecoveryForeground(h.Inputs.TwoFloor.UnitsPerSecond);
                var replayInputs = paid ? PaidBundle(h.F, updatedDefault: true) : h.Inputs;
                Assert.That(replayInputs.Identity.Digest, Is.EqualTo(h.Inputs.Identity.Digest));
                if (paid) {
                    Assert.That(replayInputs.ResearchTiming.Select(h.Inputs.Configuration.MvpFirstSessionObjective.AnalysisResearchProjectId,
                        out var selected), Is.Null);
                    Assert.That(selected.Reference, Is.Not.EqualTo(startedRule));
                }
                mana = CreateRecoveryMana(h.F, replayInputs);
                var service = CreateService(h.F, replayInputs, time);
                current = service.LoadOrCreate("accepted-reopen", out var reason); Assert.That(current, Is.Not.Null, reason);
                Assert.That(time.RetainedRecoveryEntry, Is.Null, "Authority must be established before a new entry observation.");
                time.BindLoadedForegroundHorizon(current.livingDungeon.Scheduler.AcceptedThrough);
                scope.Rebind(service, time, current); service.BeginCanonicalRecovery(current); return service;
            }
            void Step(SaveService service, CanonicalOfflinePassiveManaService mana, Clock clock, long at) {
                clock.Seconds = at;
                var result = service.AdvanceCanonicalRecovery(scope.Root.Save, mana, Tick);
                Assert.That(result.IsSuccess, Is.True, result.Reason);
                Assert.That(scope.Root.Save.livingDungeon.Scheduler.AcceptedThrough, Is.EqualTo(acceptedHorizon));
            }
            var one = new Clock { Seconds = 2200 };
            var first = Open(one, out _, out var firstSave, out var firstMana);
            Assert.That(firstSave.totalTicks, Is.EqualTo(firstTicks)); Assert.That(firstSave.livingDungeon.Scheduler.ClosedThrough, Is.EqualTo(firstClosed));
            Step(first, firstMana, one, 2200); Assert.That(scope.Root.Save.timeProvenance.Episode.Entry.Seconds, Is.EqualTo(2200));
            Assert.That(scope.Root.Save.totalTicks, Is.EqualTo(firstTicks), "Entry publication precedes any drain.");
            Step(first, firstMana, one, 2201);
            long secondClosed = scope.Root.Save.livingDungeon.Scheduler.ClosedThrough;
            Assert.That(secondClosed, Is.GreaterThan(firstClosed).And.LessThan(acceptedHorizon));
            long secondTicks = scope.Root.Save.totalTicks;

            var two = new Clock { Seconds = 2300 };
            var second = Open(two, out var secondTime, out var secondSave, out var secondMana);
            Assert.That(secondTime.RetainedRecoveryEntry, Is.Null);
            Assert.That(secondSave.timeProvenance.Episode.Entry.Seconds, Is.EqualTo(2200));
            Assert.That(secondSave.totalTicks, Is.EqualTo(secondTicks)); Assert.That(secondSave.livingDungeon.Scheduler.ClosedThrough, Is.EqualTo(secondClosed));
            int pumps = 0;
            while (!scope.Root.Save.livingDungeon.IsClosed && pumps++ < 10) Step(second, secondMana, two, 2300 + pumps);
            Assert.That(scope.Root.Save.livingDungeon.IsClosed, Is.True);
            Assert.That(scope.Root.Save.totalTicks, Is.EqualTo(200));
            CollectionAssert.AreEqual(Enumerable.Range(1, 200).Select(n => (long)n).ToArray(), ticks);
            Assert.That(scope.Root.Save.timeProvenance.Episode.Phase, Is.EqualTo(RecoveryEpisode.OriginalPending));
            Assert.That(scope.Root.Save.timeProvenance.Episode.OriginalEligible100ns, Is.EqualTo(950000000));
            Assert.That(scope.Root.ClaimConfiguredPlayerResearch().Succeeded, Is.False, "Recovery still owns the action barrier.");
            if (paid) {
                two.Seconds = 2310;
                var predecessor = h.F.FileSystem.ReadAllBytes(second.SavePath);
                var rejected = second.AdvanceCanonicalRecovery(scope.Root.Save, h.Mana, Tick);
                Assert.That(rejected.IsSuccess, Is.False);
                Assert.That(rejected.Reason, Is.EqualTo(RecoveryEpisode.Invalid));
                CollectionAssert.AreEqual(predecessor, h.F.FileSystem.ReadAllBytes(second.SavePath));
            }
            double originalWallet = secondMana.ResolveRecoveryDuration(scope.Root.Save, h.Inputs.Configuration, 950000000, false).WalletAfter;
            Step(second, secondMana, two, 2310);
            Assert.That(scope.Root.Save.structureRuntime.ManaReserve, Is.EqualTo(originalWallet));
            Assert.That(scope.Root.Save.timeProvenance.Episode.ResidualEligible100ns, Is.EqualTo(1100000000));
            double residualWallet = secondMana.ResolveRecoveryDuration(scope.Root.Save, h.Inputs.Configuration, 1110000000, false).WalletAfter;
            Step(second, secondMana, two, 2311);
            Assert.That(scope.Root.Save.structureRuntime.ManaReserve, Is.EqualTo(residualWallet));
            Assert.That(scope.Root.Save.timeProvenance.Episode, Is.Null);
            Assert.That(secondTime.ForegroundThrough, Is.EqualTo(acceptedHorizon), "UTC recovery never creates new adventurer time.");
            if (paid) {
                Assert.That(scope.Root.Save.researchProgress.ProgressUnits, Is.EqualTo(120000));
                Assert.That(scope.Root.Save.researchProgress.RuleSourceIdUsed, Is.EqualTo(startedRule));
            }
            Assert.That(scope.Root.ClaimConfiguredPlayerResearch().Succeeded, Is.True);
            string project = h.Inputs.Configuration.MvpFirstSessionObjective.AnalysisResearchProjectId;
            Assert.That(scope.Root.Save.completedResearch.ProjectIds.Count(p => p == project), Is.EqualTo(1));
            var once = h.F.FileSystem.ReadAllBytes(second.SavePath);
            Assert.That(scope.Root.ClaimConfiguredPlayerResearch().Succeeded, Is.False);
            CollectionAssert.AreEqual(once, h.F.FileSystem.ReadAllBytes(second.SavePath));
        }

        [Test] public void ActualAtomicEntryOriginalAndResidualCloseOneCanonicalOwner()
        {
            var h = new Harness(); h.Start(); var r = h.Time.RetainedRecoveryEntry.WallEndpoint;
            h.Accept(100); Assert.That(h.Current.timeProvenance.Episode.Phase, Is.EqualTo(RecoveryEpisode.OriginalPending));
            double original = h.Mana.ResolveRecoveryDuration(h.Current, h.Inputs.Configuration, 990000000, false).WalletAfter;
            h.Accept(102); Expected(h, original);
            Assert.That(h.Current.timeProvenance.Episode.Phase, Is.EqualTo(RecoveryEpisode.ResidualPending));
            Assert.That(h.Current.timeProvenance.Episode.Entry, Is.EqualTo(r));
            double residual = h.Mana.ResolveRecoveryDuration(h.Current, h.Inputs.Configuration, 50000000, false).WalletAfter;
            h.Accept(105); Expected(h, residual);
            Assert.That(h.Current.timeProvenance.Episode, Is.Null); Assert.That(h.Time.RecoveryClockActive, Is.False);
            Assert.That(h.Current.timeProvenance.AccountedBoundary.Seconds, Is.EqualTo(105));
            Assert.That(h.Current.timeProvenance.RecoveryContextSha256, Is.EqualTo(h.Inputs.Identity.Digest));
            Assert.That(h.Time.ForegroundThrough, Is.Zero);
        }
        [TestCase(Faults.OperationType.Write, 2)]
        [TestCase(Faults.OperationType.Replace, 1)]
        [TestCase(Faults.OperationType.Flush, 1)]
        public void OriginalRollbackRetainsEntryAndPaysExactlyOnceAfterRetry(Faults.OperationType operation, int occurrence)
        {
            var h = new Harness(); h.Start(); h.Accept(100);
            var before = h.F.FileSystem.ReadAllBytes(h.Service.SavePath);
            double original = h.Mana.ResolveRecoveryDuration(h.Current, h.Inputs.Configuration, 990000000, false).WalletAfter;
            h.F.FileSystem.EnableFailure(operation, occurrence);
            var failed = h.Step(102); Assert.That(failed.IsSuccess, Is.False);
            Assert.That(failed.Reason, Is.EqualTo(DetachedCanonicalWriteAuthority.AtomicSaveFailedReason));
            CollectionAssert.AreEqual(before, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
            h.F.FileSystem.DisableFailure(); h.Accept(110); Expected(h, original);
            Assert.That(h.Current.timeProvenance.Episode.Entry.Seconds, Is.EqualTo(100));
            double residual = h.Mana.ResolveRecoveryDuration(h.Current, h.Inputs.Configuration, 40000000, false).WalletAfter;
            h.Accept(112); Expected(h, residual); Assert.That(h.Current.timeProvenance.Episode, Is.Null);
            Assert.That(h.Service.RecoveryReport.Complete, Is.True);
            Assert.That(h.Service.RecoveryReport.Eligible100ns, Is.EqualTo(1030000000));
        }
        [TestCase(Faults.OperationType.Write, 2)]
        [TestCase(Faults.OperationType.Replace, 1)]
        [TestCase(Faults.OperationType.Flush, 1)]
        public void ResidualRollbackNeverCommitsFailedGrantOrForegroundStall(Faults.OperationType operation, int occurrence)
        {
            var h = new Harness(); h.Start(); h.Accept(100); h.Accept(102);
            var before = h.F.FileSystem.ReadAllBytes(h.Service.SavePath);
            double residual = h.Mana.ResolveRecoveryDuration(h.Current, h.Inputs.Configuration, 40000000, false).WalletAfter;
            h.F.FileSystem.EnableFailure(operation, occurrence); var failed = h.Step(104);
            Assert.That(failed.IsSuccess, Is.False); Assert.That(failed.Reason, Is.EqualTo(DetachedCanonicalWriteAuthority.AtomicSaveFailedReason));
            CollectionAssert.AreEqual(before, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
            h.F.FileSystem.DisableFailure(); h.Accept(110); Expected(h, residual);
            Assert.That(h.Current.timeProvenance.Episode, Is.Null); Assert.That(h.Time.ForegroundThrough, Is.Zero);
        }
        [TestCase(false)] [TestCase(true)]
        public void BothPendingPhasesRejectChangedHealthContextBeforeAnyEffect(bool originalComplete)
        {
            var h = new Harness(); h.Start(); h.Accept(100); if (originalComplete) h.Accept(102);
            var before = h.F.FileSystem.ReadAllBytes(h.Service.SavePath); var bytes = Inputs();
            bytes[0] = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes[0]).Replace("\"MaxHealth\": 8,", "\"MaxHealth\": 10,"));
            var changed = Bundle(h.F, bytes); var clock = new Clock();
            var time = new TimeService(new SimpleLogger(false), 10, 300, clock, () => 0); time.BeginRecoveryForeground(changed.TwoFloor.UnitsPerSecond);
            var other = CreateService(h.F, changed, time);
            Assert.That(other.LoadOrCreate("changed-context", out _), Is.Null);
            Assert.That(time.RetainedRecoveryEntry, Is.Null); Assert.That(time.RecoveryClockActive, Is.False);
            CollectionAssert.AreEqual(before, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
        }
        [Test] public void OrdinaryMetadataCannotBypassEpisodeAndRetainsClosedWAndContext()
        {
            var h = new Harness(); h.Start(); h.Accept(100);
            Assert.That(h.Service.Save(h.Current, SaveReason.Boot), Is.False);
            h.Accept(102); h.Accept(105); h.Wall.Seconds = 120;
            Assert.That(h.Service.Save(h.Current, SaveReason.StateChange), Is.True);
            Assert.That(h.Current.timeProvenance.AccountedBoundary.Seconds, Is.EqualTo(105));
            Assert.That(h.Current.timeProvenance.RecoveryContextSha256, Is.EqualTo(h.Inputs.Identity.Digest));
        }
        [Test] public void FrozenSixteenCannotBeOpenedAsWritableSeventeen()
        {
            var h = new Harness(); var old = (byte[])h.F.FrozenSixteen.Clone();
            Assert.That(DetachedCanonicalSaveSession.Open(old, h.F.Context, h.F.Profile).IsSuccess, Is.False);
            var frozen = DetachedCompleteSaveContract.ParseValidateFrozenSchemaSixteenAndRoundTrip(old, h.F.Context);
            Assert.That(frozen.IsValid, Is.True); Assert.That(frozen.CurrentTargetValidated, Is.False);
            CollectionAssert.AreEqual(old, frozen.GetBytes());
        }
        [Test] public void CorruptSourceCannotCaptureEntryOrBeReplacedByNativeCreation()
        {
            var h = new Harness(); var bad = Encoding.UTF8.GetBytes("{bad"); h.F.FileSystem.Seed(h.Service.SavePath, bad);
            var clock = new Clock(); var time = new TimeService(new SimpleLogger(false), 10, 300, clock, () => 0);
            time.BeginRecoveryForeground(h.Inputs.TwoFloor.UnitsPerSecond); var service = CreateService(h.F, h.Inputs, time);
            Assert.That(service.LoadOrCreate("corrupt-source", out _), Is.Null);
            Assert.That(time.RetainedRecoveryEntry, Is.Null); Assert.That(time.RecoveryClockActive, Is.False);
            CollectionAssert.AreEqual(bad, h.F.FileSystem.ReadAllBytes(h.Service.SavePath));
        }
    }
}
#endif
