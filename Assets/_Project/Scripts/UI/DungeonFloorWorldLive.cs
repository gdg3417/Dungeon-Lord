using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using UnityEngine;

namespace DungeonBuilder.M0
{
    // What happens in a visit, while it happens: an arrow from the attacker to
    // the target, both marked for a moment, a number for the damage, a shield for a blow that did
    // nothing, and the triggered picture of a trap. An ability shows its name: help for a friend has its own color and a ring, a raised shield a ring, and a strong attack a thicker arrow. All of it is gone after a moment, and nothing in play knows of it.
    public sealed partial class DungeonFloorWorldView
    {
        private sealed class LiveEffect
        {
            internal SpriteRenderer Edge, Line, Head, Target, Shield;
            internal FineDetachedForeground.Sight Sight;
            internal TextMesh Number, Shadow, Name, NameShadow;
            internal Vector2 Above;
            internal float Born;
            internal bool Active, Attack, Blow, Monster, Help, Strong;
            internal string Ability;
            internal int Damage, Beside;
        }

        private readonly List<LiveEffect> liveEffects = new List<LiveEffect>();
        private readonly List<(SpriteRenderer Track, SpriteRenderer Fill)> actorHealthPool = new List<(SpriteRenderer, SpriteRenderer)>();
        private readonly List<(TextMesh Shadow, TextMesh Text)> levelPool = new List<(TextMesh, TextMesh)>();
        private readonly List<SpriteRenderer> classPool = new List<SpriteRenderer>();
        private readonly List<SpriteRenderer> helpPool = new List<SpriteRenderer>(), starPool = new List<SpriteRenderer>();
        private long? lastSight;

        internal int ActiveLiveEffects { get { int count = 0; foreach (var item in liveEffects) if (item.Active) count++; return count; } }

        internal void PresentSights(IReadOnlyList<FineDetachedForeground.Sight> sights, bool hidden, Func<string, string> text = null)
        {
            long latest = sights == null || sights.Count == 0 ? 0 : sights[sights.Count - 1].Number;
            // What happened before this view was opened, or in another dungeon, is not shown any more.
            bool show = !hidden && lastSight.HasValue && latest > lastSight.Value && fineContentFootprints != null;
            if (show)
            {
                int order = 0;
                foreach (var sight in sights)
                    if (sight.Number > lastSight.Value && sight.Floor == FloorInstanceId) Show(sight, order++, text);
            }
            lastSight = latest;
            if (hidden) ClearLive();
        }

        internal void Show(FineDetachedForeground.Sight sight, int order, Func<string, string> text = null)
        {
            if (sight.Trap != null) triggeredUntil[sight.Trap] = liveNow + policy.LiveTrapSeconds;
            if (sight.Trap != null && sight.Damage == 0) return;
            LiveEffect effect = null;
            foreach (var item in liveEffects) if (!item.Active) { effect = item; break; }
            if (effect == null) liveEffects.Add(effect = new LiveEffect());
            effect.Active = true; effect.Born = liveNow + order * policy.LiveStaggerSeconds;
            // Who raises a shield is its own target. No arrow leads to itself.
            effect.Attack = sight.Source.Id != null && sight.Source.Id != sight.Target.Id; effect.Blow = sight.Damage > 0; effect.Damage = sight.Damage;
            effect.Monster = effect.Attack && !sight.Source.Adventurer;
            effect.Strong = sight.Skill; effect.Help = sight.Ability != null && !sight.Skill; effect.Ability = sight.Ability != null ? text?.Invoke(sight.Ability + ".name") ?? string.Empty : null;
            effect.Sight = sight;
            effect.Above = MiddleOf(sight.Target);
            // Several numbers over one target stand beside each other: middle, right, left.
            int beside = 0;
            foreach (var item in liveEffects) if (item != effect && item.Active && item.Sight.Target.Id == sight.Target.Id) beside++;
            effect.Beside = beside % 3 == 2 ? -1 : beside % 3;
        }

