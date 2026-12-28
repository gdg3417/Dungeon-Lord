using System;
using System.Collections.Generic;
using System.Globalization;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine;

namespace DungeonBuilder.M0
{
    // What happens in a visit, while it happens: a line for an attack, a number for the damage, a shield for a blow that did
    // nothing, and the triggered picture of a trap. All of it is gone after a moment, and nothing in play knows of it.
    public sealed partial class DungeonFloorWorldView
    {
        private sealed class LiveEffect
        {
            internal SpriteRenderer Line, Shield;
            internal TextMesh Number, Shadow;
            internal Vector2 From, To, Above;
            internal float Born;
            internal bool Active, Attack, Blow, Monster;
            internal int Damage;
        }

        private readonly List<LiveEffect> liveEffects = new List<LiveEffect>();
        private readonly List<(SpriteRenderer Track, SpriteRenderer Fill)> actorHealthPool = new List<(SpriteRenderer, SpriteRenderer)>();
        private readonly List<(TextMesh Shadow, TextMesh Text)> levelPool = new List<(TextMesh, TextMesh)>();
        private readonly List<SpriteRenderer> classPool = new List<SpriteRenderer>();
        private long? lastSight;

        internal int ActiveLiveEffects { get { int count = 0; foreach (var item in liveEffects) if (item.Active) count++; return count; } }

        internal void PresentSights(IReadOnlyList<FineDetachedForeground.Sight> sights, bool hidden)
        {
            long latest = sights == null || sights.Count == 0 ? 0 : sights[sights.Count - 1].Number;
            // What happened before this view was opened, or in another dungeon, is not shown any more.
            bool show = !hidden && lastSight.HasValue && latest > lastSight.Value && fineContentFootprints != null;
            if (show)
            {
                int order = 0;
                foreach (var sight in sights)
                    if (sight.Number > lastSight.Value && sight.Floor == FloorInstanceId) Show(sight, order++);
            }
            lastSight = latest;
            if (hidden) ClearLive();
        }

        internal void Show(FineDetachedForeground.Sight sight, int order)
        {
            if (sight.Trap != null) triggeredUntil[sight.Trap] = liveNow + policy.LiveTrapSeconds;
            if (sight.Trap != null && sight.Damage == 0) return;
            LiveEffect effect = null;
            foreach (var item in liveEffects) if (!item.Active) { effect = item; break; }
            if (effect == null) liveEffects.Add(effect = new LiveEffect());
            effect.Active = true; effect.Born = liveNow + order * policy.LiveStaggerSeconds;
            effect.Attack = sight.Source.Id != null; effect.Blow = sight.Damage > 0; effect.Damage = sight.Damage;
            effect.Monster = effect.Attack && !sight.Source.Adventurer;
            effect.To = MiddleOf(sight.Target);
            // The number stands over the target, where no symbol and no health bar covers it.
            effect.Above = new Vector2(effect.To.x, FigureOf(sight.Target)?.Top ?? effect.To.y);
            effect.From = effect.Attack ? MiddleOf(sight.Source) : effect.To;
        }

        private Figure FigureOf(FineMotion.ActorDefinition body) =>
            fineBodies.TryGetValue(body.Id, out var view) && figures.TryGetValue(view, out var figure) ? figure : null;
        private Vector2 MiddleOf(FineMotion.ActorDefinition body) => FigureOf(body)?.Middle ?? Bounding(body).center;

        private void ClearLive()
        {
            foreach (var effect in liveEffects) { effect.Active = false; Hide(effect); }
            triggeredUntil.Clear();
        }

        private static void Hide(LiveEffect effect)
        {
            if (effect.Line != null) effect.Line.gameObject.SetActive(false);
            if (effect.Shield != null) effect.Shield.gameObject.SetActive(false);
            if (effect.Number != null) { effect.Number.gameObject.SetActive(false); effect.Shadow.gameObject.SetActive(false); }
        }

