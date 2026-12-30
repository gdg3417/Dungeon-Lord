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
        private DungeonFloorWorldView.Figure Of(SpriteRenderer view) => world.Figures.Single(item => item.View == view);

        // What is drawn of a picture without its empty border, in feet.
        private Vector2 Drawn(SpriteRenderer view, int padding) => ((Vector2)view.sprite.bounds.size - Vector2.one * (2 * padding / view.sprite.pixelsPerUnit)) * view.transform.localScale.x * 5;
        // The place of it on the map, in feet.
        private Rect Place(SpriteRenderer view, int padding)
        {
            var size = Drawn(view, padding);
            return new Rect((Vector2)view.transform.localPosition * 5 - size / 2, size);
        }
        private static void Inside(Rect picture, Rect space, string what)
        {
            const float exact = .001f;
            Assert.That(picture.width, Is.LessThanOrEqualTo(space.width + exact), what); Assert.That(picture.height, Is.LessThanOrEqualTo(space.height + exact), what);
            Assert.That(picture.xMin >= space.xMin - exact && picture.xMax <= space.xMax + exact && picture.yMin >= space.yMin - exact && picture.yMax <= space.yMax + exact, Is.True,
                what + ": " + picture + " in " + space);
        }
        private static readonly string[] Sizes = { "2x2", "1x2", "2x1", "3x2", "3x3", "5x5" };

        // The rule of the owner (2026-12-28): a picture is never larger than the space that the rules give its item, in width and in
        // height, with true proportions, at rest and during a visit. It touches the space on one side, times the size in the data.
        [Test]
        public void NoPictureIsLargerThanTheSpaceOfItsItem([ValueSource(nameof(Sizes))] string size)
        {
            int width = size[0] - '0', depth = size[2] - '0';
            var space = new Rect(10, 10, width, depth);
            var ready = TrapApparatusState.InitializeUnproven(new[] { "item" });
            float now = 0;
            foreach (var item in art.Contents)
            {
                var view = View();
                world.PresentScale(100, 1, now += 99, ready);
                world.ShowItem(view, "item", item.CategoryId, item.OptionId, Cells(width, depth));
                Check(view, item.Sprite, item.Size, item.Padding, item.OptionId);
                var resting = view.transform.localScale;
                if (item.CategoryId == Trap)
                {
                    world.Show(new FineDetachedForeground.Sight { Number = 1, Trap = "item", Target = Body("x", 2, 2) }, 0);
                    world.PresentScale(100, 1, now + .1f, ready);
                    Check(view, item.Triggered, item.Size, item.Padding, item.OptionId + " triggered");
                }
                if (item.CategoryId != Monster) continue;
                var visit = View();
                world.ShowActor(visit, item.OptionId, false, Body("b", width, depth), false);
                Check(visit, item.Sprite, item.Size, item.Padding, item.OptionId + " in a visit");
                Assert.That(visit.transform.localScale.x, Is.EqualTo(resting.x).Within(.0001f));
                Assert.That(Vector2.Distance(visit.transform.localPosition, view.transform.localPosition), Is.LessThan(.0001f), "The same at rest and in a visit.");
            }
            foreach (var known in art.Classes)
                for (int member = 0; member < 8; member++)
                {
                    var view = View();
                    world.ShowActor(view, known.ClassId, true, Body("run/member/" + member, width, depth, true), false);
                    var look = known.Looks.Single(item => item.Sprite == view.sprite);
                    Check(view, look.Sprite, look.Size, look.Padding, look.Sprite.name);
                }
            foreach (string category in new[] { Monster, Trap, CanonicalSpatialSaveContracts.LootNodeCategoryId })
            {
                var view = View();
                world.ShowItem(view, "unknown", category, "test.unknown", Cells(width, depth));
                Inside(Place(view, 0), space, "the replacement for " + category);
            }

            void Check(SpriteRenderer view, Sprite sprite, float relative, int padding, string what)
            {
                Assert.That(view.sprite, Is.SameAs(sprite), what);
                Assert.That(view.transform.localScale.x, Is.EqualTo(view.transform.localScale.y), what + " is never stretched.");
                var place = Place(view, padding);
                Inside(place, space, what);
                Assert.That(Mathf.Max(place.width / width, place.height / depth), Is.EqualTo(relative).Within(.001f), what + " is as large as the data says.");
                if (Of(view).Category == Monster) Assert.That(place.yMin, Is.EqualTo(10).Within(.001f), what + " stands on the lower edge of its space.");
            }
        }

        // The spaces of today: people and skeletons fill two by two feet, a goblin is smaller, the hoard is only two feet deep.
        // The sizes of a play test may be larger, and change the drawing only.
        [Test]
        public void PeopleFillTheirSpaceAGoblinIsSmallerAndAPreviewCanTryMore()
        {
            world.PresentScale(100, 1, 0, null);
            SpriteRenderer goblin = View(), skeleton = View(), zombie = View(), mage = View(), hoard = View();
            world.ShowItem(goblin, "a", Monster, MvpDungeonPlacementIds.GoblinOptionId, Cells(2, 2));
            world.ShowItem(skeleton, "b", Monster, MvpDungeonPlacementIds.SkeletonOptionId, Cells(2, 2));
            world.ShowItem(zombie, "c", Monster, MvpDungeonPlacementIds.ZombieOptionId, Cells(2, 2));
            world.ShowItem(hoard, "d", CanonicalSpatialSaveContracts.LootNodeCategoryId, "placement.option.loot_node.glittering_hoard", Cells(3, 2));
            world.ShowActor(mage, "adventurer.class.mage", true, Body("run/member/1", 2, 2, true), false);
            float Feet(SpriteRenderer view) => Of(view).Height * 5;
            foreach (var view in new[] { skeleton, zombie, mage, hoard }) Assert.That(Feet(view), Is.EqualTo(2).Within(.001f), view.sprite.name);
            Assert.That(Feet(goblin), Is.InRange(1.4f, 1.6f));
            var before = new[] { goblin, skeleton, zombie, mage, hoard }.ToDictionary(view => view, Feet);
            foreach (float factor in new[] { 1.1f, 1.2f, 1 })
            {
                world.TryFigureScale(factor);
                foreach (var (view, height) in before) Assert.That(Feet(view), Is.EqualTo(height * factor).Within(.001f));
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
            // Two rows, because one row of all pictures is wider than the largest texture.
            int column = 0;
            FineCell[] Next() => Cells(3, 3, 10 + 10 * (column / 2), 10 + 10 * (column++ % 2));
            foreach (var item in art.Contents.Concat(new[] { art.Contents[0], art.Contents[4] }))
            {
                var cells = Next();
                world.ShowItem(View(), "item" + column, item.CategoryId, item.OptionId, cells);
            }
            var gone = Next();
            world.ShowItem(View(), "used", Trap, MvpDungeonPlacementIds.SpikeTrapOptionId, gone);
            foreach (var item in art.Classes)
                foreach (string identity in new[] { "run-1/member/0", "run-2/member/1" })
                    world.ShowActor(View(), item.ClassId, true, new FineMotion.ActorDefinition(identity, Next()[0], new FineMask(Cells(2, 2, 0, 0)), 5), false);
            var cameraObject = new GameObject("camera", typeof(Camera)); cameraObject.transform.SetParent(owner.transform, false);
            var camera = cameraObject.GetComponent<Camera>();
            camera.orthographic = true; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.2f, .22f, .25f);
            camera.transform.position = new Vector3(0, 0, -10);
            using (var check = new DungeonPictureCheck(world, policy, camera, new Rect(1, 1, column + 3, 5)))
            {
                foreach (bool far in new[] { true, false, true, false, true })
                {
                    world.PresentScale(far ? 20 : 100, 1, 0, used, far ? 1 : 3);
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

        // Symbols of fixed size stand for all pictures at once, but only at or close to the view of the whole floor. The text setting
        // changes how large they are, not when they come, and a small floor that is large on the screen never shows them.
        [Test]
        public void SymbolsComeOnlyCloseToTheWholeFloorAndAllAtOnceWithoutFlicker([Values(1f, 1.3f)] float text, [Values(1f, 2.5f)] float screen)
        {
            var views = new[] { (Monster, MvpDungeonPlacementIds.GoblinOptionId), (Monster, MvpDungeonPlacementIds.SkeletonOptionId), (Trap, MvpDungeonPlacementIds.SpikeTrapOptionId),
                (CanonicalSpatialSaveContracts.LootNodeCategoryId, MvpDungeonPlacementIds.BasicLootNodeOptionId) }.Select(kind =>
            {
                var view = View();
                world.ShowItem(view, kind.Item2, kind.Item1, kind.Item2, Cells(2, 2));
                return view;
            }).ToList();
            views.Add(View());
            world.ShowActor(views[4], "adventurer.class.mage", true, Body("run/member/1", 2, 2, true), false);
            float Pixels(SpriteRenderer view, float unit) => Mathf.Max(view.sprite.bounds.size.x, view.sprite.bounds.size.y) * view.transform.localScale.x * unit;
            void All(float whole, float zoom, bool symbols, string why)
            {
                world.PresentScale(whole * zoom, text * screen, 0, null, zoom, screen);
                Assert.That(views.Select(view => Of(view).Marker), Is.All.EqualTo(symbols), why);
            }
            float back = policy.SymbolZoom * policy.PictureReturnFactor;
            Assert.That(back, Is.LessThan(policy.WheelZoomRatio(1, false)), "One step of the mouse wheel from the whole floor shows pictures.");
            // However small a tile is: a large floor has pictures as soon as the player zooms in a little.
            foreach (float whole in new[] { 6f, 12f, 30f })
            {
                All(whole, 2, false, "Closer.");
                All(whole, policy.SymbolZoom * 1.01f, false, "Still pictures just above the limit.");
                All(whole, 1, true, "The whole floor.");
                Assert.That(views.Select(view => view.sprite), Is.EqualTo(new[] { art.MonsterMarker, art.MonsterMarker, art.TrapMarker, art.LootMarker, art.FindClass("adventurer.class.mage").Sprite }));
                foreach (var view in views.Take(4)) Assert.That(Pixels(view, whole), Is.EqualTo(policy.MarkerPixels * text * screen).Within(.01f));
                Assert.That(views.Skip(1).Take(3).Select(view => view.color).Distinct().Count(), Is.EqualTo(3));
                All(whole, back * .99f, true, "Still symbols just below the way back.");
                All(whole, back * 1.01f, false, "Pictures again.");
            }
            float small = policy.PictureTilePixels * screen;
            All(small * 1.01f, 1, false, "A small floor is large enough.");
            All(small * .99f, 1, true, "A little smaller it is not.");
            All(small * 1.01f, 1, true, "No flicker there either.");
            All(small * policy.PictureReturnFactor * 1.01f, 1, false, "And back.");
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
            world.ShowItem(view, "trap", Trap, option, Cells(2, 2));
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
            world.PresentScale(6, 1, 9, used, 1);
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
                world.ShowItem(view, "u", category, "test.unknown", Cells(3, 3));
                Assert.That(view.sprite, Is.SameAs(fallback)); Assert.That(view.transform.localScale.x, Is.GreaterThan(0));
            }
        }

        // The line around a small figure is thinner, so that the figure can still be seen. A trap that is hard to see keeps it.
        [Test]
        public void TheOutlineIsThinnerAroundASmallFigureButNotAroundATrap()
        {
            SpriteRenderer goblin = View(), snare = View();
            world.PresentScale(150, 1, 0, null);
            world.ShowItem(goblin, "a", Monster, MvpDungeonPlacementIds.GoblinOptionId, Cells(2, 2));
            world.ShowItem(snare, "b", Trap, "placement.option.trap.snare", Cells(2, 2));
            float Line(SpriteRenderer view) => view.sharedMaterial.GetFloat("_OutlinePixels");
            Assert.That((Line(goblin), Line(snare)), Is.EqualTo((policy.OutlinePixels, policy.OutlinePixels)));
            world.PresentScale(40, 1, 0, null);
            Assert.That(Line(goblin), Is.InRange(.3f, .8f * policy.OutlinePixels)); Assert.That(Line(snare), Is.EqualTo(policy.OutlinePixels));
        }

        private static readonly string[] Classes = { "warrior", "cleric", "rogue", "ranger", "mage" };

        // Adventurers follow the rule of the monsters: inside their space, true proportions, feet on the ground, an outline.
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
                Assert.That(Drawn(view, look.Padding).y, Is.EqualTo(2).Within(.001f), "It fills its two feet.");
                Assert.That(Place(view, look.Padding).yMin, Is.EqualTo(10).Within(.001f), "It stands where a monster stands.");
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
            const float whole = 20;
            float limit = policy.SymbolZoom;
            void Zoom(float zoom) => world.PresentScale(whole * zoom, text, 0, null, zoom);
            Zoom(limit * 1.02f);
            world.ShowActor(mage, id, true, Body("run/member/1", 2, 2, true), false);
            world.ShowActor(dead, id, true, Body("run/member/1", 2, 2, true), true);
            world.ShowActor(goblin, MvpDungeonPlacementIds.GoblinOptionId, false, Body("g", 2, 2), true);
            Assert.That(Of(mage).Pictured, Is.True); Assert.That(mage.sprite, Is.Not.SameAs(art.FindClass(id).Sprite));
            Assert.That(dead.sprite, Is.SameAs(mage.sprite)); Assert.That(dead.color, Is.EqualTo(policy.DefeatedPictureColor));
            Assert.That(Of(dead).Badge.sprite, Is.SameAs(art.DefeatedMark)); Assert.That(Of(dead).Badge.color, Is.EqualTo(Of(goblin).Badge.color));
            Zoom(limit * .98f);
            Assert.That(Of(mage).Pictured, Is.False); Assert.That(Of(mage).Marker, Is.True); Assert.That(mage.sprite, Is.SameAs(art.FindClass(id).Sprite));
            Assert.That(Mathf.Max(mage.sprite.bounds.size.x, mage.sprite.bounds.size.y) * mage.transform.localScale.x * whole * limit * .98f, Is.EqualTo(policy.ClassMinimumPixels * text).Within(.1f));
            Assert.That(Of(dead).Badge.gameObject.activeSelf, Is.True);
            Zoom(limit * 1.02f);
            Assert.That(Of(mage).Pictured, Is.False, "Still a symbol just above the limit.");
            Zoom(limit * policy.PictureReturnFactor * 1.02f);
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
            world.PresentScale(pixels, 1, 1, null, pixels / 20);
            world.ShowActor(one, Kind(adventurer), adventurer, attacker, false); world.ShowActor(two, Kind(!adventurer), !adventurer, target, false);
            float normal = one.transform.localScale.x;
            world.Show(Blow(7), 0);
            world.PresentScale(pixels, 1, 1.4f, null, pixels / 20);
            Assert.That(Shown("LiveAttack"), Is.Not.Null); Assert.That(Shown("LiveDamage").GetComponent<TextMesh>().text, Is.EqualTo("7")); Assert.That(Shown("LiveBlocked"), Is.Null);
            var head = Shown("LiveAttackHead").transform; Vector2 from = Of(one).Middle, to = Of(two).Middle;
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
                world.PresentScale(zoom, 1, 1.4f, null, zoom / 20);
                var number = (Vector2)Shown("LiveDamage").transform.localPosition;
                Assert.That(number.x, Is.EqualTo(Of(two).Middle.x).Within(.01f)); Assert.That((number.y - Of(two).Top) * zoom, Is.InRange(5, 45));
            }
            world.PresentScale(pixels, 1, 9, null, pixels / 20);
            Assert.That(world.ActiveLiveEffects, Is.Zero); Assert.That(Of(one).Acting, Is.False);
            foreach (string name in new[] { "LiveAttack", "LiveAttackEdge", "LiveAttackHead", "LiveTarget", "LiveDamage" }) Assert.That(Shown(name), Is.Null, name);
            world.Show(Blow(0), 0);
            world.PresentScale(pixels, 1, 9.1f, null, pixels / 20);
            Assert.That(Shown("LiveBlocked").GetComponent<SpriteRenderer>().sprite, Is.SameAs(art.BlockedMark)); Assert.That(Shown("LiveDamage"), Is.Null);
        }

        // Help is no attack: its own color, a ring instead of the frame, the name of the ability, and neither a number nor a shield.
        // The same objects show a blow afterwards.
        [Test]
        public void HelpIsShownWithItsNameAndARing()
        {
            var one = new FineMotion.ActorDefinition("one", new FineCell(10, 10), new FineMask(Cells(2, 2, 0, 0)), 5);
            var two = new FineMotion.ActorDefinition("two", new FineCell(16, 14), new FineMask(Cells(2, 2, 0, 0)), 5);
            GameObject Shown(string name) => owner.GetComponentsInChildren<Transform>().Select(item => item.gameObject).FirstOrDefault(item => item.name == name);
            SpriteRenderer giver = View(), friend = View();
            world.PresentScale(100, 1, 1, null, 5);
            world.ShowActor(giver, MvpDungeonPlacementIds.GoblinOptionId, false, one, false); world.ShowActor(friend, MvpDungeonPlacementIds.SkeletonOptionId, false, two, false);
            world.Show(new FineDetachedForeground.Sight { Number = 1, Source = one, Target = two, Ability = "ability.shaman_support" }, 0, key => "<" + key + ">");
            world.PresentScale(100, 1, 1.4f, null, 5);
            var name = Shown("LiveAbility");
            Assert.That(name.GetComponent<TextMesh>().text, Is.EqualTo("<ability.shaman_support.name>"));
            Assert.That(name.transform.localPosition.y, Is.GreaterThan(Of(giver).Top)); Assert.That(name.transform.localPosition.x, Is.EqualTo(Of(giver).Middle.x).Within(.01f));
            Assert.That(Shown("LiveTarget").GetComponent<SpriteRenderer>().sprite, Is.SameAs(art.HelpMark));
            Assert.That(Shown("LiveAttack").GetComponent<SpriteRenderer>().color, Is.EqualTo(policy.LiveHelpColor));
            Assert.That(Shown("LiveDamage"), Is.Null); Assert.That(Shown("LiveBlocked"), Is.Null);
            world.PresentScale(100, 1, 9, null, 5);
            foreach (string gone in new[] { "LiveAbility", "LiveAbilityShadow", "LiveTarget", "LiveAttack" }) Assert.That(Shown(gone), Is.Null, gone);

            world.Show(new FineDetachedForeground.Sight { Number = 2, Source = one, Target = two, Damage = 3 }, 0);
            world.PresentScale(100, 1, 9.3f, null, 5);
            Assert.That(Shown("LiveAbility"), Is.Null); Assert.That(Shown("LiveDamage").GetComponent<TextMesh>().text, Is.EqualTo("3"));
            Assert.That(Shown("LiveTarget").GetComponent<SpriteRenderer>().sprite, Is.SameAs(art.TargetMark));
        }
    }
}
#endif
