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
            Assert.That((rest.sprite.bounds.size.y - 2 * border) * scale * 5, Is.EqualTo(visual.HeightFeet).Within(.01f), "Feet, from the data.");
            float feet = rest.transform.localPosition.y - (rest.sprite.bounds.size.y / 2 - border) * scale;
            Assert.That(feet, Is.InRange(2f, 2f + depth / 5f), "It stands on its own ground.");
        }

        // Unity draws many pictures in one go. Each must still show its own, exactly as when it is drawn alone.
        [Test]
        public void EveryOutlinedPictureIsDrawnWithItsOwnPicture()
        {
            var kinds = new[] { (Monster, MvpDungeonPlacementIds.GoblinOptionId), (Monster, MvpDungeonPlacementIds.SkeletonOptionId),
                (Monster, MvpDungeonPlacementIds.ZombieOptionId), (Trap, MvpDungeonPlacementIds.SpikeTrapOptionId), (Trap, MvpDungeonPlacementIds.ChillingSigilOptionId),
                (CanonicalSpatialSaveContracts.LootNodeCategoryId, MvpDungeonPlacementIds.BasicLootNodeOptionId),
                (CanonicalSpatialSaveContracts.LootNodeCategoryId, MvpDungeonPlacementIds.HiddenCacheOptionId) };
            const int cell = 128;
            string[] names = kinds.Select(kind => kind.Item2).Concat(art.Classes.Select(item => item.ClassId)).ToArray();
            var views = kinds.Select((kind, i) =>
            {
                var view = View();
                world.ShowItem(view, null, kind.Item1, kind.Item2, Cells(2, 2, 10 + 10 * i, 10), new[] { new TileCoordinate(2 + 2 * i, 2) });
                return view;
            }).Concat(art.Classes.Select((item, i) =>
            {
                var view = View();
                var body = new FineMotion.ActorDefinition("run/member/" + i, new FineCell(10 + 10 * (kinds.Length + i), 10), new FineMask(Cells(2, 2, 0, 0)), 5);
                world.ShowActor(view, item.ClassId, true, body, false);
                return view;
            })).ToArray();
            world.PresentScale(cell / 2f, 1, 0, null);
            var cameraObject = new GameObject("camera", typeof(Camera)); cameraObject.transform.SetParent(owner.transform, false);
            var camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(cell * names.Length, cell, 24);
            var image = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            camera.orthographic = true; camera.orthographicSize = 1; camera.targetTexture = target;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            camera.transform.position = new Vector3(1.5f + names.Length, 2.6f, -10);
            Color32[] Drawn(int column)
            {
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                RenderTexture.active = null;
                var pixels = image.GetPixels32();
                return Enumerable.Range(0, cell * cell).Select(i => pixels[i / cell * target.width + column * cell + i % cell]).ToArray();
            }
            try
            {
                Assert.That(views.Select(view => view.sharedMaterial).Distinct().Count(), Is.EqualTo(1), "One outline for all.");
                // From far away, where all are markers, straight to the pictures, as when the player zooms in.
                world.PresentScale(5, 1, 0, null);
                Drawn(0);
                world.PresentScale(cell / 2f, 1, 0, null);
                var together = Enumerable.Range(0, names.Length).Select(Drawn).ToArray();
                for (int i = 0; i < names.Length; i++)
                {
                    foreach (var view in views) view.enabled = view == views[i];
                    var alone = Drawn(i);
                    Assert.That(alone.Count(pixel => pixel.r + pixel.g + pixel.b > 60), Is.GreaterThan(40), names[i] + " can be seen.");
                    int other = Enumerable.Range(0, alone.Length).Count(at => Mathf.Abs(alone[at].r - together[i][at].r) +
                        Mathf.Abs(alone[at].g - together[i][at].g) + Mathf.Abs(alone[at].b - together[i][at].b) > 12);
                    Assert.That(other, Is.Zero, names[i] + " keeps its own picture.");
                }
            }
            finally { camera.targetTexture = null; Object.DestroyImmediate(target); Object.DestroyImmediate(image); }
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

        private static readonly string[] Classes = { "warrior", "cleric", "rogue", "ranger", "mage" };

        // Adventurers follow the rule of the monsters: six feet from the data, true proportions, feet on the ground, an outline.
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
                Assert.That((view.sprite.bounds.size.y - 2 * border) * scale * 5, Is.EqualTo(6).Within(.01f));
                Assert.That(view.transform.localPosition.y - (view.sprite.bounds.size.y / 2 - border) * scale, Is.InRange(2f, 2.4f), "It stands on its own ground.");
                Assert.That(view.sharedMaterial, Is.SameAs(goblin.sharedMaterial), "The same outline.");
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
            float limit = policy.AdventurerMinimumPixels * text / 1.2f;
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
