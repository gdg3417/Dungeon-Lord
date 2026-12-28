#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DungeonBuilder.M0.EditorTools.DungeonSpatial.Tests
{
    // The one drawing rule for monsters, traps, loot and adventurers (Monsterology, step 1), with the real pictures.
    public sealed class DungeonFigureDrawingTests
    {
        private const string Monster = CanonicalSpatialSaveContracts.MonsterCategoryId, Trap = CanonicalSpatialSaveContracts.TrapCategoryId;
        private GameObject owner;
        private DungeonFloorWorldView world;
        private DungeonPresentationPolicy policy;
        private DungeonVisualCatalog art;

        [SetUp]
        public void SetUp()
        {
            policy = AssetDatabase.LoadAssetAtPath<DungeonPresentationPolicy>("Assets/_Project/UI/ProductionDungeon/Presentation.asset");
            art = policy.Visuals;
            owner = new GameObject("figures");
            world = owner.AddComponent<DungeonFloorWorldView>();
            world.Initialize(policy);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(owner);

        private SpriteRenderer View()
        {
            var child = new GameObject("view", typeof(SpriteRenderer));
            child.transform.SetParent(owner.transform, false);
            return child.GetComponent<SpriteRenderer>();
        }
        private static FineCell[] Cells(int width, int depth, int x = 10, int y = 10) => (from a in Enumerable.Range(x, width)
            from b in Enumerable.Range(y, depth) select new FineCell(a, b)).ToArray();
        private static FineMotion.ActorDefinition Body(string id, int width, int depth, bool adventurer = false) => new FineMotion.ActorDefinition(id,
            new FineCell(10, 10), new FineMask(Cells(width, depth, 0, 0)), 5);
        private static readonly TileCoordinate[] Site = { new TileCoordinate(2, 2) };
        private DungeonFloorWorldView.Figure Of(SpriteRenderer view) => world.Figures.Single(item => item.View == view);

        // Height in feet from the data, the proportions of the picture, the feet on the ground, whatever the body is.
        [Test]
        public void AMonsterLooksTheSameAtRestAndDuringAVisitWithTrueProportions([Values(MvpDungeonPlacementIds.GoblinOptionId,
            MvpDungeonPlacementIds.SkeletonOptionId, MvpDungeonPlacementIds.ZombieOptionId)] string option, [Values("2x2", "1x2", "3x3", "5x5")] string size)
        {
            int width = size[0] - '0', depth = size[2] - '0';
            world.PresentScale(100, 1, 0, null);
            SpriteRenderer rest = View(), visit = View();
            world.ShowItem(rest, "a", Monster, option, Cells(width, depth), Site);
            world.ShowActor(visit, option, false, Body("b", width, depth), false);
            Assert.That(visit.sprite, Is.SameAs(rest.sprite)); Assert.That(visit.sprite, Is.SameAs(art.Find(Monster, option).Sprite));
            Assert.That(visit.transform.localScale, Is.EqualTo(rest.transform.localScale));
            Assert.That((Vector2)visit.transform.localPosition, Is.EqualTo((Vector2)rest.transform.localPosition));
            Assert.That(rest.transform.localScale.x, Is.EqualTo(rest.transform.localScale.y), "Never stretched.");
            var visual = art.Find(Monster, option);
            float border = visual.Padding / rest.sprite.pixelsPerUnit, scale = rest.transform.localScale.y;
            Assert.That((rest.sprite.bounds.size.y - 2 * border) * scale * 5, Is.EqualTo(visual.HeightFeet).Within(.01f), "Feet, from the data.");
            float feet = rest.transform.localPosition.y - (rest.sprite.bounds.size.y / 2 - border) * scale;
            Assert.That(feet, Is.InRange(2f, 2f + depth / 5f), "It stands on its own ground.");
        }

        // Smaller than its limit a picture becomes a marker of fixed size, and it returns a little later than it went.
        [Test]
        public void SmallPicturesBecomeMarkersOfFixedSizeWithoutFlicker([Values(1f, 1.5f)] float text)
        {
            var views = new[] { (Monster, MvpDungeonPlacementIds.GoblinOptionId), (Trap, MvpDungeonPlacementIds.SpikeTrapOptionId),
                (CanonicalSpatialSaveContracts.LootNodeCategoryId, MvpDungeonPlacementIds.BasicLootNodeOptionId) }.Select(kind =>
            {
                var view = View();
                world.ShowItem(view, kind.Item2, kind.Item1, kind.Item2, Cells(2, 2), Site);
                return view;
            }).ToArray();
            float Pixels(SpriteRenderer view, float unit) => Mathf.Max(view.sprite.bounds.size.x, view.sprite.bounds.size.y) * view.transform.localScale.x * unit;
            world.PresentScale(200, text, 0, null);
            Assert.That(views.Select(view => Of(view).Marker), Is.All.False);
            foreach (float far in new[] { 12f, 6f })
            {
                world.PresentScale(far, text, 0, null);
                Assert.That(views.Select(view => Of(view).Marker), Is.All.True);
                Assert.That(views.Select(view => view.sprite), Is.EqualTo(new[] { art.MonsterMarker, art.TrapMarker, art.LootMarker }));
                foreach (var view in views) Assert.That(Pixels(view, far), Is.EqualTo(policy.MarkerPixels * text).Within(.01f));
                Assert.That(views.Select(view => view.color).Distinct().Count(), Is.EqualTo(3));
            }
            // A picture is never drawn larger than its size in the dungeon.
            var goblin = views[0];
            float limit = policy.PictureMinimumPixels * text / (4.2f / 5);
            world.PresentScale(limit * 1.02f, text, 0, null);
            Assert.That(Of(goblin).Marker, Is.True, "Still a marker just above the limit.");
            world.PresentScale(limit * policy.PictureReturnFactor * 1.02f, text, 0, null);
            Assert.That(Of(goblin).Marker, Is.False);
            world.PresentScale(limit * 1.02f, text, 0, null);
            Assert.That(Of(goblin).Marker, Is.False, "Still a picture just above the limit.");
            world.PresentScale(limit * .98f, text, 0, null);
            Assert.That(Of(goblin).Marker, Is.True);
        }

        // Ready, triggered for a moment, then clearly used until it is repaired. Also as a marker.
        [Test]
        public void AUsedTrapNeverLooksReady([Values(MvpDungeonPlacementIds.SpikeTrapOptionId, "placement.option.trap.snare", "placement.option.trap.chilling_sigil")] string option)
        {
            var visual = art.Find(Trap, option);
            var ready = TrapApparatusState.InitializeUnproven(new[] { "trap" });
            var used = (TrapApparatusState)typeof(TrapApparatusState).GetConstructors(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Single().Invoke(new object[] { new[] { new TrapApparatusState.Record("trap", false, null) } });
            var view = View();
            world.PresentScale(100, 1, 0, ready);
            world.ShowItem(view, "trap", Trap, option, Cells(2, 2), Site);
            Assert.That(view.sprite, Is.SameAs(visual.Sprite)); Assert.That(view.color, Is.EqualTo(Color.white));
            Assert.That(view.sharedMaterial.shader, Is.SameAs(art.Outline), "A resting trap has an outline.");
            world.Show(new FineDetachedForeground.Sight { Number = 1, Trap = "trap", Target = Body("x", 2, 2) }, 0);
            world.PresentScale(100, 1, .1f, used);
            Assert.That(view.sprite, Is.SameAs(visual.Triggered)); Assert.That(view.color, Is.EqualTo(Color.white));
            world.PresentScale(100, 1, policy.LiveTrapSeconds + .1f, used);
            Assert.That(Of(view).State, Is.EqualTo(DungeonFloorWorldView.FigureState.Used));
            Assert.That(view.sprite, Is.SameAs(visual.Sprite)); Assert.That(view.color, Is.EqualTo(policy.UsedTrapColor), "Dark, without its glow.");
            Assert.That(view.sharedMaterial.shader, Is.Not.SameAs(art.Outline));
            Assert.That(Of(view).Badge.sprite, Is.SameAs(art.UsedMark)); Assert.That(Of(view).Badge.gameObject.activeSelf, Is.True);
            world.PresentScale(6, 1, 9, used);
            Assert.That(view.sprite, Is.SameAs(art.UsedTrapMarker));
            world.PresentScale(100, 1, 9, ready);
            Assert.That(view.sprite, Is.SameAs(visual.Sprite)); Assert.That(view.color, Is.EqualTo(Color.white)); Assert.That(Of(view).Badge.gameObject.activeSelf, Is.False);
        }

        [Test]
        public void ClassesDefeatedMonstersAndUnknownContentsAreToldApart()
        {
            world.PresentScale(100, 1, 0, null);
            var classes = art.Classes.Select(item => { var view = View(); world.ShowActor(view, item.ClassId, true, Body(item.ClassId, 2, 2), false); return view.sprite; }).ToArray();
            Assert.That(classes.Length, Is.EqualTo(5)); Assert.That(classes.Distinct().Count(), Is.EqualTo(5));
            var stranger = View();
            world.ShowActor(stranger, "adventurer.class.unknown", true, Body("s", 2, 2), false);
            Assert.That(stranger.sprite, Is.SameAs(art.ClassFallback));
            var defeated = View();
            world.ShowActor(defeated, MvpDungeonPlacementIds.GoblinOptionId, false, Body("d", 2, 2), true);
            Assert.That(defeated.color, Is.EqualTo(policy.DefeatedPictureColor)); Assert.That(Of(defeated).Badge.sprite, Is.SameAs(art.DefeatedMark));
            foreach (var (category, fallback) in new[] { (Monster, art.MonsterFallback), (Trap, art.TrapFallback), (CanonicalSpatialSaveContracts.LootNodeCategoryId, art.LootFallback) })
            {
                var view = View();
                world.ShowItem(view, "u", category, "test.unknown", Cells(3, 3), Site);
                Assert.That(view.sprite, Is.SameAs(fallback)); Assert.That(view.transform.localScale.x, Is.GreaterThan(0));
            }
        }

        // A line and a red number for a blow, a shield when it did nothing. All gone after a moment.
        [Test]
        public void BlowsAreShownForAMoment()
        {
            FineDetachedForeground.Sight Blow(int damage) => new FineDetachedForeground.Sight { Number = 1, Source = Body("one", 2, 2), Target = Body("two", 2, 2), Damage = damage };
            GameObject Shown(string name) => owner.GetComponentsInChildren<Transform>().Select(item => item.gameObject).FirstOrDefault(item => item.name == name);
            world.PresentScale(100, 1, 1, null);
            world.Show(Blow(7), 0);
            world.PresentScale(100, 1, 1.1f, null);
            Assert.That(Shown("LiveAttack"), Is.Not.Null); Assert.That(Shown("LiveDamage").GetComponent<TextMesh>().text, Is.EqualTo("7")); Assert.That(Shown("LiveBlocked"), Is.Null);
            world.PresentScale(100, 1, 9, null);
            Assert.That(world.ActiveLiveEffects, Is.Zero); Assert.That(Shown("LiveAttack"), Is.Null); Assert.That(Shown("LiveDamage"), Is.Null);
            world.Show(Blow(0), 0);
            world.PresentScale(100, 1, 9.1f, null);
            Assert.That(Shown("LiveBlocked").GetComponent<SpriteRenderer>().sprite, Is.SameAs(art.BlockedMark)); Assert.That(Shown("LiveDamage"), Is.Null);
        }
    }
}
#endif
