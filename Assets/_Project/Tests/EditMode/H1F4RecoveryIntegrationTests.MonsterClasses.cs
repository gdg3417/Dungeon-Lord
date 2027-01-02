#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // The save format of the monster classes (step 2): a monster with a class in a real save, and dungeons of the format before it.
    public partial class H1F4RecoveryIntegrationTests
    {
        const string GoblinArcher = "combat.profile.monster.goblin_archer";

        // Changes the memory of a running dungeon directly. The player gets a class in another way.
        static void ChangeMonsters(OccupiedRootBench bench, Func<MonsterContinuityState, MonsterContinuityState> change)
        {
            const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
            object state = typeof(FineDetachedForeground).GetField("confirmed", any).GetValue(bench.Coordinator());
            var field = state.GetType().GetField("Continuity", any);
            field.SetValue(state, change((MonsterContinuityState)field.GetValue(state)));
        }

        static MonsterContinuityState AsArcher(MonsterContinuityState monsters, int visit) => new MonsterContinuityState(monsters.Records.Select(record =>
            new MonsterContinuityRecord(record.AssignmentId, record.Level, 6, false, new MonsterInvestment(record.Investment.BaseMana, 1,
                record.Investment.MarginalMana, new[] { new ProfilePayment(GoblinArcher, 12) }), false, GoblinArcher,
                visit == 0 ? null : new MonsterVisit(visit, 1, 2, 3, 0, 0, 0, NoAttackReason.None))).ToArray(),
            true, true, new[] { new MonsterAchievement("achievement.goblin_archer.damaging_hits", 7) });

        // The Archer shoots from afar with its own values. A dungeon that is saved and opened every second plays the same as one
        // that never stops.
        [Test, Timeout(600000)]
        public void H1FineAMonsterWithAClassFightsTheSameAfterEveryReopening()
        {
            var bench = OccupiedRootBench.Build();
            ChangeMonsters(bench, monsters => AsArcher(monsters, 0));
            bench.Save();
            var saved = bench.Coordinator().NativeContinuity;
            Assert.That(saved.Records.Single().ActiveProfile, Is.EqualTo(GoblinArcher));
            Assert.That(saved.Achievements.Single().Count, Is.EqualTo(7));
            var twin = bench.Twin();
            Assert.That(bench.Admit(), Is.True); Assert.That(twin.Admit(), Is.True);
            int shots = 0; bool far = false;
            for (int second = 0; second < 90 && shots < 2; second++)
            {
                bench.Observe(); twin.Observe();
                bench.AssertSameExecution(twin);
                foreach (var party in OccupiedRootBench.ConfirmedExpeditions(twin.Coordinator()).Values)
                {
                    const BindingFlags any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
                    if (!(party.GetType().GetField("Combat", any).GetValue(party) is FineActualCombat fight)) continue;
                    var monster = fight.RootBindings.Single(item => item.Defender).Binding;
                    Assert.That(monster.Profile, Is.EqualTo(GoblinArcher));
                    Assert.That(monster.Attack.Delivery, Is.EqualTo(FineDeliveryKind.Projectile));
                    far = true;
                }
                shots = far ? shots + 1 : 0;
            }
            Assert.That(far, Is.True, "The party met the Archer.");
            Assert.That(bench.Coordinator().NativeContinuity.Records.Single().ActiveProfile, Is.EqualTo(GoblinArcher));
        }

        static IEnumerable<FineActualCombat> FightsOf(OccupiedRootBench bench) => LiveParties(bench.Dungeon.Core)
            .Select(party => PartyField<FineActualCombat>(party, "Combat")).Where(fight => fight != null);

        // Which abilities last on somebody now, as the fight itself has them.
        static IEnumerable<string> LastingIn(FineActualCombat fight)
        {
            var effects = (Dictionary<(string Friend, string Ability), (string Source, int LastRound)>)typeof(FineActualCombat).GetField("effects", TimedAny).GetValue(fight);
            return effects.Keys.Select(key => key.Ability);
        }

        // Plays one visit. The dungeon is saved whole and opened again after every single round of its fights, and must then be the
        // same as a twin that never stops. Returns after how many rounds each ability was among what was saved.
        static Dictionary<string, int> PlayAVisitReopenedAfterEveryRound(OccupiedRootBench bench, out int rounds)
        {
            bench.Save();
            var twin = bench.Twin();
            Assert.That(bench.Admit(), Is.True); Assert.That(twin.Admit(), Is.True);
            int run = RunOf(OnlyParty(bench));
            var saved = new Dictionary<string, int>(StringComparer.Ordinal);
            rounds = 0;
            int before = 0;
            bench.Saves = false;
            for (int tenth = 0; Inside(bench, run); tenth++)
            {
                Assert.That(tenth, Is.LessThan(3000));
                Play(bench, 100); Play(twin, 100);
                int now = FightsOf(twin).Select(fight => fight.CompletedRounds).DefaultIfEmpty(0).Sum();
                Assert.That(FightsOf(bench).Select(fight => fight.CompletedRounds).DefaultIfEmpty(0).Sum(), Is.EqualTo(now));
                if (now == before) continue;
                Assert.That(now, Is.EqualTo(before + 1).Or.EqualTo(0), "No round is left out.");
                before = now;
                if (now == 0) continue;
                rounds++;
                bench.Save();
                bench.AssertSameExecution(twin);
                foreach (string ability in FightsOf(bench).SelectMany(LastingIn).Distinct()) saved[ability] = saved.TryGetValue(ability, out int count) ? count + 1 : 1;
            }
            bench.Save();
            bench.AssertSameExecution(twin);
            return saved;
        }

        // F3 of Review 7: the help of a Shaman and the raised shield of a Boneguard, in one fight of a complete dungeon.
        [Test, Timeout(900000)]
        public void H1FineAFightWithAShamanAndABoneguardIsTheSameWhenItIsReopenedAfterEveryRound()
        {
            const string shaman = "combat.profile.monster.goblin_shaman", boneguard = "combat.profile.monster.boneguard";
            var bench = OccupiedRootBench.Build(single: true, learned: new[] { "research.project.goblin_shaman", "research.project.skeleton_warrior", "research.project.boneguard" });
            Spend(bench, 900);
            string room = FirstRoom(bench), floor = bench.First;
            Change(bench, BuyItems(bench, floor, Purchase(room, MonsterCategory, Goblin, 9, 12), Purchase(room, MonsterCategory, Skeleton, 12, 9), Purchase(room, LootCategory, Cache, 16, 16)));
            string goblin = At(bench, floor, 9, 12), bones = At(bench, floor, 12, 9);
            Change(bench, Raise(bench, floor, bones, Skeleton, 1, 4));
            Change(bench, TakeClass(bench, floor, goblin, Goblin, 1, null, shaman));
            Change(bench, TakeClass(bench, floor, bones, Skeleton, 4, null, boneguard));
            Spend(bench, 900);
            var saved = PlayAVisitReopenedAfterEveryRound(bench, out int rounds);
            TestContext.WriteLine("EVERY ROUND rounds=" + rounds + " " + string.Join(" ", saved.OrderBy(item => item.Key, StringComparer.Ordinal).Select(item => item.Key + "=" + item.Value)));
            foreach (string id in new[] { goblin, bones }) TestContext.WriteLine(string.Join(",", MonsterOf(bench, id).LatestVisit.Numbers));
            Assert.That(saved.Keys, Is.EquivalentTo(new[] { "ability.shaman_support", "ability.shield_brace" }));
        }

        // A visit that has not begun, more than an achievement needs, and a class of another kind: the dungeon is not saved, and the
        // save before stays.
        [Test, Timeout(600000)]
        public void H1FineAnImpossibleMemoryOfAMonsterIsNeverSaved()
        {
            var bench = OccupiedRootBench.Build();
            var monsters = bench.Coordinator().NativeContinuity;
            byte[] before = File.ReadAllBytes(bench.Path);
            foreach (var (what, wrong) in new (string, Func<MonsterContinuityState>)[] {
                ("a visit that has not begun", () => AsArcher(monsters, 1)),
                ("too many hits", () => new MonsterContinuityState(AsArcher(monsters, 0).Records, true, true, new[] { new MonsterAchievement("achievement.goblin_archer.damaging_hits", 31) })),
                ("never paid", () => AsArcher(monsters, 0).With(AsArcher(monsters, 0).Records.Select(record => new MonsterContinuityRecord(record.AssignmentId, 1, 6, false,
                    monsters.Records.Single().Investment, false, GoblinArcher)))) })
            {
                ChangeMonsters(bench, _ => wrong());
                Assert.Catch<Exception>(() => bench.Save(), what);
                CollectionAssert.AreEqual(before, File.ReadAllBytes(bench.Path), what);
            }
            ChangeMonsters(bench, _ => AsArcher(monsters, 0));
            bench.Save();
        }

        // ---- Dungeons of the format before ----

        const string OldDungeons = "Assets/_Project/Tests/EditMode/native-save-format-";

        // Real dungeons of the game before the classes (3), one with a party inside and one without its first room, one of the game before
        // the reports (4), one of the game before the bosses (5), and one of the game before the goals of the visitors (6).
        static Dictionary<string, byte[]> OldDungeon(string name, int format)
        {
            using var zip = ZipFile.OpenRead(OldDungeons + format + ".zip");
            return zip.Entries.Where(entry => entry.FullName.StartsWith(name + "/", StringComparison.Ordinal) && entry.Name.Length != 0).ToDictionary(
                entry => entry.FullName.Substring(name.Length + 1), entry =>
                {
                    using var stream = entry.Open(); var bytes = new MemoryStream(); stream.CopyTo(bytes); return bytes.ToArray();
                });
        }

        [TestCase("played", 3)] [TestCase("without-a-room", 3)] [TestCase("played", 4)] [TestCase("played", 5)] [TestCase("played", 6)] [Timeout(600000)]
        public void H1FineADungeonOfTheFormatBeforeIsKeptAndANewOneStarts(string name, int format)
        {
            var bench = OccupiedRootBench.Build(single: true);
            Release(bench.Path);
            string path = bench.Path, directory = Path.GetDirectoryName(path), receipt = path + ".fine-input.receipt";
            var old = OldDungeon(name, format);
            Assert.That(old.ContainsKey("save.json"), Is.True); Assert.That(old.Keys.Any(key => key.Contains(".fine-records/")), Is.EqualTo(name == "played"));
            RestoreDirectory(directory, old);
            var setup = PreviewSetup(bench, new LiveClock(1));

            // Damage in the document or its receipt: never taken for a healthy older dungeon.
            void Flip(string file, int at) { byte[] bytes = File.ReadAllBytes(file); bytes[at] ^= 1; File.WriteAllBytes(file, bytes); }
            var named = FineAcceptedInputReceipt.Read(old["save.json.fine-input.receipt"], anyRules: true);
            string plain = System.Text.Encoding.GetEncoding(28591).GetString(old["save.json.fine-input.receipt"]);
            bool OfTheOneBefore(int at) => new[] { named.Predecessor, named.PreviousReceipt }.Any(value => !string.IsNullOrEmpty(value) &&
                plain.IndexOf(value, StringComparison.Ordinal) is var from && from >= 0 && at >= from && at < from + value.Length);
            var cases = new List<(string What, Action Damage)> {
                ("the document is empty", () => File.WriteAllBytes(path, Array.Empty<byte>())), ("the document is gone", () => File.Delete(path)),
                ("the document has a second end", () => File.WriteAllBytes(path, old["save.json"].Concat(new byte[] { 32 }).ToArray())),
                ("the receipt is gone", () => File.Delete(receipt)) };
            for (int part = 0; part < 16; part++)
            {
                int inDocument = (int)((old["save.json"].Length - 1L) * part / 15), inReceipt = (old["save.json.fine-input.receipt"].Length - 1) * part / 15;
                cases.Add(("the document is damaged at " + inDocument, () => Flip(path, inDocument)));
                if (!OfTheOneBefore(inReceipt)) cases.Add(("the receipt is damaged at " + inReceipt, () => Flip(receipt, inReceipt)));
            }
            foreach (var (what, damage) in cases)
            {
                RestoreDirectory(directory, old);
                damage();
                var damaged = DirectoryState(directory);
                var refused = Trouble(setup);
                Assert.That((refused.Reason == FineStoreReason.OtherRules, refused.KeepsSave, refused.CanStartOver), Is.EqualTo((false, false, false)), what);
                AssertSameState(damaged, DirectoryState(directory));
            }

            RestoreDirectory(directory, old);
            var trouble = Trouble(setup);
            Assert.That((trouble.Reason, trouble.CanStartOver, trouble.KeepsSave, trouble.Copy == null), Is.EqualTo((FineStoreReason.OtherRules, true, true, true)), trouble.Diagnostic);
            AssertSameState(old, WithoutKept(DirectoryState(directory)));
            Assert.That(NativePlay.StartOver(setup, out string diagnostic), Is.Null, diagnostic);
            AssertSameState(old, Kept(FineStorePaths.OtherRules(path, 1)));
            var play = OpenPreview(setup);
            Assert.That(play.IsNew, Is.True); Assert.That(play.StartTrouble, Is.Null);
            Assert.That(play.Close(), Is.True, play.Live.Diagnostic);
            AssertSameState(old, Kept(FineStorePaths.OtherRules(path, 1)));
        }

        // Only an older format is put aside unread. A newer one is not known, so it stays as it is.
        [Test, Timeout(600000)]
        public void H1FineOnlyALowerFormatNumberCountsAsOlder()
        {
            var bench = Protected(out _);
            string directory = Path.GetDirectoryName(bench.Path);
            var whole = DirectoryState(directory);
            var setup = PreviewSetup(bench, new LiveClock(1));
            foreach (int records in new[] { FineRecordKind.Version - 1, FineRecordKind.Version, FineRecordKind.Version + 1, 0 })
            {
                RestoreDirectory(directory, whole);
                WriteAsAnotherVersion(bench.Path, records);
                bool known = records > 0 && records <= FineRecordKind.Version;
                Assert.That(Trouble(setup).KeepsSave, Is.EqualTo(known), "format " + records);
            }
        }
    }
}
#endif
