#if UNITY_EDITOR || DUNGEON_LORD_NATIVE_PREVIEW
using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine;

namespace DungeonBuilder.M0
{
    /// <summary>
    /// Photographs the map and compares every symbol and every picture on it with what must be there, pixel by pixel. Only for
    /// tests and for the picture check of the preview: looking at the settings of a picture is not enough, because the wrong
    /// one can still reach the screen.
    /// </summary>
    internal sealed class DungeonPictureCheck : IDisposable
    {
        internal sealed class Result
        {
            internal int Compared, Hidden;
            internal readonly List<string> Wrong = new List<string>();
        }

        private const float PixelsPerTile = 192;
        private readonly DungeonFloorWorldView world;
        private readonly DungeonVisualCatalog art;
        private readonly DungeonPresentationPolicy policy;
        private readonly Camera camera;
        private readonly Rect area;
        private readonly RenderTexture target;
        private readonly Texture2D image;
        private readonly int width, height;

        internal DungeonPictureCheck(DungeonFloorWorldView world, DungeonPresentationPolicy policy, Camera camera, Rect area)
        {
            this.world = world; this.policy = policy; this.camera = camera; this.area = area; art = policy.Visuals;
            width = Mathf.CeilToInt(area.width * PixelsPerTile); height = Mathf.CeilToInt(area.height * PixelsPerTile);
            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            image = new Texture2D(width, height, TextureFormat.RGBA32, false);
        }

        public void Dispose() { UnityEngine.Object.DestroyImmediate(image); target.Release(); UnityEngine.Object.DestroyImmediate(target); }

        private Color32[] Photograph()
        {
            var (rect, place, size, old) = (camera.rect, camera.transform.position, camera.orthographicSize, camera.targetTexture);
            try
            {
                camera.targetTexture = target; camera.rect = new Rect(0, 0, 1, 1); camera.orthographicSize = area.height / 2;
                camera.transform.position = new Vector3(area.center.x, area.center.y, place.z);
                camera.Render(); RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0); RenderTexture.active = null;
                return image.GetPixels32();
            }
            finally { camera.targetTexture = old; camera.rect = rect; camera.transform.position = place; camera.orthographicSize = size; }
        }

        internal byte[] Picture() { Photograph(); image.Apply(); return image.EncodeToPNG(); }

        /// <summary>What must be there, from the kind and the state of the item alone.</summary>
        internal static Sprite Expected(DungeonVisualCatalog art, DungeonFloorWorldView.Figure figure, bool symbols)
        {
            if (figure.ClassId != null)
            {
                var known = art.Classes.FirstOrDefault(item => item.ClassId == figure.ClassId);
                return (symbols ? null : known?.LookOf(figure.Identity)?.Sprite) ?? known?.Sprite ?? art.ClassFallback;
            }
            bool monster = figure.Category == CanonicalSpatialSaveContracts.MonsterCategoryId, trap = figure.Category == CanonicalSpatialSaveContracts.TrapCategoryId;
            bool used = figure.State == DungeonFloorWorldView.FigureState.Used;
            if (symbols) return monster ? art.MonsterMarker : !trap ? art.LootMarker : used ? art.UsedTrapMarker : art.TrapMarker;
            var visual = art.Contents.FirstOrDefault(item => item.CategoryId == figure.Category && item.OptionId == figure.Option);
            return visual == null ? monster ? art.MonsterFallback : trap ? art.TrapFallback : art.LootFallback :
                figure.State == DungeonFloorWorldView.FigureState.Triggered ? visual.Triggered : visual.Sprite;
        }

        /// <summary>Compares the map as it is now. <paramref name="symbols"/>: whether it must show symbols at this zoom.</summary>
        internal Result Compare(bool symbols)
        {
            var result = new Result();
            var figures = world.Figures.ToArray();
            var together = Photograph();
            // Everything that belongs to the figures away: what is left is the ground, with its doorways and stairs.
            var all = world.GetComponentsInChildren<Renderer>().Where(item => item.enabled && (item is SpriteRenderer || item is MeshRenderer)).ToArray();
            var bounds = all.ToDictionary(item => item, item => item.bounds);
            var loose = all.Where(item => item.name != "FixedIdentity" && item.name != "SavedConnectionThreshold").ToArray();
            foreach (var item in loose) item.enabled = false;
            Color32[] ground;
            try { ground = Photograph(); }
            finally { foreach (var item in loose) item.enabled = true; }
            var candidates = art.Contents.SelectMany(item => new[] { item.Sprite, item.Triggered }).Concat(art.Classes.SelectMany(item =>
                item.Looks.Select(look => look.Sprite).Append(item.Sprite))).Concat(new[] { art.MonsterMarker, art.TrapMarker, art.UsedTrapMarker,
                art.LootMarker, art.MonsterFallback, art.TrapFallback, art.LootFallback, art.ClassFallback }).Where(item => item != null).Distinct().ToArray();
            foreach (var figure in figures)
            {
                var view = figure.View;
                string name = figure.ClassId ?? figure.Option;
                var expected = Expected(art, figure, symbols);
                if (view.sprite != expected) result.Wrong.Add(name + " (" + figure.State + ") has the picture " + view.sprite.name + " instead of " + expected.name);
                // Other parts in front of it or beside it say nothing about this one.
                // What stands behind it is seen beside it, and through it when it is not solid.
                var others = all.Where(item => item != view && bounds[item].Intersects(bounds[view])).OrderBy(item => Behind(item, view) ? 1 : 0)
                    .Select(item => (bounds[item], Behind(item, view))).ToArray();
                float share = Different(expected, view, together, ground, others, out int seen);
                if (seen < 40) { result.Hidden++; continue; }
                result.Compared++;
                if (share < .08f) continue;
                var best = candidates.OrderBy(item => Different(item, view, together, ground, others, out _)).First();
                result.Wrong.Add(name + " (" + figure.State + ") must show " + expected.name + ", but the screen shows " +
                    (Different(best, view, together, ground, others, out _) < .08f ? best.name : "something else") + " (" + (int)(share * 100) + " percent wrong)");
            }
            return result;
        }

