using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine;

namespace DungeonBuilder.M0
{
    // One rule draws every monster, trap, loot node and adventurer, at rest and during a visit: true proportions, one
    // common size factor for all figures, feet on the ground of their own room, and symbols of fixed size instead of all
    // pictures at once when the map is far away. The sizes here are those of the pictures.
    // The body that the rules use never depends on them, and nothing in play reads this file.
    public sealed partial class DungeonFloorWorldView
    {
        internal enum FigureState { Ready, Triggered, Used, Defeated }

        internal sealed class Figure
        {
            internal SpriteRenderer View, Badge;
            internal string Assignment, Category, Option, ClassId, Identity;
            internal Rect Body, Site;
            internal FigureState State;
            // Shown as a marker now, because the picture would be too small.
            internal bool Marker;
            // An adventurer with a picture. Without one, the symbol of the class stands in its place.
            internal bool Pictured;
            // Attacks at this moment.
            internal bool Acting;
            // Middle and upper edge of what is drawn, for lines, numbers and health bars.
            internal Vector2 Middle;
            internal float Top, Width;
            internal float Height => 2 * (Top - Middle.y);
        }

        private readonly Dictionary<SpriteRenderer, Figure> figures = new Dictionary<SpriteRenderer, Figure>();
        private readonly Dictionary<string, float> triggeredUntil = new Dictionary<string, float>(StringComparer.Ordinal);
        private readonly Dictionary<(Color, float), Material> outlines = new Dictionary<(Color, float), Material>();
        private readonly Dictionary<TileCoordinate, int> walls = new Dictionary<TileCoordinate, int>();
        private readonly HashSet<string> acting = new HashSet<string>(StringComparer.Ordinal);
        private Material plainMaterial;
        private TrapApparatusState trapState;
        // The map is so far away that symbols stand for all pictures.
        internal bool ShowsSymbols { get; private set; }

        // How large figures are drawn compared with their height. The same for monsters and adventurers.
#if UNITY_EDITOR || DUNGEON_LORD_NATIVE_PREVIEW
        private float previewScale;
        internal float FigureScale => previewScale > 0 ? previewScale : policy.Visuals == null ? 1 : policy.Visuals.FigureScale;
        // Only for play tests: tries another size. Nothing but the drawing changes, and nothing is saved.
        internal void TryFigureScale(float scale)
        {
            previewScale = scale;
            foreach (var figure in figures.Values) Draw(figure);
            PlaceMonsterHealth(); PlaceActorHealth();
        }
#else
        private float FigureScale => policy.Visuals == null ? 1 : policy.Visuals.FigureScale;
#endif
        private float pixelsPerUnit, textScale = 1, liveNow;

        internal IEnumerable<Figure> Figures => figures.Values.Where(item => item.View.gameObject.activeSelf && item.View.enabled);

        private static Rect Bounding(IReadOnlyList<FineCell> cells) => Rect.MinMaxRect(
            cells.Min(cell => cell.X) / (float)FineProjection.Scale, cells.Min(cell => cell.Y) / (float)FineProjection.Scale,
            (cells.Max(cell => cell.X) + 1) / (float)FineProjection.Scale, (cells.Max(cell => cell.Y) + 1) / (float)FineProjection.Scale);

        private static Rect Bounding(FineMotion.ActorDefinition body)
        {
            var area = Bounding(body.Mask.Offsets);
            return new Rect(area.x + body.Anchor.X / (float)FineProjection.Scale, area.y + body.Anchor.Y / (float)FineProjection.Scale, area.width, area.height);
        }

        private static Rect Bounding(IEnumerable<TileCoordinate> site)
        {
            float left = float.MaxValue, bottom = float.MaxValue, right = float.MinValue, top = float.MinValue;
            foreach (var tile in site)
            {
                left = Mathf.Min(left, tile.X); right = Mathf.Max(right, tile.X + 1);
                bottom = Mathf.Min(bottom, tile.Y); top = Mathf.Max(top, tile.Y + 1);
            }
            return Rect.MinMaxRect(left, bottom, right, top);
        }

