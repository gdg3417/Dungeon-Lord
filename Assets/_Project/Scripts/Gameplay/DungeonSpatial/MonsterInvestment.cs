using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    // Immutable record of mana actually paid. Historical records intentionally carry
    // no reliable amount; they are never eligible for a fabricated refund.
    internal sealed class MonsterInvestment
    {
        internal double? BaseMana { get; }
        internal int ProvenFromLevel { get; }
        internal IReadOnlyList<double> MarginalMana { get; }

        internal MonsterInvestment(double? baseMana, int provenFromLevel, IEnumerable<double> marginalMana)
        {
            BaseMana = baseMana;
            ProvenFromLevel = provenFromLevel;
            MarginalMana = marginalMana == null ? null : Array.AsReadOnly(marginalMana.ToArray());
        }

        internal static MonsterInvestment Historical() => new MonsterInvestment(null, 1, Array.Empty<double>());

        internal bool Valid(int level) => TryPaidAmounts(level, out _, out _);

        internal bool PaymentsWithin(double maximum) => (!BaseMana.HasValue || BaseMana.Value <= maximum) &&
            MarginalMana.All(payment => payment <= maximum);

        internal bool TryPaidAmounts(int level, out decimal acquisition, out decimal progression)
        {
            acquisition = 0; progression = 0;
            // Supported predecessors owned only Level 1 monsters. An unknown base
            // payment never excuses a missing permanent progression payment.
            if (level < 1 || ProvenFromLevel != 1 || MarginalMana == null ||
                MarginalMana.Count != level - 1 ||
                BaseMana.HasValue && !TryAmount(BaseMana.Value, out acquisition))
                return false;
            try
            {
                foreach (double payment in MarginalMana)
                {
                    if (!TryAmount(payment, out decimal amount) || amount == 0) return false;
                    progression += amount;
                }
                return acquisition + progression >= 0;
            }
            catch (OverflowException) { return false; }
        }

        internal static bool TryAmount(double value, out decimal amount)
        {
            amount = 0;
            return double.IsFinite(value) && decimal.TryParse(SaveNumber.Write(value), NumberStyles.Float,
                CultureInfo.InvariantCulture, out amount) && amount >= 0 &&
                SaveNumber.TryRead(amount.ToString(CultureInfo.InvariantCulture), out double again) && again == value &&
                (value != 0 || BitConverter.DoubleToInt64Bits(value) == 0);
        }
    }
}