        // Also of somebody who has just been defeated.
        private Figure FigureOf(FineMotion.ActorDefinition body)
        {
            foreach (var figure in figures.Values)
                if (figure.Identity == body.Id && figure.View != null && figure.View.gameObject.activeInHierarchy) return figure;
            return null;
        }
        private Vector2 MiddleOf(FineMotion.ActorDefinition body) => FigureOf(body)?.Middle ?? Bounding(body).center;

        private void ClearLive()
        {
            foreach (var effect in liveEffects) { effect.Active = false; Hide(effect); }
            triggeredUntil.Clear();
        }

        // Who attacks at this moment.
        private void CollectActing()
        {
            acting.Clear();
            foreach (var effect in liveEffects)
                if (effect.Active && effect.Attack && liveNow >= effect.Born && liveNow - effect.Born < policy.LiveAttackSeconds) acting.Add(effect.Sight.Source.Id);
        }

        private static void ShowArrow(LiveEffect effect, bool shown)
        {
            if (effect.Line == null) return;
            foreach (var part in new[] { effect.Edge, effect.Line, effect.Head, effect.Target }) part.gameObject.SetActive(shown);
        }

        // Over the figures, from the attacker to the target. It follows both when they move.
        private void PlaceArrow(LiveEffect effect, float age, float unit)
        {
            if (effect.Line == null)
            {
                effect.Edge = Entity("LiveAttackEdge", 12); effect.Line = Entity("LiveAttack", 13); effect.Head = Entity("LiveAttackHead", 14);
                effect.Target = Entity("LiveTarget", 11);
                if (policy.Visuals != null) effect.Head.sprite = policy.Visuals.ArrowMark;
            }
            if (policy.Visuals != null) effect.Target.sprite = effect.Help ? policy.Visuals.HelpMark : policy.Visuals.TargetMark;
            ShowArrow(effect, true);
            // Smaller figures get smaller arrows and frames.
            float shrink = Mathf.Clamp(pixelsPerUnit / (policy.LiveDetailPixels * textScale), policy.LiveSmallestArrow, 1), full = unit;
            unit *= shrink;
            Figure source = FigureOf(effect.Sight.Source), target = FigureOf(effect.Sight.Target);
            Vector2 from = MiddleOf(effect.Sight.Source), to = MiddleOf(effect.Sight.Target), way = to - from;
            float length = way.magnitude, head = policy.LiveArrowPixels * (effect.Strong ? Mathf.Sqrt(policy.LiveStrongAttack) : 1) * textScale * unit;
            var ahead = length > .001f ? way / length : Vector2.right;
            // From the edge of the one to the edge of the other. When they stand very close, still long enough to see the direction.
            from += ahead * Mathf.Min(length * .3f, (source?.Width ?? 0) * .4f); to -= ahead * Mathf.Min(length * .3f, (target?.Width ?? 0) * .3f);
            float least = policy.LiveArrowMinimumPixels * textScale * unit;
            if ((to - from).magnitude < least) { var middle = (from + to) / 2; from = middle - ahead * least / 2; to = middle + ahead * least / 2; }
            float fade = Mathf.Clamp01((policy.LiveAttackSeconds - age) / (policy.LiveAttackSeconds * .25f));
            var color = Faded(effect.Help ? policy.LiveHelpColor : effect.Monster ? policy.LiveMonsterAttackColor : policy.LiveAdventurerAttackColor, fade);
            var tip = Vector2.Lerp(from, to, Mathf.Max(least * .6f / (to - from).magnitude, Mathf.Clamp01(age / (policy.LiveAttackSeconds * .2f))));
            var end = tip - ahead * head * .7f;
            var turn = Quaternion.Euler(0, 0, Mathf.Atan2(ahead.y, ahead.x) * Mathf.Rad2Deg);
            float thick = policy.LiveAttackPixels * (effect.Strong ? policy.LiveStrongAttack : 1);
            Stretch(effect.Edge, (thick + 3) * full * Mathf.Sqrt(shrink), Faded(Color.black, fade * .8f));
            Stretch(effect.Line, thick * full * Mathf.Sqrt(shrink), color);
            effect.Head.transform.localPosition = tip - ahead * head * .5f; effect.Head.transform.localRotation = turn;
            effect.Head.transform.localScale = Vector3.one * head; effect.Head.color = color;
            float size = Mathf.Max(target == null ? .5f : Mathf.Max(target.Width, target.Height), 0) + policy.LiveTargetPixels * textScale * unit;
            effect.Target.transform.localPosition = MiddleOf(effect.Sight.Target); effect.Target.transform.localScale = Vector3.one * size; effect.Target.color = color;
            // Several attackers on one target: one mark is enough, the newest.
            foreach (var other in liveEffects)
                if (other != effect && other.Active && other.Attack && other.Help == effect.Help && other.Sight.Target.Id == effect.Sight.Target.Id && liveNow >= other.Born &&
                    (other.Born > effect.Born || other.Born == effect.Born && other.Sight.Number > effect.Sight.Number)) effect.Target.gameObject.SetActive(false);

            void Stretch(SpriteRenderer part, float wide, Color tint)
            {
                part.transform.localPosition = (from + end) / 2; part.transform.localRotation = turn;
                part.transform.localScale = new Vector3(Mathf.Max(0, Vector2.Dot(end - from, ahead)), wide, 1); part.color = tint;
            }
        }