        internal void ShowItem(SpriteRenderer view, string assignment, string category, string option, IReadOnlyList<FineCell> cells, IEnumerable<TileCoordinate> site)
        {
            var figure = FigureOf(view);
            figure.Assignment = assignment; figure.Category = category; figure.Option = option; figure.ClassId = null; figure.Identity = null;
            figure.Body = Bounding(cells); figure.Site = Bounding(site);
            figure.State = ItemState(figure);
            Draw(figure);
        }

        internal void ShowActor(SpriteRenderer view, string kind, bool adventurer, FineMotion.ActorDefinition body, bool defeated)
        {
            var figure = FigureOf(view);
            figure.Assignment = null; figure.Category = CanonicalSpatialSaveContracts.MonsterCategoryId;
            figure.Option = adventurer ? null : kind; figure.ClassId = adventurer ? kind ?? string.Empty : null;
            figure.Identity = body.Id;
            figure.Body = Bounding(body); figure.Site = default;
            figure.State = defeated ? FigureState.Defeated : FigureState.Ready;
            Draw(figure);
        }

        private Figure FigureOf(SpriteRenderer view)
        {
            if (!figures.TryGetValue(view, out var figure)) figures.Add(view, figure = new Figure { View = view });
            return figure;
        }

        // The view goes back to the plain drawing of a dungeon without exact places.
        private void ClearFigures()
        {
            foreach (var figure in figures.Values)
            {
                if (figure.Badge != null) figure.Badge.gameObject.SetActive(false);
                if (plainMaterial != null) figure.View.sharedMaterial = plainMaterial;
                figure.View.enabled = true;
                figure.Assignment = null; figure.Marker = false;
            }
            figures.Clear();
        }

        private FigureState ItemState(Figure figure)
        {
            if (figure.Category == CanonicalSpatialSaveContracts.MonsterCategoryId)
                return figure.Assignment != null && monsterHealthById.TryGetValue(figure.Assignment, out var record) && record.RevivalRequired
                    ? FigureState.Defeated : FigureState.Ready;
            if (figure.Category != CanonicalSpatialSaveContracts.TrapCategoryId || figure.Assignment == null) return FigureState.Ready;
            if (triggeredUntil.TryGetValue(figure.Assignment, out float until) && liveNow < until) return FigureState.Triggered;
            return trapState?.Contains(figure.Assignment) == true && !trapState.IsReady(figure.Assignment) ? FigureState.Used : FigureState.Ready;
        }

