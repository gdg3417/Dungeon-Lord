using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine;

namespace DungeonBuilder.M0
{
    // One rule draws every monster, trap, loot node and adventurer, at rest and during a visit: true proportions, feet on
    // the ground, and a marker of fixed size when the picture gets too small. The sizes here are those of the pictures.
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
            // Middle and upper edge of what is drawn, for lines, numbers and health bars.
            internal Vector2 Middle;
            internal float Top, Width;
        }

        private readonly Dictionary<SpriteRenderer, Figure> figures = new Dictionary<SpriteRenderer, Figure>();
        private readonly Dictionary<string, float> triggeredUntil = new Dictionary<string, float>(StringComparer.Ordinal);
        private Material outlineMaterial, plainMaterial;
        private TrapApparatusState trapState;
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
            figure.Assignment = assignment; figure.Category = category; figure.Option = option; figure.ClassId = null;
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
            float Pixels(Sprite of, int padding, float feetHigh) => pixelsPerUnit * feetHigh / feet *
                Mathf.Max(1, (of.bounds.size.x * of.pixelsPerUnit - 2 * padding) / (of.bounds.size.y * of.pixelsPerUnit - 2 * padding));
            bool Small(float drawnPixels, float limit) => pixelsPerUnit > 0 &&
                drawnPixels < limit * textScale * (figure.Marker ? policy.PictureReturnFactor : 1);
            // The symbol replaces the picture of an adventurer that would be too small. That is earlier than for a monster, because
            // a party stands close together, and small adventurers look alike.
            bool replaced = look != null && Small(Pixels(look.Sprite, look.Padding, look.HeightFeet), policy.AdventurerMinimumPixels);
            if (replaced) look = null;
            figure.Pictured = look != null;
            var picture = art == null ? sprite : look != null ? look.Sprite : token ? known != null ? known.Sprite : art.ClassFallback :
                figure.State == FigureState.Triggered && visual?.Triggered != null ? visual.Triggered : art.Resolve(figure.Category, figure.Option);
            if (picture == null) picture = sprite;
            Vector2 whole = picture.bounds.size;
            float border = (look?.Padding ?? visual?.Padding ?? 0) / picture.pixelsPerUnit;
            var drawn = new Vector2(whole.x - 2 * border, whole.y - 2 * border);
            float longest = Mathf.Max(drawn.x, drawn.y), room = Mathf.Max(figure.Body.width, figure.Body.height);
            float height = look != null ? look.HeightFeet : token ? known?.HeightFeet ?? policy.PictureFallbackFeet * .5f : !monster ? 0 :
                visual == null ? Mathf.Max(policy.PictureFallbackFeet, room * feet) : visual.HeightFeet;
            float scale = height > 0 ? height / (feet * drawn.y) : room / longest;

            // Nothing is drawn larger than it is. A picture that gets too small becomes a marker of fixed size.
            float pixels = longest * scale * pixelsPerUnit;
            if (look != null) figure.Marker = false;
            else if (token)
            {
                bool small = pixelsPerUnit > 0 && pixels < policy.ClassMinimumPixels * textScale;
                figure.Marker = replaced || small;
                if (small) scale *= policy.ClassMinimumPixels * textScale / pixels;
            }
            else figure.Marker = Small(pixels, policy.PictureMinimumPixels);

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
                if (token || height > 0)
                {
                    // The feet stand a little inside the lower edge of the body.
                    float ground = figure.Body.yMin + figure.Body.height * policy.PictureFootInset;
                    center = token && look == null ? center : new Vector2(center.x + (.5f - (look?.FootX ?? visual?.FootX ?? .5f)) * drawn.x * scale, ground + drawn.y * scale * .5f);
                }
                else if (figure.Site.width > 0)
                {
                    float x = drawn.x * scale * .5f, y = drawn.y * scale * .5f;
                    center = new Vector2(Mathf.Clamp(center.x, figure.Site.xMin + x, figure.Site.xMax - x),
                        Mathf.Clamp(center.y, figure.Site.yMin + y, figure.Site.yMax - y));
                }
            }
            view.sprite = picture;
            view.color = color;
            view.sharedMaterial = outlined && Outline() != null ? outlineMaterial : plainMaterial;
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

        private Material Outline()
        {
            if (outlineMaterial != null || policy.Visuals?.Outline == null) return outlineMaterial;
            outlineMaterial = new Material(policy.Visuals.Outline);
            outlineMaterial.SetColor("_OutlineColor", policy.OutlineColor);
            outlineMaterial.SetFloat("_OutlinePixels", policy.OutlinePixels);
            return outlineMaterial;
        }

        // Every frame: how large the map is on the screen, and what has happened to the traps.
        internal void PresentScale(float unitPixels, float textFactor, float now, TrapApparatusState traps)
        {
            liveNow = now;
            if (boundReplay != null) return;
            bool resized = !Mathf.Approximately(unitPixels, pixelsPerUnit) || !Mathf.Approximately(textFactor, textScale);
            pixelsPerUnit = unitPixels; textScale = textFactor; trapState = traps;
            foreach (var figure in figures.Values)
            {
                var state = figure.Assignment == null ? figure.State : ItemState(figure);
                if (!resized && state == figure.State) continue;
                figure.State = state;
                Draw(figure);
            }
            if (resized) { PlaceMonsterHealth(); PlaceActorHealth(); }
            UpdateLive();
        }
    }
}