        private static void Hide(LiveEffect effect)
        {
            ShowArrow(effect, false);
            if (effect.Shield != null) effect.Shield.gameObject.SetActive(false);
            if (effect.Number != null) { effect.Number.gameObject.SetActive(false); effect.Shadow.gameObject.SetActive(false); }
            HideName(effect);
        }

        private static void HideName(LiveEffect effect)
        {
            if (effect.Name != null) { effect.Name.gameObject.SetActive(false); effect.NameShadow.gameObject.SetActive(false); }
        }

        // Which ability it is, over the head of its owner and over a number that may stand there.
        private void PlaceName(LiveEffect effect, float progress, float unit)
        {
            if (progress >= 1) { HideName(effect); return; }
            if (effect.Name == null) { effect.NameShadow = Label("LiveAbilityShadow", 15); effect.Name = Label("LiveAbility", 16); }
            effect.Name.gameObject.SetActive(true); effect.NameShadow.gameObject.SetActive(true);
            var helper = FigureOf(effect.Sight.Source);
            var top = helper == null ? MiddleOf(effect.Sight.Source) : new Vector2(helper.Middle.x, helper.Top);
            var at = top + new Vector2(0, (policy.LiveDamagePixels + policy.LiveAbilityPixels + policy.LiveHealthPixels) * textScale * unit);
            float alpha = progress < .7f ? 1 : 1 - (progress - .7f) / .3f;
            Write(effect.NameShadow, effect.Ability, at + new Vector2(1.5f, -1.5f) * unit, policy.LiveAbilityPixels, Faded(Color.black, alpha));
            Write(effect.Name, effect.Ability, at, policy.LiveAbilityPixels, Faded(effect.Strong ? policy.LiveMonsterAttackColor : policy.LiveHelpColor, alpha));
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

                if (effect.Attack && age < policy.LiveAttackSeconds) PlaceArrow(effect, age, unit); else ShowArrow(effect, false);

                float progress = age / policy.LiveDamageSeconds;
                if (effect.Ability != null) PlaceName(effect, progress, unit); else HideName(effect);
                if (effect.Help)
                {
                    if (effect.Shield != null) effect.Shield.gameObject.SetActive(false);
                    if (effect.Number != null) { effect.Number.gameObject.SetActive(false); effect.Shadow.gameObject.SetActive(false); }
                    continue;
                }
                bool sign = progress < 1;
                // Over the head of the target, where no symbol and no health bar covers it, also when the target walks on.
                if (FigureOf(effect.Sight.Target) is Figure hit) effect.Above = new Vector2(hit.Middle.x, hit.Top);
                var at = effect.Above + new Vector2(effect.Beside * policy.LiveDamagePixels * .65f * textScale * unit, ((policy.LiveDamagePixels * .5f + policy.LiveHealthPixels + policy.LiveClassPixels * .5f) * textScale + policy.LiveDamageRisePixels * progress) * unit);
                if (effect.Blow)
                {
                    if (effect.Number == null) { effect.Shadow = Label("LiveDamageShadow", 15); effect.Number = Label("LiveDamage", 16); }
                    if (effect.Shield != null) effect.Shield.gameObject.SetActive(false);
                    effect.Number.gameObject.SetActive(sign); effect.Shadow.gameObject.SetActive(sign);
                    string text = effect.Damage.ToString(CultureInfo.InvariantCulture);
                    float alpha = progress < .6f ? 1 : 1 - (progress - .6f) / .4f;
                    Write(effect.Shadow, text, at + new Vector2(1.5f, -1.5f) * unit, policy.LiveDamagePixels, Faded(Color.black, alpha));
                    Write(effect.Number, text, at, policy.LiveDamagePixels, Faded(policy.LiveDamageColor, alpha));
                }
                else if (policy.Visuals != null)
                {
                    if (effect.Shield == null) effect.Shield = Entity("LiveBlocked", 15);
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
            int bars = 0, levels = 0, classes = 0, helped = 0, stars = 0;
            bool near = pixelsPerUnit >= policy.LiveDetailPixels * textScale;
            if (fineView != null && pixelsPerUnit > 0)
                foreach (var actor in fineView.Actors)
                {
                    if (!fineBodies.TryGetValue(actor.Body.Id, out var view) || !figures.TryGetValue(view, out var figure) ||
                        !fineView.Figures.TryGetValue(actor.Body.Id, out var known)) continue;
                    if (policy.Visuals != null && fineView.Helped.Contains(actor.Body.Id)) PlaceRing(figure, ref helped, policy.LiveHelpColor);
                    else if (policy.Visuals != null && fineView.Afraid.Contains(actor.Body.Id)) PlaceRing(figure, ref helped, policy.LiveMonsterAttackColor);
                    float health = Mathf.Clamp01((float)actor.Body.Health / known.MaximumHealth);
                    bool bar = health < 1 || !figure.Marker && near;
                    if (bar)
                    {
                        if (bars == actorHealthPool.Count) actorHealthPool.Add((Entity("LiveHealthTrack", 8), Entity("LiveHealthFill", 9)));
                        PlaceBar(actorHealthPool[bars++], figure, health, actor.Body.Adventurer ? policy.LiveAdventurerAttackColor : policy.ValidColor);
                    }
                    if (known.Elite && policy.Visuals != null) PlaceStar(figure, ref stars);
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
            for (; stars < starPool.Count; stars++) starPool[stars].gameObject.SetActive(false);
            for (; helped < helpPool.Count; helped++) helpPool[helped].gameObject.SetActive(false);
            for (; classes < classPool.Count; classes++) classPool[classes].gameObject.SetActive(false);
            for (; levels < levelPool.Count; levels++)
            { levelPool[levels].Shadow.gameObject.SetActive(false); levelPool[levels].Text.gameObject.SetActive(false); }
        }

        // Above the head of an elite visitor, over the health bar and the symbol of the class.
        private void PlaceStar(Figure figure, ref int used)
        {
            if (used == starPool.Count) starPool.Add(Entity("LiveElite", 11));
            var star = starPool[used++];
            star.gameObject.SetActive(true);
            star.sprite = policy.Visuals.EliteMark; star.color = policy.LiveEliteColor;
            star.transform.localPosition = new Vector2(figure.Middle.x,
                BarHeight(figure) + (policy.LiveClassPixels + policy.LiveElitePixels) * .5f * textScale / pixelsPerUnit);
            star.transform.localScale = Vector3.one * (policy.LiveElitePixels * textScale / pixelsPerUnit);
        }

        // On the ground around a monster, as long as it hits harder or its shield is up.
        private void PlaceRing(Figure figure, ref int used, Color color)
        {
            if (used == helpPool.Count) helpPool.Add(Entity("LiveHelped", 6));
            var ring = helpPool[used++];
            ring.gameObject.SetActive(true);
            ring.sprite = policy.Visuals.HelpMark; ring.color = color;
            ring.transform.localPosition = figure.Middle;
            ring.transform.localScale = Vector3.one * (Mathf.Max(figure.Width, figure.Height) + policy.LiveHelpRingPixels * textScale / pixelsPerUnit);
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
