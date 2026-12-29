#if UNITY_EDITOR
using System;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DungeonBuilder.M0.EditorTools.DungeonSpatial.Tests
{
    public sealed class DungeonVisualCatalogTests
    {
        private const string Path="Assets/_Project/UI/ProductionDungeon/Visuals.asset";
        [Test]
        public void ImportedCatalogAndEverySpriteArePersistentAndSurviveReimport()
        {
            var catalog=AssetDatabase.LoadAssetAtPath<DungeonVisualCatalog>(Path);
            Assert.That(catalog,Is.Not.Null); Assert.That(catalog.IsComplete,Is.True);
            var mapped=catalog.RoomStone.Concat(catalog.Boundaries).Concat(catalog.SelectedEdges).Concat(catalog.Contents.Select(c=>c.Sprite)).Concat(new[] {
                catalog.Entrance,catalog.Terminal,catalog.Selection,catalog.Invalid,catalog.Grid,catalog.Anchor,
                catalog.Corridor,catalog.Surrounding,catalog.MonsterFallback,catalog.TrapFallback,catalog.LootFallback,catalog.DoorwayThreshold,catalog.CorridorThreshold }).ToArray();
            var imported=AssetDatabase.FindAssets("t:Texture2D",new[] {"Assets/_Project/UI/ProductionDungeon/Art"})
                .Select(AssetDatabase.GUIDToAssetPath).SelectMany(p=>AssetDatabase.LoadAllAssetsAtPath(p).OfType<Sprite>()).ToArray();
            Assert.That(imported.Length,Is.GreaterThanOrEqualTo(mapped.Distinct().Count()));
            var sprites=mapped.Concat(imported).Distinct().ToArray();
            foreach(var sprite in sprites)
            {
                Assert.That(sprite,Is.Not.Null); Assert.That(EditorUtility.IsPersistent(sprite),Is.True);
                var path=AssetDatabase.GetAssetPath(sprite);
                var importer=AssetImporter.GetAtPath(path) as TextureImporter;
                Assert.That(importer.textureType,Is.EqualTo(TextureImporterType.Sprite));
                Assert.That(importer.mipmapEnabled,Is.EqualTo(DungeonVisualAssetAuthoring.IsPicture(path)),path+": pictures of any size need smaller copies, tiles do not");
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceUpdate);
                Assert.That(AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().Any(s=>s.name==sprite.name),Is.True);
            }
            Assert.That(AssetDatabase.LoadAssetAtPath<DungeonPresentationPolicy>("Assets/_Project/UI/ProductionDungeon/Presentation.asset").Visuals,
                Is.EqualTo(catalog));
        }
        [TestCase("placement.category.monster","placement.option.monster.skeleton","skeleton")]
        [TestCase("placement.category.monster","combat.profile.monster.zombie","zombie")]
        [TestCase("placement.category.trap","placement.option.trap.spike","spike")]
        [TestCase("placement.category.loot_node","placement.option.loot_node.glittering_hoard","glittering-hoard")]
        public void ActualAuthoredOptionsResolveByCategoryAndStableIdentity(string category,string option,string spriteName)
        {
            var catalog=AssetDatabase.LoadAssetAtPath<DungeonVisualCatalog>(Path);
            Assert.That(catalog.Resolve(category,option).name,Is.EqualTo(spriteName));
            var config=JsonUtility.FromJson<RunSimulationConfig>(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/_Project/Data/Bootstrap/run_simulation_config.json").text);
            Assert.That(config,Is.Not.Null);
            Assert.That(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/Bootstrap/run_simulation_config.json").text,
                Does.Contain(option),"Mapping must reference authored identity");
        }
        [Test]
        public void ThresholdArtIsOpenAndMasonrySeamsHaveOpaqueContrast()
        {
            var catalog=AssetDatabase.LoadAssetAtPath<DungeonVisualCatalog>(Path);
            foreach(var sprite in new[] {catalog.DoorwayThreshold,catalog.CorridorThreshold})
            {
                var texture=sprite.texture;
                Assert.That(texture.GetPixel(14,64).a,Is.GreaterThan(.9f),"Raised stone jamb");
                Assert.That(texture.GetPixel(64,80).a,Is.LessThan(.01f),"No closed leaf or barrier in the passage");
            }
            var lip=catalog.Boundaries[2].texture;
            Assert.That(lip.GetPixel(112,64).a,Is.GreaterThan(.9f));
            Assert.That(lip.GetPixel(127,64).grayscale-lip.GetPixel(112,64).grayscale,Is.GreaterThan(.25f),"Dark inset and bright cap survive overview reduction");
        }
        [Test]
        public void UnknownOptionsHaveDistinctSafeFallbacksIndependentOfMappingOrder()
        {
            var catalog=AssetDatabase.LoadAssetAtPath<DungeonVisualCatalog>(Path);
            Assert.That(catalog.Resolve(CanonicalSpatialSaveContracts.MonsterCategoryId,"test.unknown"),Is.EqualTo(catalog.MonsterFallback));
            Assert.That(catalog.Resolve(CanonicalSpatialSaveContracts.TrapCategoryId,"test.unknown"),Is.EqualTo(catalog.TrapFallback));
            Assert.That(catalog.Resolve(CanonicalSpatialSaveContracts.LootNodeCategoryId,"test.unknown"),Is.EqualTo(catalog.LootFallback));
            Assert.That(new[] {catalog.MonsterFallback,catalog.TrapFallback,catalog.LootFallback}.Distinct().Count(),Is.EqualTo(3));
            var copy=UnityEngine.Object.Instantiate(catalog);
            try
            {
                Array.Reverse(copy.Contents);
                foreach(var value in catalog.Contents) Assert.That(copy.Resolve(value.CategoryId,value.OptionId),Is.EqualTo(value.Sprite));
                Assert.That(copy.Resolve("test.unknown.category","test.unknown.option"),Is.Not.Null);
            }
            finally { UnityEngine.Object.DestroyImmediate(copy); }
        }
        [Test]
        public void CatalogContainsOnlyPresentationReferencesAndDoesNotOwnAuthorityFields()
        {
            var fields=typeof(DungeonContentVisual).GetFields().Select(f=>f.Name).ToArray();
            CollectionAssert.AreEquivalent(new[] {"CategoryId","OptionId","Sprite","Triggered","Size","FootX","Padding"},fields);
            Assert.That(typeof(DungeonVisualCatalog).GetFields().Any(f=>f.FieldType==typeof(SaveData)),Is.False);
        }
        // Everything that can be bought has its own picture. A picture that is missing leaves a replacement, never a gap.
        [Test]
        public void EveryOptionHasItsAuthoredPictureAndEveryClassItsSymbol()
        {
            var catalog=AssetDatabase.LoadAssetAtPath<DungeonVisualCatalog>(Path);
            var table=DungeonVisualAssetAuthoring.ReadPictures();
            Assert.That(catalog.Contents.Select(c=>(c.CategoryId,c.OptionId,c.Sprite.name,c.Triggered==null?"":c.Triggered.name,c.Size,c.FootX,c.Padding)),
                Is.EqualTo(table.Pictures.Select(r=>(r.CategoryId,r.OptionId,r.Picture,r.Triggered??"",r.Size,r.FootX,r.Padding))));
            Assert.That(catalog.Classes.Select(c=>(c.ClassId,c.Sprite.name)),Is.EqualTo(table.Classes.Select(r=>(r.ClassId,r.Picture))));
            Assert.That(catalog.Classes.SelectMany(c=>c.Looks.Select(l=>(c.ClassId,l.Sprite.name,l.Size,l.FootX,l.Padding))),
                Is.EqualTo(table.Classes.SelectMany(r=>r.Looks.Select(l=>(r.ClassId,l.Picture,l.Size,l.FootX,l.Padding)))));
            Assert.That(catalog.Classes.All(c=>c.Looks.Length==2&&c.Looks.All(l=>l.Size==1)),Is.True);
            Assert.That(catalog.Contents.All(c=>c.Size>0&&c.Size<=1),Is.True,"Never larger than its space.");
            var progression=MonsterProgressionRules.Load();
            Assert.That(catalog.Contents.Select(c=>c.OptionId),Is.EquivalentTo(Gameplay.MvpDungeonPlacements.MvpDungeonPlacementIds.OrderedOptionIds.Where(o=>!o.Contains(".room."))
                .Concat(progression.Combat.EnabledMonsterIds.Where(progression.IsClass))),"Everything that can be bought, and every class.");
            Assert.That(catalog.Contents.Where(c=>c.CategoryId==CanonicalSpatialSaveContracts.TrapCategoryId).All(c=>c.Triggered!=null),Is.True);
        }
        // The size rule trusts the empty border that pictures.json names. Here the pixels themselves are measured, on every side.
        // Nothing that can be seen may reach into the border, or the picture would leave its space. A figure also has to reach
        // the border somewhere, or it would be drawn smaller than the data says. Traps and loot may be a little smaller.
        // Two pictures of one trap share their frame, so they are measured together. One pixel is less than a third of a
        // hundredth of a figure.
        private const byte Visible=12; // Of 255. Softer edges cannot be seen.
        [Test]
        public void TheEmptyBorderOfEveryPictureIsWhatTheDataSays()
        {
            var catalog=AssetDatabase.LoadAssetAtPath<DungeonVisualCatalog>(Path);
            var pictures=catalog.Contents.Select(c=>(Name:c.OptionId,Figure:c.CategoryId==CanonicalSpatialSaveContracts.MonsterCategoryId,c.Padding,Sprites:c.Triggered==null?new[]{c.Sprite}:new[]{c.Sprite,c.Triggered}))
                .Concat(catalog.Classes.SelectMany(c=>c.Looks).Select(l=>(Name:l.Sprite.name,Figure:true,l.Padding,Sprites:new[]{l.Sprite}))).ToArray();
            Assert.That(pictures,Has.Length.GreaterThan(9));
            var wrong=pictures.Select(p=>(p.Name,p.Figure,p.Padding,Found:Border(p.Sprites)))
                .Where(p=>p.Found.Min()<p.Padding-1||p.Figure&&p.Found.Min()>p.Padding+1)
                .Select(p=>p.Name+": the data says "+p.Padding+", the pixels say left, right, bottom, top "+string.Join(", ",p.Found)).ToArray();
            Assert.That(wrong,Is.Empty,string.Join("\n",wrong));
        }
        // Left, right, bottom, top: the empty pixels before the first one that can be seen.
        internal static int[] Border(params Sprite[] sprites)
        {
            int width=sprites[0].texture.width,height=sprites[0].texture.height;
            int left=width,right=width,bottom=height,top=height;
            foreach(var sprite in sprites)
            {
                Assert.That((sprite.texture.width,sprite.texture.height),Is.EqualTo((width,height)),sprite.name+" has the frame of its partner.");
                Assert.That(sprite.rect,Is.EqualTo(new Rect(0,0,width,height)),sprite.name+" is drawn whole.");
                var pixels=sprite.texture.GetPixels32();
                for(int y=0;y<height;y++) for(int x=0;x<width;x++)
                {
                    if(pixels[y*width+x].a<=Visible) continue;
                    left=Mathf.Min(left,x); right=Mathf.Min(right,width-1-x); bottom=Mathf.Min(bottom,y); top=Mathf.Min(top,height-1-y);
                }
            }
            return new[]{left,right,bottom,top};
        }
        [Test]
        public void ThePictureMeasurementSeesOnePixelOnEverySide()
        {
            var texture=new Texture2D(20,30,TextureFormat.RGBA32,false);
            try
            {
                var pixels=new Color32[600];
                pixels[7*20+4]=new Color32(9,9,9,Visible+1); pixels[0]=new Color32(9,9,9,Visible); pixels[25*20+13]=new Color32(9,9,9,255);
                texture.SetPixels32(pixels); texture.Apply();
                var sprite=Sprite.Create(texture,new Rect(0,0,20,30),Vector2.zero);
                CollectionAssert.AreEqual(new[]{4,6,7,4},Border(sprite));
                UnityEngine.Object.DestroyImmediate(sprite);
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
        }
    }
}
#endif
