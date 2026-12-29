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
            foreach (var defender in suppressedFineDefenders) { defender.enabled = true; if (figures.TryGetValue(defender, out var shown)) Draw(shown); }
            suppressedFineDefenders.Clear();
            fineBodies.Clear();
            finePartyBounds = null;
            foreach (var body in fineBodyPool)
            {
                body.gameObject.SetActive(false);
                if (figures.TryGetValue(body, out var gone)) Draw(gone);
            }
            foreach (var corpse in fineCorpsePool) corpse.gameObject.SetActive(false);
            if (view == null || floor == null || policy == null) { PlaceMonsterHealth(); PlaceActorHealth(); return; }

            string prefix = RunSimulationService.RunId(view.Sequence) + "/";
            var defenderViews = new Dictionary<string, SpriteRenderer>(StringComparer.Ordinal);
            for (int i = 0; i < identities.Count; i++)
                if (identities[i].CategoryId == CanonicalSpatialSaveContracts.MonsterCategoryId)
                    defenderViews.Add(prefix + identities[i].AssignmentId, pool[i]);

            int used = 0;
            var covered = new HashSet<FineCell>();
            foreach (var body in view.Fallen)
            {
                covered.UnionWith(body.Mask.At(body.Anchor));
                Present(body, defeated: true);
            }
            foreach (var actor in view.Actors)
            {
                if (actor.Body.Health <= 0) { Suppress(actor.Body.Id); continue; }
                var rendered = Present(actor.Body, defeated: false);
                fineBodies.Add(actor.Body.Id, rendered);
                if (!actor.Body.Adventurer) continue;
                var bounds = finePartyBounds ?? rendered.bounds;
                bounds.Encapsulate(rendered.bounds);
                finePartyBounds = bounds;
            }

            // Bodies whose pictures are known no longer. The ground stays harder to fight on there.
            int cells = 0;
            foreach (var cell in view.CorpseCells)
            {
                if (covered.Contains(cell)) continue;
                var corpse = ReplayView(fineCorpsePool, cells++, "ConfirmedFineCorpseCell", 4);
                corpse.sprite = sprite;
                corpse.color = policy.ReplayCasualtyColor;
                corpse.transform.localScale = new Vector3(1f / FineProjection.Scale, 1f / FineProjection.Scale, 1);
                corpse.transform.localPosition = new Vector3((cell.X + .5f) / FineProjection.Scale, (cell.Y + .5f) / FineProjection.Scale);
                corpse.gameObject.SetActive(true);
            }
            PlaceMonsterHealth();
            PlaceActorHealth();

            // The picture at the post is hidden while the party meets this monster.
            void Suppress(string id)
            {
                if (!defenderViews.TryGetValue(id, out var placed) || !placed.enabled) return;
                placed.enabled = false;
                suppressedFineDefenders.Add(placed);
                if (figures.TryGetValue(placed, out var figure)) Draw(figure);
            }

            SpriteRenderer Present(FineMotion.ActorDefinition body, bool defeated)
            {
                Suppress(body.Id);
                var rendered = ReplayView(fineBodyPool, used++, "ConfirmedFineActor", defeated ? 5 : 7);
                rendered.gameObject.SetActive(true);
                view.Figures.TryGetValue(body.Id, out var known);
                ShowActor(rendered, known.Kind, body.Adventurer, body, defeated);
                return rendered;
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
