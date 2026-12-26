using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;
using DungeonBuilder.M0.Gameplay.RunSimulation;
using UnityEngine;

namespace DungeonBuilder.M0
{
    public sealed partial class DungeonFloorWorldView
    {
        private SpriteRenderer foregroundParty;
        private LivingDungeonForegroundInspection foregroundView;
        private int foregroundProjection = -1;
        private bool foregroundHidden;
        private Vector2 foregroundFrom, foregroundTarget;
        private long foregroundMotionAt, foregroundMotionUnits;
        private bool foregroundMotion;
        public bool ForegroundPartyVisible => foregroundParty != null && foregroundParty.gameObject.activeSelf;
        public Vector2 ForegroundPartyPosition => foregroundParty == null ? default : (Vector2)foregroundParty.transform.localPosition;
        public bool TryForegroundPartyBounds(out Bounds bounds)
        {
            bounds = ForegroundPartyVisible ? foregroundParty.bounds : default;
            return ForegroundPartyVisible;
        }
        public void PresentForeground(LivingDungeonForegroundInspection view, bool hidden, long? observedTime = null)
        {
            if (foregroundView != view || foregroundProjection != ReconstructionCount || foregroundHidden != hidden) {
                var previous = foregroundView;
                bool continuous = ForegroundPartyVisible && !foregroundHidden && foregroundProjection == ReconstructionCount &&
                    previous?.RunId == view?.RunId && previous?.FloorId == view?.FloorId;
                var previousTarget = foregroundTarget;
                foregroundView = view; foregroundProjection = ReconstructionCount; foregroundHidden = hidden; foregroundMotion = false;
                if (foregroundParty != null) foregroundParty.gameObject.SetActive(false);
                var location = view?.PositionStep ?? view?.Step;
                if (hidden || view?.RunId == null || floor == null || production == null || !view.GeometryCompatible || view.FloorId != FloorInstanceId ||
                    !location.HasValue || view.Members == null || !view.Members.Any(m => m.Health > 0) ||
                    !TryForegroundPosition(location.Value, out var position)) return;
                if (foregroundParty == null) {
                    foregroundParty = Entity("ForegroundParty", 5); foregroundParty.sprite = anchorSprite;
                    foregroundParty.transform.localScale = Vector3.one * policy.ReplayPartySize;
                }
                foregroundTarget = position;
                if (continuous && observedTime.HasValue && view.Ordinal > previous.Ordinal && view.MovementUnits > 0) {
                    var moves = view.Steps.Where(s => s.Ordinal >= previous.Ordinal && s.Kind == Gameplay.RunSimulation.RunStepKind.Movement).ToArray();
                    if (moves.Length == 1 && moves[0].Distance == 1 &&
                        !view.Steps.Any(s => s.Ordinal >= previous.Ordinal && s.Kind == Gameplay.RunSimulation.RunStepKind.FloorTransfer) &&
                        TryForegroundPosition(moves[0], out var destination) && destination == position) {
                        var origin = view.Steps.Where(s => s.Ordinal < moves[0].Ordinal &&
                            s.PositionSpace != Gameplay.RunSimulation.RunPositionSpace.None).Select(s => (Gameplay.RunSimulation.RunStep?)s).LastOrDefault();
                        var delta = position - previousTarget;
                        if (origin.HasValue && TryForegroundPosition(origin.Value, out var source) && source == previousTarget &&
                            (Mathf.Abs(delta.x) == 1 && delta.y == 0 || Mathf.Abs(delta.y) == 1 && delta.x == 0)) {
                            foregroundFrom = previousTarget; foregroundMotionAt = checked(view.AdmittedAt + moves[0].LogicalTime);
                            foregroundMotionUnits = view.MovementUnits; foregroundMotion = true;
                        }
                    }
                }
                foregroundParty.color = view.AnnouncedAction == Gameplay.RunSimulation.RunStepKind.MonsterEngagement ? policy.ReplayEngagingColor : policy.ReplayPartyColor;
                foregroundParty.transform.localPosition = position;
                foregroundParty.gameObject.SetActive(true);
            }
            if (foregroundMotion && ForegroundPartyVisible && observedTime.HasValue) {
                float progress = Mathf.Clamp01((float)((double)(observedTime.Value - foregroundMotionAt) / foregroundMotionUnits));
                foregroundParty.transform.localPosition = Vector2.Lerp(foregroundFrom, foregroundTarget, progress);
                if (progress >= 1) foregroundMotion = false;
            }
        }
        private readonly List<SpriteRenderer> fineBodyPool = new List<SpriteRenderer>();
        private readonly List<SpriteRenderer> fineCorpsePool = new List<SpriteRenderer>();
        private readonly Dictionary<string, SpriteRenderer> fineBodies = new Dictionary<string, SpriteRenderer>(StringComparer.Ordinal);
        private readonly List<SpriteRenderer> suppressedFineDefenders = new List<SpriteRenderer>();
        private FineDetachedForeground.FloorObservation fineView;
        private int fineGeometry = -1;
        private Bounds? finePartyBounds;

