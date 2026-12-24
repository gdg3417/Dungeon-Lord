#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using NUnit.Framework;

namespace DungeonBuilder.M0.Tests.EditMode
{
    // The save format of step 8 (Renovation-And-Occupied-Building-Design-2026-12-23.md, sections 5.3 to 5.5 and 6).
    public partial class H1F4RecoveryIntegrationTests
    {
        static object Confirmed(FineDetachedForeground core) => typeof(FineDetachedForeground).GetField("confirmed", TimedAny).GetValue(core);

        static bool HasMap(object party) => (bool)party.GetType().GetProperty("HasMap", TimedAny).GetValue(party);

        static IEnumerable<(string Actor, object Observation)> PrivateNotes(object party)
        {
            foreach (DictionaryEntry pair in PartyField<IDictionary>(party, "Observations")) yield return ((string)pair.Key, pair.Value);
        }

        static IEnumerable<object> LiveParties(FineDetachedForeground core) =>
            OccupiedRootBench.ConfirmedExpeditions(core).Values.Cast<object>().Where(party => !TimeInitialized(party, "RetiredAt")).ToArray();

        // Nothing is stored twice while parties play: no private fact is also a shared one, and a party on its way back has no
        // map any more. The bench saves and opens every second, and its twin never does.
        [Test, Timeout(840000)]
        public void H1FineAPartyKeepsNoFactTwiceAndNoMapOnItsWayBack()
        {
            var bench = OccupiedRootBench.Build();
            var twin = bench.Twin();
            int privateNotes = 0, shared = 0, back = 0;
            for (int second = 0; second < 100; second++)
            {
                Assert.That(twin.Admit(), Is.EqualTo(bench.Admit()));
                bench.Observe(); twin.Observe();
                foreach (var party in LiveParties(bench.Dungeon.Core))
                {
                    if (PartyField<object>(party, "Withdrawal") != null) { back++; Assert.That(HasMap(party), Is.False); continue; }
                    var known = PartyField<HashSet<FineCell>>(party, "Known");
                    var corpses = PartyField<HashSet<FineCell>>(party, "KnownCorpses");
                    var openings = PartyField<HashSet<(FineCell, FineCell)>>(party, "KnownOpenings");
                    if (known.Count > 0) shared++;
                    foreach (var (actor, note) in PrivateNotes(party))
                    {
                        privateNotes++;
                        Assert.That(PartyField<HashSet<FineCell>>(note, "Cells").Overlaps(known), Is.False, actor);
                        Assert.That(PartyField<HashSet<FineCell>>(note, "Corpses").Overlaps(corpses), Is.False, actor);
                        Assert.That(PartyField<HashSet<(FineCell, FineCell)>>(note, "Openings").Overlaps(openings), Is.False, actor);
                    }
                }
            }
            TestContext.WriteLine($"SHARED {shared} PRIVATE {privateNotes} BACK {back} {bench.Store()}");
            Assert.That(shared, Is.GreaterThan(0));
            bench.AssertSameExecution(twin);
        }