        private void Draw(Figure figure)
        {
            var art = policy.Visuals;
            var view = figure.View;
            if (plainMaterial == null) plainMaterial = view.sharedMaterial;
            bool token = figure.ClassId != null, monster = !token && figure.Category == CanonicalSpatialSaveContracts.MonsterCategoryId;
            bool trap = figure.Category == CanonicalSpatialSaveContracts.TrapCategoryId;
            const float feet = 5; // One tile is five feet wide.

            var visual = token || art == null ? null : art.Find(figure.Category, figure.Option);
            var known = token && art != null ? art.FindClass(figure.ClassId) : null;
            var look = known?.LookOf(figure.Identity);
            figure.Marker = ShowsSymbols;
            if (figure.Marker) look = null;
            figure.Pictured = look != null;
            var picture = art == null ? sprite : look != null ? look.Sprite : token ? known != null ? known.Sprite : art.ClassFallback :
                figure.State == FigureState.Triggered && visual?.Triggered != null ? visual.Triggered : art.Resolve(figure.Category, figure.Option);
            if (picture == null) picture = sprite;
            Vector2 whole = picture.bounds.size;
            float border = (look?.Padding ?? visual?.Padding ?? 0) / picture.pixelsPerUnit;
            var drawn = new Vector2(whole.x - 2 * border, whole.y - 2 * border);
            float longest = Mathf.Max(drawn.x, drawn.y), room = Mathf.Max(figure.Body.width, figure.Body.height);
            float height = look != null ? look.HeightFeet * FigureScale : token ? known?.HeightFeet ?? policy.PictureFallbackFeet * .5f : !monster ? 0 :
                visual == null ? Mathf.Max(policy.PictureFallbackFeet * FigureScale, room * feet) : visual.HeightFeet * FigureScale;
            float scale = height > 0 ? height / (feet * drawn.y) : room / longest;

            // Nothing is drawn larger than it is, except the symbols, which keep a size that can be read.
            figure.Acting = figure.Identity != null && figure.State != FigureState.Defeated && acting.Contains(figure.Identity);
            float pixels = longest * scale * pixelsPerUnit;
            if (token && look == null && pixelsPerUnit > 0 && pixels < policy.ClassMinimumPixels * textScale) scale *= policy.ClassMinimumPixels * textScale / pixels;

            var center = figure.Body.center;
            Color color;
            bool outlined = false;
            if (figure.Marker && !token && art != null)
            {
                picture = monster ? art.MonsterMarker : !trap ? art.LootMarker : figure.State == FigureState.Used ? art.UsedTrapMarker : art.TrapMarker;
                color = figure.State == FigureState.Defeated || figure.State == FigureState.Used ? policy.UsedTrapMarkerColor :
                    monster ? policy.MonsterMarkerColor : trap ? policy.TrapMarkerColor : policy.LootMarkerColor;
                whole = drawn = picture.bounds.size;
                scale = policy.MarkerPixels * textScale / (pixelsPerUnit * Mathf.Max(whole.x, whole.y));
            }
            else
            {
                color = figure.State == FigureState.Defeated ? policy.DefeatedPictureColor : figure.State == FigureState.Used ? policy.UsedTrapColor : Color.white;
                if (art == null) color *= token ? policy.ReplayPartyColor : monster ? policy.MonsterColor : trap ? policy.TrapColor : policy.LootColor;
                outlined = (!token || look != null) && figure.State != FigureState.Used && figure.State != FigureState.Defeated;
                // The figure covers its body, and its feet stand below the middle of it.
                if (token || height > 0)
                    center = token && look == null ? center : new Vector2(center.x + (.5f - (look?.FootX ?? visual?.FootX ?? .5f)) * drawn.x * scale, center.y);
                else if (figure.Site.width > 0)
                {
                    float x = drawn.x * scale * .5f, y = drawn.y * scale * .5f;
                    center = new Vector2(Mathf.Clamp(center.x, figure.Site.xMin + x, figure.Site.xMax - x),
                        Mathf.Clamp(center.y, figure.Site.yMin + y, figure.Site.yMax - y));
                }
            }
            if (figure.Marker && figure.Acting) scale *= policy.ActingSymbolFactor;
            if (token || monster) center = InsideWalls(figure.Body, center, drawn * scale);
            view.sprite = picture;
            view.color = color;
            view.sharedMaterial = outlined && art?.Outline != null ? Outline(token ? policy.AdventurerOutlineColor : monster ? policy.MonsterOutlineColor : policy.OutlineColor,
                figure.Acting ? policy.ActingOutlinePixels : policy.OutlinePixels) : plainMaterial;
            // Who stands further down is in front.
            view.transform.localPosition = new Vector3(center.x, center.y, figure.Body.yMin * .001f);
            view.transform.localRotation = Quaternion.identity;
            view.transform.localScale = new Vector3(scale, scale, 1);
            figure.Middle = center;
            figure.Top = center.y + drawn.y * scale * .5f;
            figure.Width = drawn.x * scale;

            var mark = art == null || figure.Marker && figure.State == FigureState.Used ? null :
                figure.State == FigureState.Defeated ? art.DefeatedMark : figure.State == FigureState.Used ? art.UsedMark : null;
            bool shown = mark != null && view.enabled && view.gameObject.activeSelf;
            if (shown && figure.Badge == null) figure.Badge = Entity("FigureMark", view.sortingOrder + 1);
            if (figure.Badge == null) return;
            figure.Badge.gameObject.SetActive(shown);
            if (!shown) return;
            figure.Badge.sprite = mark;
            figure.Badge.sortingOrder = view.sortingOrder + 1;
            figure.Badge.color = figure.State == FigureState.Defeated ? policy.DefeatedMarkColor : policy.UsedMarkColor;
            float size = Mathf.Min(drawn.x, drawn.y) * scale * (figure.Marker ? .9f : .6f);
            figure.Badge.transform.localPosition = new Vector3(center.x, center.y, view.transform.localPosition.z - .0005f);
            figure.Badge.transform.localScale = new Vector3(size, size, 1);
        }

        private Material Outline(Color color, float pixels)
        {
            if (outlines.TryGetValue((color, pixels), out var material) && material != null) return material;
            material = new Material(policy.Visuals.Outline);
            material.SetColor("_OutlineColor", color);
            material.SetFloat("_OutlinePixels", pixels);
            return outlines[(color, pixels)] = material;
        }