        internal Bounds? FinePartyBounds => finePartyBounds;

        internal bool TryFineActorBounds(string actor, out Bounds bounds)
        {
            bool found = fineBodies.TryGetValue(actor, out var spriteView);
            bounds = found ? spriteView.bounds : default;
            return found;
        }

        internal void PresentFineForeground(FineDetachedForeground.FloorObservation view)
        {
            if (ReferenceEquals(fineView, view) && fineGeometry == ReconstructionCount) return;
            fineView = view;
            fineGeometry = ReconstructionCount;
            foreach (var defender in suppressedFineDefenders) defender.enabled = true;
            suppressedFineDefenders.Clear();
            fineBodies.Clear();
            finePartyBounds = null;
            foreach (var body in fineBodyPool) body.gameObject.SetActive(false);
            foreach (var corpse in fineCorpsePool) corpse.gameObject.SetActive(false);
            if (view == null || floor == null || policy == null) return;

            string prefix = RunSimulationService.RunId(view.Sequence) + "/";
            var defenderViews = new Dictionary<string, SpriteRenderer>(StringComparer.Ordinal);
            for (int i = 0; i < identities.Count; i++)
                if (identities[i].CategoryId == CanonicalSpatialSaveContracts.MonsterCategoryId)
                    defenderViews.Add(prefix + identities[i].AssignmentId, pool[i]);

            foreach (var actor in view.Actors)
            {
                var body = actor.Body;
                defenderViews.TryGetValue(body.Id, out var placed);
                if (placed != null)
                {
                    placed.enabled = false;
                    suppressedFineDefenders.Add(placed);
                }
                if (body.Health <= 0) continue;
                var rendered = ReplayView(fineBodyPool, fineBodies.Count, "ConfirmedFineActor", 6);
                // A monster that the player has moved to another floor or stored is still here for this party.
                rendered.sprite = placed != null ? placed.sprite : policy.Visuals != null && view.Monsters.TryGetValue(body.Id, out string kind)
                    ? policy.Visuals.Resolve(CanonicalSpatialSaveContracts.MonsterCategoryId, kind) : anchorSprite;
                rendered.color = body.Adventurer ? policy.ReplayPartyColor : Color.white;
                var offsets = body.Mask.Offsets;
                float left = offsets.Min(cell => cell.X), bottom = offsets.Min(cell => cell.Y);
                float right = offsets.Max(cell => cell.X) + 1, top = offsets.Max(cell => cell.Y) + 1;
                rendered.transform.localPosition = new Vector3((body.Anchor.X + (left + right) * .5f) / FineProjection.Scale,
                    (body.Anchor.Y + (bottom + top) * .5f) / FineProjection.Scale);
                var art = rendered.sprite.bounds.size;
                rendered.transform.localScale = new Vector3((right - left) / (FineProjection.Scale * art.x),
                    (top - bottom) / (FineProjection.Scale * art.y), 1);
                rendered.gameObject.SetActive(true);
                fineBodies.Add(body.Id, rendered);
                if (body.Adventurer)
                {
                    var bounds = finePartyBounds ?? rendered.bounds;
                    bounds.Encapsulate(rendered.bounds);
                    finePartyBounds = bounds;
                }
            }

            for (int i = 0; i < view.CorpseCells.Count; i++)
            {
                var cell = view.CorpseCells[i];
                var corpse = ReplayView(fineCorpsePool, i, "ConfirmedFineCorpseCell", 4);
                corpse.sprite = sprite;
                corpse.color = policy.ReplayCasualtyColor;
                corpse.transform.localScale = new Vector3(1f / FineProjection.Scale, 1f / FineProjection.Scale, 1);
                corpse.transform.localPosition = new Vector3((cell.X + .5f) / FineProjection.Scale, (cell.Y + .5f) / FineProjection.Scale);
                corpse.gameObject.SetActive(true);
            }
        }

        private bool TryForegroundPosition(Gameplay.RunSimulation.RunStep step, out Vector2 position)
        {
            if (!DungeonRunReplay.TryProject(step.Position, step.PositionSpace, step.RoomId, floor, production.Catalog, out position)) return false;
            var tile = new Vector3Int(Mathf.FloorToInt(position.x), Mathf.FloorToInt(position.y), 0);
            return rooms.HasTile(tile) || corridors.HasTile(tile) || fixedStructures.HasTile(tile);
        }
    }
}
