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
            internal Vector2 From, To;
            internal float Born;
            internal bool Active, Attack, Blow, Monster;
            internal int Damage;
        }

        private readonly List<LiveEffect> liveEffects = new List<LiveEffect>();
        private readonly List<(SpriteRenderer Track, SpriteRenderer Fill)> actorHealthPool = new List<(SpriteRenderer, SpriteRenderer)>();
        private readonly List<TextMesh> levelPool = new List<TextMesh>();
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
            effect.From = effect.Attack ? MiddleOf(sight.Source) : effect.To;
        }

        private Vector2 MiddleOf(FineMotion.ActorDefinition body) =>
            fineBodies.TryGetValue(body.Id, out var view) && figures.TryGetValue(view, out var figure) ? figure.Middle : Bounding(body).center;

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
                var at = effect.To + new Vector2(0, policy.LiveDamageRisePixels * unit * progress);
                if (effect.Blow)
                {
                    if (effect.Number == null) { effect.Shadow = Label("LiveDamageShadow", 10); effect.Number = Label("LiveDamage", 11); }
                    if (effect.Shield != null) effect.Shield.gameObject.SetActive(false);
                    effect.Number.gameObject.SetActive(sign); effect.Shadow.gameObject.SetActive(sign);
                    string text = effect.Damage.ToString(CultureInfo.InvariantCulture);
                    float alpha = progress < .6f ? 1 : 1 - (progress - .6f) / .4f;
                    Write(effect.Shadow, text, at + new Vector2(1.5f, -1.5f) * unit, policy.LiveDamagePixels, Faded(Color.black, alpha));
                    Write(effect.Number, text, at, policy.LiveDamagePixels, Faded(policy.ReplayCombatDamageColor, alpha));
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

        // Health and level of everybody in the visit that is shown.
        private void PlaceActorHealth()
        {
            int bars = 0, levels = 0;
            if (fineView != null && pixelsPerUnit > 0)
                foreach (var actor in fineView.Actors)
                {
                    if (!fineBodies.TryGetValue(actor.Body.Id, out var view) || !figures.TryGetValue(view, out var figure) ||
                        !fineView.Figures.TryGetValue(actor.Body.Id, out var known)) continue;
                    float health = Mathf.Clamp01((float)actor.Body.Health / known.MaximumHealth);
                    if (!figure.Marker || health < 1)
                    {
                        if (bars == actorHealthPool.Count) actorHealthPool.Add((Entity("LiveHealthTrack", 8), Entity("LiveHealthFill", 9)));
                        PlaceBar(actorHealthPool[bars++], figure, health, actor.Body.Adventurer ? policy.LiveAdventurerAttackColor : policy.ValidColor);
                    }
                    if (!actor.Body.Adventurer || figure.Marker) continue;
                    if (levels == levelPool.Count) levelPool.Add(Label("AdventurerLevel", 9));
                    var text = levelPool[levels++];
                    text.gameObject.SetActive(true); text.anchor = TextAnchor.MiddleLeft;
                    Write(text, known.Level.ToString(CultureInfo.InvariantCulture),
                        new Vector2(figure.Middle.x + figure.Width * .5f + 1 / pixelsPerUnit, figure.Middle.y), policy.LiveLevelPixels, Color.white);
                }
            for (; bars < actorHealthPool.Count; bars++)
            { actorHealthPool[bars].Track.gameObject.SetActive(false); actorHealthPool[bars].Fill.gameObject.SetActive(false); }
            for (; levels < levelPool.Count; levels++) levelPool[levels].gameObject.SetActive(false);
        }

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