        private void UpdateLive()
        {
            if (pixelsPerUnit <= 0) return;
            float unit = 1 / pixelsPerUnit;
            foreach (var effect in liveEffects)
            {
                if (!effect.Active) continue;
                float age = liveNow - effect.Born;
                if (age < 0) { Hide(effect); continue; }
                if (age >= Mathf.Max(policy.LiveAttackSeconds, policy.LiveDamageSeconds)) { effect.Active = false; Hide(effect); continue; }

                bool line = effect.Attack && age < policy.LiveAttackSeconds;
                if (line && effect.Line == null) effect.Line = Entity("LiveAttack", 9);
                if (effect.Line != null) effect.Line.gameObject.SetActive(line);
                if (line)
                {
                    var way = effect.To - effect.From;
                    // The line runs to its target first, so that the player sees who attacks whom.
                    float reach = Mathf.Clamp01(age / (policy.LiveAttackSeconds * .35f));
                    effect.Line.color = Faded(effect.Monster ? policy.LiveMonsterAttackColor : policy.LiveAdventurerAttackColor, 1 - age / policy.LiveAttackSeconds * .7f);
                    effect.Line.transform.localPosition = effect.From + way * reach * .5f;
                    effect.Line.transform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg);
                    effect.Line.transform.localScale = new Vector3(way.magnitude * reach, policy.LiveAttackPixels * unit, 1);
                }

                float progress = age / policy.LiveDamageSeconds;
                bool sign = progress < 1;
                var at = effect.Above + new Vector2(0, ((policy.LiveDamagePixels * .5f + policy.LiveHealthPixels + policy.LiveClassPixels * .5f) * textScale + policy.LiveDamageRisePixels * progress) * unit);
                if (effect.Blow)
                {
                    if (effect.Number == null) { effect.Shadow = Label("LiveDamageShadow", 10); effect.Number = Label("LiveDamage", 11); }
                    if (effect.Shield != null) effect.Shield.gameObject.SetActive(false);
                    effect.Number.gameObject.SetActive(sign); effect.Shadow.gameObject.SetActive(sign);
                    string text = effect.Damage.ToString(CultureInfo.InvariantCulture);
                    float alpha = progress < .6f ? 1 : 1 - (progress - .6f) / .4f;
                    Write(effect.Shadow, text, at + new Vector2(1.5f, -1.5f) * unit, policy.LiveDamagePixels, Faded(Color.black, alpha));
                    Write(effect.Number, text, at, policy.LiveDamagePixels, Faded(policy.LiveDamageColor, alpha));
                }
                else if (policy.Visuals != null)
                {
                    if (effect.Shield == null) effect.Shield = Entity("LiveBlocked", 10);
                    if (effect.Number != null) { effect.Number.gameObject.SetActive(false); effect.Shadow.gameObject.SetActive(false); }
                    effect.Shield.gameObject.SetActive(sign);
                    effect.Shield.sprite = policy.Visuals.BlockedMark;
                    effect.Shield.color = Faded(Color.white, 1 - progress * progress);
                    effect.Shield.transform.localPosition = at;
                    effect.Shield.transform.localScale = Vector3.one * (policy.LiveBlockedPixels * textScale * unit);
                }
            }
        }

        private static Color Faded(Color color, float alpha) { color.a *= Mathf.Clamp01(alpha); return color; }

        private TextMesh Label(string name, int order)
        {
            var child = new GameObject(name, typeof(TextMesh)) { layer = gameObject.layer };
            child.transform.SetParent(transform, false);
            var text = child.GetComponent<TextMesh>();
            text.fontSize = 64; text.fontStyle = FontStyle.Bold; text.anchor = TextAnchor.MiddleCenter;
            child.GetComponent<MeshRenderer>().sortingOrder = order;
            return text;
        }

        private void Write(TextMesh text, string value, Vector2 at, float size, Color color)
        {
            text.text = value; text.color = color;
            text.transform.localPosition = at;
            // A character of size one and 64 points is 6.4 units high.
            text.characterSize = size * textScale / (pixelsPerUnit * 6.4f);
        }