        // A save that breaks one of the new rules does not open. Each fault is put into a running dungeon, and the save that is
        // made from it is read back before it would be written.
        [Test, Timeout(840000)]
        public void H1FineASaveWithAForbiddenFormIsRefused()
        {
            var bench = OccupiedRootBench.Build();
            Spend(bench, 900);
            Change(bench, BuyItems(bench, bench.First, Purchase(FirstRoom(bench), MonsterCategory, Skeleton, 12, 17))); // Now both floors have one.
            bench.Saves = false;
            Assert.That(bench.Admit(), Is.True);
            object Party(FineDetachedForeground core) => LiveParties(core).Single();
            bool Ready(object party) => PartyField<HashSet<FineCell>>(party, "Known").Count > 0 && PartyField<HashSet<(FineCell, FineCell)>>(party, "KnownOpenings").Count > 0 &&
                PartyField<IDictionary>(party, "KnownDefenders").Count > 0;
            for (int step = 0; !Ready(Party(bench.Dungeon.Core)); step++)
            {
                Assert.That(step, Is.LessThan(120), "The party sees a door and a monster.");
                bench.Observe();
            }
            var head = ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(bench.Path, bench.Files);
            string Reason(Action<FineDetachedForeground, object> fault)
            {
                var copy = bench.Dungeon.Copy();
                fault(copy.Core, Party(copy.Core));
                try { BuildTimed(bench, copy, head); return null; }
                catch (Exception error) when (!(error is AssertionException)) { return error.Message; }
            }
            object Note(object party, string actor) => party.GetType().GetMethod("ObserveAs", TimedAny).Invoke(party, new object[] { actor });
            string Member(object party) => PartyField<HashSet<(string Actor, FineCell Anchor)>>(party, "Explored").Select(item => item.Actor).OrderBy(id => id, StringComparer.Ordinal).First();
            SortedDictionary<string, (FineCell Place, FineOuterTime At)> Away(FineDetachedForeground core) =>
                (SortedDictionary<string, (FineCell, FineOuterTime)>)Confirmed(core).GetType().GetField("Away", TimedAny).GetValue(Confirmed(core));
            // A living monster of the floor on which nobody is, or of the one with the party.
            string Monster(FineDetachedForeground core, bool empty = true) => bench.Dungeon.Placements.First(item => !item.InCustody &&
                core.ObserveOccupiedFloors().ContainsKey(item.FloorInstanceId) != empty &&
                core.NativeContinuity.Records.Any(record => record.AssignmentId == item.AssignmentId && record.Health > 0)).AssignmentId;

            Assert.That(Reason((core, party) => { }), Is.Null, "The dungeon as it is can be saved.");
            Assert.That(Reason((core, party) => Away(core).Add(Monster(core), (new FineCell(3, 4), new FineOuterTime(1, 0)))), Is.Null, "A living monster away from its post.");
            Assert.That(Reason((core, party) => Note(party, Member(party))), Is.Null, "A member with nothing private is left out.");
            foreach (var (what, fault) in new (string, Action<FineDetachedForeground, object>)[] {
                ("a private cell that the party knows", (core, party) => PartyField<HashSet<FineCell>>(Note(party, Member(party)), "Cells").Add(PartyField<HashSet<FineCell>>(party, "Known").First())),
                ("a private opening that the party knows", (core, party) => PartyField<HashSet<(FineCell, FineCell)>>(Note(party, Member(party)), "Openings").Add(PartyField<HashSet<(FineCell, FineCell)>>(party, "KnownOpenings").First())),
                ("a private corpse that the party knows", (core, party) => { var cell = PartyField<HashSet<FineCell>>(party, "Known").First();
                    PartyField<HashSet<FineCell>>(party, "KnownCorpses").Add(cell); PartyField<HashSet<FineCell>>(Note(party, Member(party)), "Corpses").Add(cell); }),
                ("a private sighting that is not newer", (core, party) => { foreach (DictionaryEntry pair in PartyField<IDictionary>(party, "KnownDefenders")) PartyField<IDictionary>(Note(party, Member(party)), "Defenders").Add(pair.Key, pair.Value); }),
                ("notes of somebody else", (core, party) => PartyField<HashSet<FineCell>>(Note(party, "nobody"), "Cells").Add(new FineCell(0, 0))),
                ("places of somebody else", (core, party) => { var places = PartyField<HashSet<(string Actor, FineCell Anchor)>>(party, "Explored"); places.Add(("nobody", places.First().Anchor)); }),
                ("a seen place outside the floor", (core, party) => PartyField<HashSet<FineCell>>(party, "Known").Add(new FineCell(-1, 0))),
                ("addresses in another order", (core, party) => Array.Reverse(PartyField<Array>(party, "AdmissionPlacements"))),
                ("an address twice", (core, party) => { var all = PartyField<Array>(party, "AdmissionPlacements"); all.SetValue(all.GetValue(0), 1); }),
                ("a monster away while adventurers are on its floor", (core, party) => Away(core).Add(Monster(core, empty: false), (new FineCell(3, 4), new FineOuterTime(1, 0)))),
                ("an unknown monster away from its post", (core, party) => Away(core).Add("nobody", (new FineCell(3, 4), new FineOuterTime(1, 0)))),
                ("a monster away since a later time", (core, party) => Away(core).Add(Monster(core), (new FineCell(3, 4), new FineOuterTime(long.MaxValue / 4, 0)))),
                ("a monster at a place that no room has", (core, party) => Away(core).Add(Monster(core), (new FineCell(-1, 4), new FineOuterTime(1, 0)))) })
            {
                string reason = Reason(fault);
                TestContext.WriteLine($"{what}: {reason}");
                Assert.That(reason, Is.Not.Null, what);
            }

            // A party on its way back with a map.
            var retreating = OccupiedRootBench.Build(single: true);
            PlaceUnchecked(retreating, ClosedExit(FirstRoom(retreating)));
            retreating.Save();
            retreating.Saves = false;
            Assert.That(retreating.Admit(), Is.True);
            for (int step = 0; PartyField<object>(LiveParties(retreating.Dungeon.Core).Single(), "Withdrawal") == null; step++)
            {
                Assert.That(step, Is.LessThan(300), "The party turns back.");
                retreating.Observe();
            }
            head = ExactCompleteSaveAtomicPersistence.ReadCurrentFineReceipt(retreating.Path, retreating.Files);
            BuildTimed(retreating, retreating.Dungeon.Copy(), head);
            var wrong = retreating.Dungeon.Copy();
            var way = LiveParties(wrong.Core).Single();
            Assert.That(HasMap(way), Is.False);
            var body = ((IEnumerable)PartyField<object>(way, "Motion").GetType().GetMethod("InspectCommitted", TimedAny).Invoke(PartyField<object>(way, "Motion"), null)).Cast<object>().First();
            PartyField<HashSet<FineCell>>(way, "Known").Add((FineCell)(body.GetType().GetField("Anchor", TimedAny)?.GetValue(body) ?? body.GetType().GetProperty("Anchor", TimedAny).GetValue(body)));
            Assert.Catch<Exception>(() => BuildTimed(retreating, wrong, head));
        }

