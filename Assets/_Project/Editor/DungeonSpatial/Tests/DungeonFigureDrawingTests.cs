#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;
using DungeonBuilder.M0.Gameplay.RunSimulation;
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
            Assert.That((rest.sprite.bounds.size.y - 2 * border) * scale * 5, Is.EqualTo(visual.HeightFeet * art.FigureScale).Within(.01f), "Feet and the common factor, from the data.");
            Assert.That(rest.transform.localPosition.y, Is.EqualTo(2 + depth / 10f).Within(.001f), "It covers its body, and its feet stand in front of the middle.");
        }

        // One factor for all. A goblin stays smaller than a skeleton, nobody is much wider than a body of two feet, and trying
        // another factor in a preview changes the drawing only.
        [Test]
        public void OneFactorSetsTheSizeOfAllFiguresAndKeepsTheRelationBetweenThem()
        {
            Assert.That(art.FigureScale, Is.EqualTo(.5f));
            world.PresentScale(100, 1, 0, null);
            SpriteRenderer goblin = View(), skeleton = View(), mage = View(), trap = View();
            world.ShowItem(goblin, "a", Monster, MvpDungeonPlacementIds.GoblinOptionId, Cells(2, 2), Site);
            world.ShowItem(skeleton, "b", Monster, MvpDungeonPlacementIds.SkeletonOptionId, Cells(2, 2), Site);
            world.ShowItem(trap, "c", Trap, MvpDungeonPlacementIds.SpikeTrapOptionId, Cells(2, 2), Site);
            world.ShowActor(mage, "adventurer.class.mage", true, Body("run/member/1", 2, 2, true), false);
            var figures = new[] { goblin, skeleton, mage };
            float[] Heights() => figures.Select(view => Of(view).Height).ToArray();
            var half = Heights(); float still = Of(trap).Width;
            Assert.That(half[0], Is.LessThan(half[1])); Assert.That(half[1], Is.LessThan(half[2]));
            foreach (var view in figures) Assert.That(Of(view).Width * 5, Is.InRange(1.2f, 2.2f), "About as wide as its body.");
            foreach (float factor in new[] { .4f, .6f, .7f, 1 })
            {
                world.TryFigureScale(factor);
                for (int i = 0; i < 3; i++) Assert.That(Heights()[i], Is.EqualTo(half[i] * factor / .5f).Within(.001f));
                Assert.That(Of(trap).Width, Is.EqualTo(still), "A trap fills its own space.");
                foreach (var view in figures) Assert.That(view.transform.localPosition.y, Is.EqualTo(2.2f).Within(.001f));
            }
        }

        // Unity draws many pictures in one go, and each must still show its own: after zooming out and in again, for every kind,
        // class and state. This looks at the drawn pixels, because the settings of a picture were right when the screen was wrong.
        [Test]
        public void EverySymbolAndPictureIsItsOwnAfterZoomingInBothDirections()
        {
            var used = (TrapApparatusState)typeof(TrapApparatusState).GetConstructors(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .Single().Invoke(new object[] { new[] { new TrapApparatusState.Record("used", false, null) } });
            world.PresentScale(100, 1, 0, used);
            int column = 0;
            FineCell[] Next() => Cells(3, 3, 10 + 10 * column++, 10);
            foreach (var item in art.Contents.Concat(new[] { art.Contents[0], art.Contents[4] }))
            {
                var cells = Next();
                world.ShowItem(View(), "item" + column, item.CategoryId, item.OptionId, cells, new[] { new TileCoordinate(cells[0].X / 5, 2) });
            }
            var gone = Next();
            world.ShowItem(View(), "used", Trap, MvpDungeonPlacementIds.SpikeTrapOptionId, gone, new[] { new TileCoordinate(gone[0].X / 5, 2) });
            foreach (var item in art.Classes)
                foreach (string identity in new[] { "run-1/member/0", "run-2/member/1" })
                    world.ShowActor(View(), item.ClassId, true, new FineMotion.ActorDefinition(identity, Next()[0], new FineMask(Cells(2, 2, 0, 0)), 5), false);
            var cameraObject = new GameObject("camera", typeof(Camera)); cameraObject.transform.SetParent(owner.transform, false);
            var camera = cameraObject.GetComponent<Camera>();
            camera.orthographic = true; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.2f, .22f, .25f);
            camera.transform.position = new Vector3(0, 0, -10);
            using (var check = new DungeonPictureCheck(world, policy, camera, new Rect(1, 1, 2 * column + 2, 3)))
            {
                foreach (bool far in new[] { true, false, true, false, true })
                {
                    world.PresentScale(far ? 20 : 100, 1, 0, used);
                    var result = check.Compare(far);
                    Assert.That(result.Wrong, Is.Empty, string.Join("; ", result.Wrong));
                    Assert.That(result.Compared, Is.EqualTo(column), "Everything was looked at.");
                }
                // The check itself: it notices a single wrong symbol.
                var trap = world.Figures.First(figure => figure.Category == Trap);
                trap.View.sprite = art.LootMarker;
                Assert.That(check.Compare(true).Wrong.Count, Is.EqualTo(2), "The setting and the pixels.");
            }
        }

        // Far away, symbols of fixed size stand for all pictures at once. They go a little later than they came.
        [Test]
        public void AllPicturesBecomeSymbolsAtTheSameZoomWithoutFlicker([Values(1f, 1.5f)] float text)
        {
            var views = new[] { (Monster, MvpDungeonPlacementIds.GoblinOptionId), (Monster, MvpDungeonPlacementIds.SkeletonOptionId), (Trap, MvpDungeonPlacementIds.SpikeTrapOptionId),
                (CanonicalSpatialSaveContracts.LootNodeCategoryId, MvpDungeonPlacementIds.BasicLootNodeOptionId) }.Select(kind =>
            {
                var view = View();
                world.ShowItem(view, kind.Item2, kind.Item1, kind.Item2, Cells(2, 2), Site);
                return view;
            }).ToList();
            views.Add(View());
            world.ShowActor(views[4], "adventurer.class.mage", true, Body("run/member/1", 2, 2, true), false);
            float Pixels(SpriteRenderer view, float unit) => Mathf.Max(view.sprite.bounds.size.x, view.sprite.bounds.size.y) * view.transform.localScale.x * unit;
            void All(float unit, bool symbols, string why)
            {
                world.PresentScale(unit, text, 0, null);
                Assert.That(views.Select(view => Of(view).Marker), Is.All.EqualTo(symbols), why);
            }
            All(200, false, "Near.");
            foreach (float far in new[] { 12f, 6f })
            {
                All(far, true, "Far.");
                Assert.That(views.Select(view => view.sprite), Is.EqualTo(new[] { art.MonsterMarker, art.MonsterMarker, art.TrapMarker, art.LootMarker, art.FindClass("adventurer.class.mage").Sprite }));
                foreach (var view in views.Take(4)) Assert.That(Pixels(view, far), Is.EqualTo(policy.MarkerPixels * text).Within(.01f));
                Assert.That(views.Skip(1).Take(3).Select(view => view.color).Distinct().Count(), Is.EqualTo(3));
            }
            float limit = policy.PictureTilePixels * text;
            All(limit * 1.02f, true, "Still symbols just above the limit.");
            All(limit * policy.PictureReturnFactor * 1.02f, false, "Pictures again.");
            All(limit * 1.02f, false, "Still pictures just above the limit.");
            All(limit * .98f, true, "Symbols again.");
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

        private static readonly string[] Classes = { "warrior", "cleric", "rogue", "ranger", "mage" };

        // Adventurers follow the rule of the monsters: six feet from the data and the common factor, true proportions, feet on the ground, an outline.
        [Test]
        public void AnAdventurerIsDrawnLikeAMonsterAndKeepsItsLook([ValueSource(nameof(Classes))] string name)
        {
            string id = "adventurer.class." + name;
            var looks = art.FindClass(id).Looks;
            var used = new HashSet<Sprite>();
            world.PresentScale(100, 1, 0, null);
            var goblin = View();
            world.ShowActor(goblin, MvpDungeonPlacementIds.GoblinOptionId, false, Body("g", 2, 2), false);
            for (int i = 0; i < 20; i++)
            {
                string identity = CombatC0Kernel.MemberId(RunSimulationService.RunId(1 + i / 5), i % 5);
                var view = View();
                world.ShowActor(view, id, true, Body(identity, 2, 2, true), false);
                var look = looks.Single(item => item.Sprite == view.sprite);
                used.Add(view.sprite);
                Assert.That(view.transform.localScale.x, Is.EqualTo(view.transform.localScale.y), "Never stretched.");
                float border = look.Padding / view.sprite.pixelsPerUnit, scale = view.transform.localScale.y;
                Assert.That((view.sprite.bounds.size.y - 2 * border) * scale * 5, Is.EqualTo(6 * art.FigureScale).Within(.01f));
                Assert.That(view.transform.localPosition.y, Is.EqualTo(goblin.transform.localPosition.y).Within(.001f), "It covers its body like a monster.");
                Assert.That(view.sharedMaterial.shader, Is.SameAs(goblin.sharedMaterial.shader), "The same kind of outline");
                string Outline(SpriteRenderer of) => ColorUtility.ToHtmlStringRGBA(of.sharedMaterial.GetColor("_OutlineColor"));
                Assert.That(Outline(view), Is.EqualTo(ColorUtility.ToHtmlStringRGBA(policy.AdventurerOutlineColor)), "in the color of the adventurers.");
                Assert.That(Outline(goblin), Is.EqualTo(ColorUtility.ToHtmlStringRGBA(policy.MonsterOutlineColor)));
                // Another view, as after a restart, at another place and later: the same look.
                var again = View();
                world.ShowActor(again, id, true, new FineMotion.ActorDefinition(identity, new FineCell(30, 12), new FineMask(Cells(2, 2, 0, 0)), 1), false);
                Assert.That(again.sprite, Is.SameAs(view.sprite));
            }
            Assert.That(used.Count, Is.EqualTo(looks.Length), "Women and men.");
        }

        [Test]
        public void WomenAndMenAreAboutEquallyCommonInEveryPlaceOfAParty()
        {
            var warrior = art.FindClass("adventurer.class.warrior");
            for (int member = 0; member < 5; member++)
            {
                int first = Enumerable.Range(1, 400).Count(run => warrior.LookOf(CombatC0Kernel.MemberId(RunSimulationService.RunId(run), member)) == warrior.Looks[0]);
                Assert.That(first, Is.InRange(150, 250));
            }
        }

        // Too small, the symbol of the class replaces the picture, without flicker. Defeated, it looks like a defeated monster.
        [Test]
        public void ASmallAdventurerIsASymbolAndADefeatedOneIsGrayWithACross([Values(1f, 1.5f)] float text)
        {
            const string id = "adventurer.class.mage";
            SpriteRenderer mage = View(), dead = View(), goblin = View();
            float limit = policy.PictureTilePixels * text;
            world.PresentScale(limit * 1.02f, text, 0, null);
            world.ShowActor(mage, id, true, Body("run/member/1", 2, 2, true), false);
            world.ShowActor(dead, id, true, Body("run/member/1", 2, 2, true), true);
            world.ShowActor(goblin, MvpDungeonPlacementIds.GoblinOptionId, false, Body("g", 2, 2), true);
            Assert.That(Of(mage).Pictured, Is.True); Assert.That(mage.sprite, Is.Not.SameAs(art.FindClass(id).Sprite));
            Assert.That(dead.sprite, Is.SameAs(mage.sprite)); Assert.That(dead.color, Is.EqualTo(policy.DefeatedPictureColor));
            Assert.That(Of(dead).Badge.sprite, Is.SameAs(art.DefeatedMark)); Assert.That(Of(dead).Badge.color, Is.EqualTo(Of(goblin).Badge.color));
            world.PresentScale(limit * .98f, text, 0, null);
            Assert.That(Of(mage).Pictured, Is.False); Assert.That(Of(mage).Marker, Is.True); Assert.That(mage.sprite, Is.SameAs(art.FindClass(id).Sprite));
            Assert.That(Mathf.Max(mage.sprite.bounds.size.x, mage.sprite.bounds.size.y) * mage.transform.localScale.x * limit * .98f, Is.EqualTo(Mathf.Max(policy.ClassMinimumPixels * text, art.FindClass(id).HeightFeet / 5 * limit * .98f)).Within(.1f));
            Assert.That(Of(dead).Badge.gameObject.activeSelf, Is.True);
            world.PresentScale(limit * 1.02f, text, 0, null);
            Assert.That(Of(mage).Pictured, Is.False, "Still a symbol just above the limit.");
            world.PresentScale(limit * policy.PictureReturnFactor * 1.02f, text, 0, null);
            Assert.That(Of(mage).Pictured, Is.True);
        }

        [Test]
        public void AnAdventurerWithoutAPictureIsShownAsItsSymbol()
        {
            const string id = "adventurer.class.rogue";
            var other = Object.Instantiate(art); var rules = Object.Instantiate(policy);
            try
            {
                foreach (var look in other.FindClass(id).Looks) look.Sprite = null;
                rules.Visuals = other;
                world.Initialize(rules);
                world.PresentScale(100, 1, 0, null);
                var view = View();
                world.ShowActor(view, id, true, Body("run/member/1", 2, 2, true), false);
                Assert.That(view.sprite, Is.SameAs(other.FindClass(id).Sprite)); Assert.That(Of(view).Pictured, Is.False); Assert.That(Of(view).Marker, Is.False);
                other.FindClass(id).Looks = null;
                world.ShowActor(view, id, true, Body("run/member/1", 2, 2, true), false);
                Assert.That(view.sprite, Is.SameAs(other.FindClass(id).Sprite));
            }
            finally { Object.DestroyImmediate(rules); Object.DestroyImmediate(other); }
        }

        // An arrow over the figures from the attacker to the target, both marked, and a red number, or a shield when it did
        // nothing. All gone after a moment.
        [Test]
        public void BlowsAreShownForAMoment([Values(true, false)] bool adventurer, [Values(100f, 20f)] float pixels)
        {
            var attacker = new FineMotion.ActorDefinition("one", new FineCell(10, 10), new FineMask(Cells(2, 2, 0, 0)), 5, adventurer: adventurer);
            var target = new FineMotion.ActorDefinition("two", new FineCell(16, 14), new FineMask(Cells(2, 2, 0, 0)), 5, adventurer: !adventurer);
            FineDetachedForeground.Sight Blow(int damage) => new FineDetachedForeground.Sight { Number = 1, Source = attacker, Target = target, Damage = damage };
            GameObject Shown(string name) => owner.GetComponentsInChildren<Transform>().Select(item => item.gameObject).FirstOrDefault(item => item.name == name);
            SpriteRenderer one = View(), two = View();
            string Kind(bool visitor) => visitor ? "adventurer.class.mage" : MvpDungeonPlacementIds.SkeletonOptionId;
            world.PresentScale(pixels, 1, 1, null);
            world.ShowActor(one, Kind(adventurer), adventurer, attacker, false); world.ShowActor(two, Kind(!adventurer), !adventurer, target, false);
            float normal = one.transform.localScale.x;
            world.Show(Blow(7), 0);
            world.PresentScale(pixels, 1, 1.4f, null);
            Assert.That(Shown("LiveAttack"), Is.Not.Null); Assert.That(Shown("LiveDamage").GetComponent<TextMesh>().text, Is.EqualTo("7")); Assert.That(Shown("LiveBlocked"), Is.Null);
            var head = Shown("LiveAttackHead").transform; Vector2 from = new Vector2(2.2f, 2.2f), to = new Vector2(3.4f, 3);
            Assert.That(Vector2.Distance(head.localPosition, to), Is.LessThan(Vector2.Distance(head.localPosition, from)), "It points at the target");
            Assert.That(Vector2.Angle(head.localRotation * Vector3.right, to - from), Is.LessThan(1), "in the right direction");
            Assert.That(Vector2.Distance(Shown("LiveTarget").transform.localPosition, to), Is.LessThan(.01f), "and the target is marked.");
            Assert.That(Shown("LiveAttack").GetComponent<SpriteRenderer>().sortingOrder, Is.GreaterThan(10), "Above figures, health bars and levels.");
            var color = Shown("LiveAttack").GetComponent<SpriteRenderer>().color;
            Assert.That(color, Is.EqualTo(adventurer ? policy.AdventurerOutlineColor : policy.MonsterOutlineColor), "The color of the side that attacks.");
            Assert.That(Of(one).Acting, Is.True); Assert.That(Of(two).Acting, Is.False);
            if (pixels > 50) Assert.That(one.sharedMaterial.GetFloat("_OutlinePixels"), Is.EqualTo(policy.ActingOutlinePixels));
            else Assert.That(one.transform.localScale.x, Is.EqualTo(normal * policy.ActingSymbolFactor).Within(.001f));
            // The number stays over the head, also when the blow was the last one and the map is zoomed.
            world.ShowActor(two, Kind(!adventurer), !adventurer, new FineMotion.ActorDefinition("two", new FineCell(18, 14), new FineMask(Cells(2, 2, 0, 0)), 5, adventurer: !adventurer), true);
            foreach (float zoom in new[] { 120f - pixels, pixels })
            {
                world.PresentScale(zoom, 1, 1.4f, null);
                var number = (Vector2)Shown("LiveDamage").transform.localPosition;
                Assert.That(number.x, Is.EqualTo(Of(two).Middle.x).Within(.01f)); Assert.That((number.y - Of(two).Top) * zoom, Is.InRange(5, 45));
            }
            world.PresentScale(pixels, 1, 9, null);
            Assert.That(world.ActiveLiveEffects, Is.Zero); Assert.That(Of(one).Acting, Is.False);
            foreach (string name in new[] { "LiveAttack", "LiveAttackEdge", "LiveAttackHead", "LiveTarget", "LiveDamage" }) Assert.That(Shown(name), Is.Null, name);
            world.Show(Blow(0), 0);
            world.PresentScale(pixels, 1, 9.1f, null);
            Assert.That(Shown("LiveBlocked").GetComponent<SpriteRenderer>().sprite, Is.SameAs(art.BlockedMark)); Assert.That(Shown("LiveDamage"), Is.Null);
        }
    }
}
#endif
