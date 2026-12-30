using System;
using System.Collections.Generic;
using System.Linq;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.MvpDungeonPlacements;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    internal sealed class TrapRestorationRules
    {
        internal const string Invalid = "trap.restoration.invalid";
        private readonly Dictionary<string, (string Mode, long Cost)> rules = new Dictionary<string, (string, long)>(StringComparer.Ordinal);

        internal TrapRestorationRules(byte[] bytes, SpatialSerializedInputLimits limits)
        {
            var issues = new SpatialIssueCollector(limits.MaximumDiagnostics);
            if (!ContractJson.TryParse(bytes, limits, issues, out var root, allowWhitespace: true) ||
                !ContractJson.ValidateShape(root, new[] { "FormatVersion", "Apparatus" }, issues) ||
                !ContractJson.Int(root.Fields[0].Value, out int version) || version != 1 ||
                root.Fields[1].Value.Kind != ContractJsonKind.Array) throw new ArgumentException(Invalid);
            foreach (var row in root.Fields[1].Value.Items)
            {
                if (!ContractJson.ValidateShape(row, new[] { "OptionId", "Mode", "Cost" }, issues) ||
                    !ContractJson.String(row.Fields[0].Value, out string id) ||
                    !MvpDungeonPlacementIds.TryGetCategoryForOption(id, out string category) ||
                    category != MvpDungeonPlacementIds.TrapCategoryId ||
                    !ContractJson.String(row.Fields[1].Value, out string mode) ||
                    (mode != "mechanical_reset" && mode != "magical_recharge") ||
                    !RecoveryEpisode.TryInteger(row.Fields[2].Value, out long cost) || cost <= 0 ||
                    cost > ResearchTimingRule.MaximumExactUnits || !rules.TryAdd(id, (mode, cost))) throw new ArgumentException(Invalid);
            }
            foreach (string starting in new[] { MvpDungeonPlacementIds.SnareTrapOptionId,
                MvpDungeonPlacementIds.SpikeTrapOptionId, MvpDungeonPlacementIds.ChillingSigilOptionId })
                if (!rules.ContainsKey(starting)) throw new ArgumentException(Invalid);
        }

        internal TrapApparatusState Restore(TrapApparatusState state, DetachedCanonicalSpatialSaveState spatial,
            CorridorContentAuthority corridor, ISet<string> occupied, long reserve, double before, out double wallet) =>
            Restore(state, spatial, corridor, occupied, reserve, before, out wallet, out _);

        internal TrapApparatusState Restore(TrapApparatusState state, DetachedCanonicalSpatialSaveState spatial,
            CorridorContentAuthority corridor, ISet<string> occupied, long reserve, double before, out double wallet, out bool pending, int discountPercent = 0)
        {
            wallet = before;
            pending = false;
            if (state == null || occupied == null || reserve < 0 || !StructuralEconomySnapshot.Nonnegative(before))
                throw new ArgumentException(Invalid);
            var vacant = spatial.Floors.Where(floor => floor.ActivationState == FloorActivationState.Active &&
                !occupied.Contains(floor.FloorInstanceId)).ToDictionary(floor => floor.FloorInstanceId, floor => floor.FloorIndex);
            foreach (var trap in TrapApparatusState.Deployed(spatial, corridor)
                .Where(trap => vacant.ContainsKey(trap.FloorId) && !state.IsReady(trap.AssignmentId))
                .OrderBy(trap => vacant[trap.FloorId]).ThenBy(trap => trap.AssignmentId, StringComparer.Ordinal))
            {
                if (!rules.TryGetValue(trap.OptionId, out var rule)) throw new ArgumentException(Invalid);
                double cost = RestorationTerms.Cost(rule.Cost, discountPercent);
                if (wallet - reserve < cost || wallet - cost < reserve)
                {
                    pending = true;
                    continue;
                }
                double next = wallet - cost;
                if (next < reserve || discountPercent == 0 && wallet - next != cost) throw new InvalidOperationException(Invalid);
                wallet = next;
                state = state.SetReady(trap.AssignmentId, true);
            }
            return state;
        }

        internal bool TryRule(string option, out (string Mode, long Cost) rule) => rules.TryGetValue(option, out rule);
    }
}
