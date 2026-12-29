using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine;

namespace DungeonBuilder.M0
{
    // One rule draws every monster, trap, loot node and adventurer, at rest and during a visit: true proportions, and
    // completely inside the space that the rules give it, in width and in height. Symbols of fixed size stand for all pictures
    // at once when the whole floor is shown. The space never depends on a picture, and nothing in play reads this file.
    public sealed partial class DungeonFloorWorldView
    {
        internal enum FigureState { Ready, Triggered, Used, Defeated }

        internal sealed class Figure
        {
            internal SpriteRenderer View, Badge;
            internal string Assignment, Category, Option, ClassId, Identity;
            // The space that the rules give it.
            internal Rect Body;
            internal FigureState State;
            // Shown as a marker now, because the whole floor is on the screen.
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
        private readonly HashSet<string> acting = new HashSet<string>(StringComparer.Ordinal);
        private Material plainMaterial;
        private TrapApparatusState trapState;
        // The map is so far away that symbols stand for all pictures.
        internal bool ShowsSymbols { get; private set; }

#if UNITY_EDITOR || DUNGEON_LORD_NATIVE_PREVIEW
        // Only for play tests: tries pictures that are larger than their space. Nothing but the drawing changes, and nothing is saved.
        private float previewScale = 1;
        internal float FigureScale => previewScale;
        internal void TryFigureScale(float scale)
        {
            previewScale = scale;
            foreach (var figure in figures.Values) Draw(figure);
            PlaceMonsterHealth(); PlaceActorHealth();
        }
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

        internal void ShowItem(SpriteRenderer view, string assignment, string category, string option, IReadOnlyList<FineCell> cells)
        {
            var figure = FigureOf(view);
            figure.Assignment = assignment; figure.Category = category; figure.Option = option; figure.ClassId = null; figure.Identity = null;
            figure.Body = Bounding(cells);
            figure.State = ItemState(figure);
            Draw(figure);
        }

        internal void ShowActor(SpriteRenderer view, string kind, bool adventurer, FineMotion.ActorDefinition body, bool defeated)
        {
            var figure = FigureOf(view);
            figure.Assignment = null; figure.Category = CanonicalSpatialSaveContracts.MonsterCategoryId;
            figure.Option = adventurer ? null : kind; figure.ClassId = adventurer ? kind ?? string.Empty : null;
            figure.Identity = body.Id;
            figure.Body = Bounding(body);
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
            float longest = Mathf.Max(drawn.x, drawn.y);
            // As large as its space allows in width and in height, and smaller when the data says so, never larger.
            float scale = Mathf.Min(figure.Body.width / drawn.x, figure.Body.height / drawn.y) * Mathf.Min(1, look?.Size ?? visual?.Size ?? 1);
#if UNITY_EDITOR || DUNGEON_LORD_NATIVE_PREVIEW
            scale *= previewScale;
#endif

            // Only the symbols keep a size that can be read.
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
                // A figure stands on the lower edge of its space, with its feet in the middle as far as the space allows it.
                if (look != null || monster)
                {
                    float free = Mathf.Max(0, figure.Body.width - drawn.x * scale) * .5f;
                    center = new Vector2(center.x + Mathf.Clamp((.5f - (look?.FootX ?? visual?.FootX ?? .5f)) * drawn.x * scale, -free, free),
                        figure.Body.yMin + drawn.y * scale * .5f);
                }
            }
            if (figure.Marker && figure.Acting) scale *= policy.ActingSymbolFactor;
            view.sprite = picture;
            view.color = color;
            view.sharedMaterial = outlined && art?.Outline != null ? Outline(token ? policy.AdventurerOutlineColor : monster ? policy.MonsterOutlineColor : policy.OutlineColor,
                (figure.Acting ? policy.ActingOutlinePixels : policy.OutlinePixels) * (token || monster ? Thin(drawn.y * scale * pixelsPerUnit) : 1)) : plainMaterial;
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

        // The line around a small figure is thinner, so that it does not cover the figure. Traps and loot keep theirs, because some
        // of them are hard to see. In steps, for a few materials only.
        private float Thin(float height) => pixelsPerUnit <= 0 ? 1 : Mathf.Clamp(Mathf.Round(height * policy.OutlineShare / policy.OutlinePixels * 8) / 8, .25f, 1);

        private Material Outline(Color color, float pixels)
        {
            if (outlines.TryGetValue((color, pixels), out var material) && material != null) return material;
            material = new Material(policy.Visuals.Outline);
            material.SetColor("_OutlineColor", color);
            material.SetFloat("_OutlinePixels", pixels);
            return outlines[(color, pixels)] = material;
        }

        // Every frame: how large the map is on the screen, and what has happened to the traps. The zoom says how many times
        // larger than in the view of the whole floor. The text setting changes the texts and symbols, not when they appear.
        internal void PresentScale(float unitPixels, float textFactor, float now, TrapApparatusState traps, float zoom = float.PositiveInfinity, float screenFactor = 1)
        {
            liveNow = now;
            if (boundReplay != null) return;
            bool resized = !Mathf.Approximately(unitPixels, pixelsPerUnit) || !Mathf.Approximately(textFactor, textScale);
            pixelsPerUnit = unitPixels; textScale = textFactor; trapState = traps;
            // One limit for everything on the map, so that pictures and symbols are never mixed. It returns a little later.
            // Symbols come only at or close to the view of the whole floor, and not even there when the floor is small.
            float back = ShowsSymbols ? policy.PictureReturnFactor : 1;
            ShowsSymbols = zoom < policy.SymbolZoom * back && pixelsPerUnit < policy.PictureTilePixels * screenFactor * back;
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