        // "Nobody is here any more" says something about one place. A newer look at an empty place must not hide a monster that
        // was seen somewhere else, and seeing it somewhere else ends the report of the empty place.
        [Test]
        public void AnEmptyPlaceDoesNotHideAMonsterSeenAtAnotherPlace()
        {
            var type = typeof(FineDetachedForeground).GetNestedType("DefenderObservation", BindingFlags.NonPublic);
            var reports = typeof(FineDetachedForeground).GetNestedType("DefenderReport", BindingFlags.NonPublic) ?? type.GetNestedType("DefenderReport", BindingFlags.NonPublic);
            object See(int x, int second, string report) => Activator.CreateInstance(type, TimedAny, null, new object[] {
                new FineMotion.ActorDefinition("monster", new FineCell(x, 0), new FineMask(new[] { new FineCell(0, 0) }), 5, 3, visit: "visit", adventurer: false, station: "room", orientation: 0),
                new FineOuterTime(second, 0), "kind", Enum.Parse(reports, report) }, null);
            bool Wins(object observation, object prior) => (bool)type.GetMethod("Supersedes", TimedAny | BindingFlags.Static).Invoke(null, new[] { observation, prior });
            Assert.That(Wins(See(1, 9, "Vacated"), See(5, 3, "Present")), Is.False, "A later look at another place.");
            Assert.That(Wins(See(5, 3, "Present"), See(1, 9, "Vacated")), Is.True);
            Assert.That(Wins(See(5, 9, "Vacated"), See(5, 3, "Present")), Is.True, "The same place is empty now.");
            Assert.That(Wins(See(5, 3, "Present"), See(5, 9, "Vacated")), Is.False);
            Assert.That(Wins(See(1, 9, "Present"), See(5, 3, "Present")), Is.True, "The newer sighting counts.");
            Assert.That(Wins(See(1, 3, "Defeated"), See(5, 9, "Present")), Is.EqualTo(Wins(See(5, 3, "Defeated"), See(5, 9, "Present"))), "A death does not depend on the place.");
        }
    }
}
#endif