        // A figure is larger than its body, and the walls are drawn a little inside the room. Close to a wall it is moved away from
        // it: the closer, the more, so that figures that stand behind each other stay apart and nobody jumps while walking.
        private Vector2 InsideWalls(Rect body, Vector2 center, Vector2 size)
        {
            if (walls.Count == 0) return center;
            float x = 0, y = 0, columns = 0, rows = 0, wideWall = 0, highWall = 0;
            for (int column = Mathf.FloorToInt(body.xMin); column < body.xMax; column++)
            {
                float part = Mathf.Min(body.xMax, column + 1) - Mathf.Max(body.xMin, column); columns += part;
                int row = Mathf.FloorToInt(body.center.y);
                float move = Away(body.center.y, center.y, body.height, size.y, Wall(column, row, 2), Wall(column, row, 0)) - center.y;
                y += part * move; if (move != 0) wideWall += part;
            }
            for (int row = Mathf.FloorToInt(body.yMin); row < body.yMax; row++)
            {
                float part = Mathf.Min(body.yMax, row + 1) - Mathf.Max(body.yMin, row); rows += part;
                int column = Mathf.FloorToInt(body.center.x);
                float move = Away(body.center.x, center.x, body.width, size.x, Wall(column, row, 3), Wall(column, row, 1)) - center.x;
                x += part * move; if (move != 0) highWall += part;
            }
            return center + new Vector2(Share(x, highWall, rows), Share(y, wideWall, columns));

            // Beside a doorway: with half of the body before the wall it moves away completely, in the middle of the doorway not at all.
            float Share(float moved, float wall, float all) => wall <= 0 ? 0 : moved / wall * Mathf.Min(1, 2 * wall / all);
        }

        // Where the next wall is in this direction: up, right, down or left. Infinite when none is near.
        private float Wall(int column, int row, int direction)
        {
            var step = BoundarySteps[direction]; int sign = step.X + step.Y;
            for (int i = 0; i < 4; i++)
            {
                if (!walls.TryGetValue(new TileCoordinate(column + i * step.X, row + i * step.Y), out int mask)) break;
                if ((mask & 1 << direction) != 0) return (step.X != 0 ? column : row) + i * sign + (sign > 0 ? 1 : 0);
            }
            return sign * float.PositiveInfinity;
        }

        private float Away(float body, float center, float deep, float size, float low, float high)
        {
            float lowest = low + policy.WallWidth + size / 2, highest = high - policy.WallWidth - size / 2;
            if (lowest > highest) return (low + high) / 2;
            float move = policy.WallWidth + (size - deep) / 2, moved = center;
            if (move > 0)
                moved += move * (Mathf.Clamp01(1 - (body - deep / 2 - low) / policy.WallReach) - Mathf.Clamp01(1 - (high - deep / 2 - body) / policy.WallReach));
            return Mathf.Clamp(moved, lowest, highest);
        }

        // Every frame: how large the map is on the screen, and what has happened to the traps.
        internal void PresentScale(float unitPixels, float textFactor, float now, TrapApparatusState traps)
        {
            liveNow = now;
            if (boundReplay != null) return;
            bool resized = !Mathf.Approximately(unitPixels, pixelsPerUnit) || !Mathf.Approximately(textFactor, textScale);
            pixelsPerUnit = unitPixels; textScale = textFactor; trapState = traps;
            // One limit for everything on the map, so that pictures and symbols are never mixed. It returns a little later.
            ShowsSymbols = pixelsPerUnit > 0 && pixelsPerUnit < policy.PictureTilePixels * textScale * (ShowsSymbols ? policy.PictureReturnFactor : 1);
            CollectActing();
            foreach (var figure in figures.Values)
            {
                var state = figure.Assignment == null ? figure.State : ItemState(figure);
                if (!resized && state == figure.State && figure.Acting == (figure.Identity != null && state != FigureState.Defeated && acting.Contains(figure.Identity))) continue;
                figure.State = state;
                Draw(figure);
            }
            if (resized) { PlaceMonsterHealth(); PlaceActorHealth(); }
            UpdateLive();
        }
    }
}