        // Health of everybody in the visit that is shown, and class and level of the adventurers. Far away there is less to read:
        // health only of the hurt, and no levels. The class stays, because the classes look alike when they are small.
        private void PlaceActorHealth()
        {
            int bars = 0, levels = 0, classes = 0;
            bool near = pixelsPerUnit >= policy.LiveDetailPixels * textScale;
            if (fineView != null && pixelsPerUnit > 0)
                foreach (var actor in fineView.Actors)
                {
                    if (!fineBodies.TryGetValue(actor.Body.Id, out var view) || !figures.TryGetValue(view, out var figure) ||
                        !fineView.Figures.TryGetValue(actor.Body.Id, out var known)) continue;
                    float health = Mathf.Clamp01((float)actor.Body.Health / known.MaximumHealth);
                    bool bar = health < 1 || !figure.Marker && near;
                    if (bar)
                    {
                        if (bars == actorHealthPool.Count) actorHealthPool.Add((Entity("LiveHealthTrack", 8), Entity("LiveHealthFill", 9)));
                        PlaceBar(actorHealthPool[bars++], figure, health, actor.Body.Adventurer ? policy.LiveAdventurerAttackColor : policy.ValidColor);
                    }
                    if (!actor.Body.Adventurer || figure.Marker) continue;
                    if (figure.Pictured) PlaceClass(figure, bar, ref classes);
                    if (!near) continue;
                    if (levels == levelPool.Count) levelPool.Add((Label("AdventurerLevelShadow", 9), Label("AdventurerLevel", 10)));
                    var (shadow, text) = levelPool[levels++];
                    shadow.gameObject.SetActive(true); text.gameObject.SetActive(true);
                    // On the lower right edge of the symbol, so that nobody who stands beside it hides the level.
                    string level = known.Level.ToString(CultureInfo.InvariantCulture);
                    float pixel = 1 / pixelsPerUnit;
                    var corner = !figure.Pictured ? figure.Middle + new Vector2(.38f, -.38f) * figure.Width :
                        new Vector2(figure.Middle.x + BarWidth(figure) * .5f + policy.LiveLevelPixels * textScale * .4f * pixel, BarHeight(figure));
                    Write(shadow, level, corner + new Vector2(1.5f, -1.5f) / pixelsPerUnit, policy.LiveLevelPixels, Color.black);
                    Write(text, level, corner, policy.LiveLevelPixels, Color.white);
                }
            for (; bars < actorHealthPool.Count; bars++)
            { actorHealthPool[bars].Track.gameObject.SetActive(false); actorHealthPool[bars].Fill.gameObject.SetActive(false); }
            for (; classes < classPool.Count; classes++) classPool[classes].gameObject.SetActive(false);
            for (; levels < levelPool.Count; levels++)
            { levelPool[levels].Shadow.gameObject.SetActive(false); levelPool[levels].Text.gameObject.SetActive(false); }
        }

        // The symbol of the class, small and left of the health bar, or alone above the head.
        private void PlaceClass(Figure figure, bool bar, ref int used)
        {
            var art = policy.Visuals;
            if (used == classPool.Count) classPool.Add(Entity("AdventurerClass", 9));
            var view = classPool[used++];
            view.gameObject.SetActive(true);
            view.sprite = art.FindClass(figure.ClassId)?.Sprite ?? art.ClassFallback;
            view.color = Color.white;
            float size = policy.LiveClassPixels * textScale / pixelsPerUnit;
            view.transform.localPosition = new Vector2(figure.Middle.x - (bar ? BarWidth(figure) * .5f + size * .5f : 0), BarHeight(figure));
            view.transform.localScale = Vector3.one * (size / Mathf.Max(view.sprite.bounds.size.x, view.sprite.bounds.size.y));
        }

        private float BarWidth(Figure figure) => Mathf.Max(figure.Body.width, policy.LiveHealthMinimumPixels * textScale / pixelsPerUnit);
        private float BarHeight(Figure figure) => figure.Top + policy.LiveHealthPixels * textScale / pixelsPerUnit;

        private void PlaceBar((SpriteRenderer Track, SpriteRenderer Fill) bar, Figure figure, float fraction, Color color)
        {
            float unit = pixelsPerUnit > 0 ? 1 / pixelsPerUnit : .02f, height = policy.LiveHealthPixels * textScale * unit, inset = unit;
            float width = Mathf.Max(figure.Body.width, policy.LiveHealthMinimumPixels * textScale * unit);
            float filled = Mathf.Max(0, (width - 2 * inset) * fraction);
            var at = new Vector3(figure.Middle.x, figure.Top + height);
            bar.Track.transform.localPosition = at;
            bar.Track.transform.localScale = new Vector3(width, height + 2 * inset, 1);
            bar.Track.color = policy.GridColor;
            bar.Track.gameObject.SetActive(true);
            bar.Fill.transform.localPosition = at + new Vector3(-width / 2 + inset + filled / 2, 0);
            bar.Fill.transform.localScale = new Vector3(filled, height, 1);
            bar.Fill.color = color;
            bar.Fill.gameObject.SetActive(filled > 0);
        }
    }
}