        private static bool Behind(Renderer item, Renderer view) => item.sortingOrder < view.sortingOrder;

        private float Different(Sprite sprite, SpriteRenderer view, Color32[] seen, Color32[] ground, (Bounds Area, bool Behind)[] others, out int compared)
        {
            compared = 0; int wrong = 0;
            var texture = sprite.texture; var part = sprite.rect;
            Vector2 middle = view.transform.position, size = Vector2.Scale(sprite.bounds.size, view.transform.lossyScale);
            float level = Mathf.Max(0, Mathf.Log(part.height / (size.y * PixelsPerTile), 2)), edge = policy.OutlinePixels + 2.5f;
            Color tint = view.color;
            int left = Mathf.FloorToInt((middle.x - size.x / 2 - area.xMin) * PixelsPerTile), right = Mathf.CeilToInt((middle.x + size.x / 2 - area.xMin) * PixelsPerTile);
            int low = Mathf.FloorToInt((middle.y - size.y / 2 - area.yMin) * PixelsPerTile), high = Mathf.CeilToInt((middle.y + size.y / 2 - area.yMin) * PixelsPerTile);
            Color At(float x, float y)
            {
                float u = ((x + .5f) / PixelsPerTile + area.xMin - middle.x) / size.x + .5f, v = ((y + .5f) / PixelsPerTile + area.yMin - middle.y) / size.y + .5f;
                if (u < 0 || v < 0 || u > 1 || v > 1) return Color.clear;
                return texture.GetPixelBilinear((part.x + u * part.width) / texture.width, (part.y + v * part.height) / texture.height, Mathf.Min((int)Mathf.Round(level), texture.mipmapCount - 1));
            }
            for (int y = Mathf.Max(0, low); y < Mathf.Min(height, high); y++)
                for (int x = Mathf.Max(0, left); x < Mathf.Min(width, right); x++)
                {
                    var point = new Vector3((x + .5f) / PixelsPerTile + area.xMin, (y + .5f) / PixelsPerTile + area.yMin);
                    var color = At(x, y);
                    // Only the inside of the picture and the empty part around it: the soft edge and the outline are left out.
                    bool inside = color.a > .97f, empty = color.a < .02f, covered = false;
                    if (!inside && !empty) continue;
                    foreach (var (other, behind) in others)
                        covered |= !(behind && inside && tint.a > .99f) && point.x > other.min.x - .02f && point.x < other.max.x + .02f && point.y > other.min.y - .02f && point.y < other.max.y + .02f;
                    if (covered) continue;
                    for (int i = 0; i < 8 && (inside || empty); i++)
                    {
                        float near = At(x + edge * Mathf.Cos(i * Mathf.PI / 4), y + edge * Mathf.Sin(i * Mathf.PI / 4)).a;
                        if (inside ? near < .97f : near > .02f) inside = empty = false;
                    }
                    if (!inside && !empty) continue;
                    Color below = ((Color)ground[y * width + x]).linear, got = seen[y * width + x], by = tint.linear;
                    bool Fits(Color own)
                    {
                        own = own.linear;
                        var wanted = (inside ? Color.Lerp(below, new Color(own.r * by.r, own.g * by.g, own.b * by.b), tint.a) : below).gamma;
                        return Mathf.Abs(got.r - wanted.r) + Mathf.Abs(got.g - wanted.g) + Mathf.Abs(got.b - wanted.b) <= .3f;
                    }
                    compared++;
                    if (Fits(color)) continue;
                    // A line inside the picture may lie one pixel beside its exact place.
                    bool beside = false;
                    for (int i = 0; inside && !beside && i < 9; i++) beside = Fits(At(x + i % 3 - 1, y + i / 3 - 1));
                    if (!beside) wrong++;
                }
            return compared == 0 ? 0 : wrong / (float)compared;
        }
    }
}
#endif
