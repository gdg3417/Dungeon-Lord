#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

namespace DungeonBuilder.M0.EditorTools
{
    public static class DungeonVisualAssetAuthoring
    {
        public const string Root = "Assets/_Project/UI/ProductionDungeon/";

        [Serializable] internal sealed class PictureRow
        {
            public string CategoryId, OptionId, ClassId, Picture, Triggered;
            public float HeightFeet, FootX = .5f;
            public int Padding;
            public LookRow[] Looks;
        }
        [Serializable] internal sealed class LookRow { public string Picture; public float HeightFeet, FootX = .5f; public int Padding; }
        [Serializable] internal sealed class PictureTable { public float FigureScale; public PictureRow[] Pictures, Classes; }
        internal static PictureTable ReadPictures() => JsonUtility.FromJson<PictureTable>(File.ReadAllText(Root + "pictures.json"));

        // Pictures that are drawn much smaller than they are need smooth steps down. Each is one unit large, with the
        // whole border, because the outline is drawn there.
        internal static bool IsPicture(string path) => ReadPictures() is var table && table.Pictures.Concat(table.Classes)
                .Any(row => row.Picture == Path.GetFileNameWithoutExtension(path) || row.Triggered == Path.GetFileNameWithoutExtension(path) ||
                    row.Looks?.Any(look => look.Picture == Path.GetFileNameWithoutExtension(path)) == true) ||
            Path.GetFileName(path).StartsWith("class-") || Path.GetFileName(path).StartsWith("mark-") || Path.GetFileName(path).StartsWith("marker-");
        [MenuItem("Dungeon Lord/Production Dungeon/Author visual assets")]
        public static void Author()
        {
            AssetDatabase.Refresh();
            foreach (var path in Directory.GetFiles(Root + "Art", "*.png"))
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.alphaIsTransparency = true; importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Bilinear; importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.isReadable = true; // Bounded qualification alpha inspection; no runtime pixel access.
                importer.maxTextureSize = 2048;
                importer.spritePixelsPerUnit = path.EndsWith("content-atlas.png") ? 512 : 128;
                if (IsPicture(path))
                {
                    importer.mipmapEnabled = true; importer.wrapMode = TextureWrapMode.Clamp;
                    importer.GetSourceTextureWidthAndHeight(out int width, out int height);
                    importer.spritePixelsPerUnit = Mathf.Max(width, height);
                    var settings = new TextureImporterSettings(); importer.ReadTextureSettings(settings);
                    settings.spriteMeshType = SpriteMeshType.FullRect; settings.spriteAlignment = (int)SpriteAlignment.Center;
                    importer.SetTextureSettings(settings);
                }
                importer.spriteImportMode = path.EndsWith("content-atlas.png") ? SpriteImportMode.Multiple : SpriteImportMode.Single;
                if (importer.spriteImportMode == SpriteImportMode.Multiple)
                {
                    string[] names = { "skeleton", "spike", "hoard", "entrance", "terminal", "monster-fallback" };
                    var factories=new SpriteDataProviderFactories(); factories.Init();
                    var provider=factories.GetSpriteEditorDataProviderFromObject(importer); provider.InitSpriteEditorDataProvider();
                    var old=provider.GetSpriteRects();
                    var rects=names.Select((name,i)=>new SpriteRect { name=name,
                        rect=new Rect(i%3*512,i<3 ? 512 : 0,512,512),pivot=new Vector2(.5f,.5f),alignment=SpriteAlignment.Center,
                        spriteID=old.FirstOrDefault(r=>r.name==name)?.spriteID ?? GUID.Generate() }).ToArray();
                    provider.SetSpriteRects(rects);
                    provider.GetDataProvider<ISpriteNameFileIdDataProvider>().SetNameFileIdPairs(rects.Select(r=>new SpriteNameFileIdPair(r.name,r.spriteID)));
                    provider.Apply();
                }
                importer.SaveAndReimport();
            }
            var catalog = AssetDatabase.LoadAssetAtPath<DungeonVisualCatalog>(Root + "Visuals.asset");
            if (catalog == null) { catalog = ScriptableObject.CreateInstance<DungeonVisualCatalog>(); AssetDatabase.CreateAsset(catalog,Root+"Visuals.asset"); }
            Sprite Surface(string name) => AssetDatabase.LoadAssetAtPath<Sprite>(Root+"Art/"+name+".png");
            var atlas = AssetDatabase.LoadAllAssetsAtPath(Root+"Art/content-atlas.png").OfType<Sprite>().ToDictionary(s=>s.name);
            catalog.RoomStone = new[] { Surface("room-stone-a"),Surface("room-stone-b"),Surface("room-stone-c") };
            catalog.Boundaries = Enumerable.Range(0,16).Select(i=>Surface("boundary-"+i)).ToArray();
            catalog.SelectedEdges = Enumerable.Range(0,16).Select(i=>Surface("selected-edge-"+i)).ToArray();
            catalog.Corridor=Surface("corridor-stone"); catalog.Surrounding=Surface("surrounding-rock");
            catalog.DoorwayThreshold=Surface("doorway-threshold"); catalog.CorridorThreshold=Surface("corridor-threshold");
            catalog.Entrance=atlas["entrance"]; catalog.Terminal=atlas["terminal"];
            catalog.Selection=Surface("selection"); catalog.Invalid=Surface("invalid"); catalog.Grid=Surface("grid"); catalog.Anchor=Surface("anchor");
            catalog.MonsterFallback=atlas["monster-fallback"]; catalog.TrapFallback=Surface("trap-fallback"); catalog.LootFallback=Surface("loot-fallback");
            var table = ReadPictures();
            catalog.Contents = table.Pictures.Select(row => new DungeonContentVisual { CategoryId = row.CategoryId, OptionId = row.OptionId,
                Sprite = Surface(row.Picture), Triggered = string.IsNullOrEmpty(row.Triggered) ? null : Surface(row.Triggered),
                HeightFeet = row.HeightFeet, FootX = row.FootX, Padding = row.Padding }).ToArray();
            catalog.Classes = table.Classes.Select(row => new DungeonClassVisual { ClassId = row.ClassId, Sprite = Surface(row.Picture),
                HeightFeet = row.HeightFeet, Looks = (row.Looks ?? Array.Empty<LookRow>()).Select(look => new DungeonAdventurerLook {
                    Sprite = Surface(look.Picture), HeightFeet = look.HeightFeet, FootX = look.FootX, Padding = look.Padding }).ToArray() }).ToArray();
            if (catalog.Contents.Any(item => item.Sprite == null) || catalog.Classes.Any(item => item.Sprite == null || item.Looks.Any(look => look.Sprite == null)))
                throw new InvalidOperationException("production.dungeon.visuals_missing");
            catalog.ClassFallback = Surface("class-unknown");
            catalog.MonsterMarker = Surface("marker-monster"); catalog.TrapMarker = Surface("marker-trap");
            catalog.UsedTrapMarker = Surface("marker-trap-used"); catalog.LootMarker = Surface("marker-loot");
            catalog.DefeatedMark = Surface("mark-defeated"); catalog.BlockedMark = Surface("mark-blocked"); catalog.UsedMark = Surface("mark-used");
            catalog.ArrowMark = Surface("mark-arrow"); catalog.TargetMark = Surface("mark-target"); catalog.FigureScale = table.FigureScale;
            catalog.Plain = AssetDatabase.LoadAssetAtPath<Material>("Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat");
            catalog.Outline = AssetDatabase.LoadAssetAtPath<Shader>(Root + "PictureOutline.shader");
            if (!catalog.IsComplete || catalog.Boundaries.Any(s=>s==null)) throw new InvalidOperationException("production.dungeon.visuals_missing");
            var policy=AssetDatabase.LoadAssetAtPath<DungeonPresentationPolicy>(Root+"Presentation.asset");
            policy.Visuals=catalog; policy.EntitySize=.92f; policy.TileSize=1;
            EditorUtility.SetDirty(catalog); EditorUtility.SetDirty(policy); AssetDatabase.SaveAssets();
        }
    }
}
#endif
