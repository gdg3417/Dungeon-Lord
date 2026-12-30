using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DungeonBuilder.M0.Gameplay.DungeonSpatial
{
    /// <summary>What was paid to give a monster one class.</summary>
    internal readonly struct ProfilePayment
    {
        internal readonly string Id;
        internal readonly double Mana;
        internal ProfilePayment(string id, double mana) { Id = id; Mana = mana; }
    }

    // Immutable record of mana actually paid. Historical records intentionally carry
    // no reliable amount; they are never eligible for a fabricated refund.
    internal sealed class MonsterInvestment
    {
        internal double? BaseMana { get; }
        internal int ProvenFromLevel { get; }
        internal IReadOnlyList<double> MarginalMana { get; }
        // Every class that was ever paid, by name, the one in use included.
        internal IReadOnlyList<ProfilePayment> Profiles { get; }

        internal MonsterInvestment(double? baseMana, int provenFromLevel, IEnumerable<double> marginalMana,
            IEnumerable<ProfilePayment> profiles = null)
        {
            Profiles = Array.AsReadOnly(profiles?.ToArray() ?? Array.Empty<ProfilePayment>());
            BaseMana = baseMana;
            ProvenFromLevel = provenFromLevel;
            MarginalMana = marginalMana == null ? null : Array.AsReadOnly(marginalMana.ToArray());
        }

        internal static MonsterInvestment Historical() => new MonsterInvestment(null, 1, Array.Empty<double>());

        internal bool Valid(int level) => TryPaidAmounts(level, out _, out _);

        internal bool PaymentsWithin(double maximum) => (!BaseMana.HasValue || BaseMana.Value <= maximum) &&
            MarginalMana.All(payment => payment <= maximum) && Profiles.All(profile => profile.Mana <= maximum);

        // `progression` is everything after the purchase: levels and classes.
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
                for (int i = 0; i < Profiles.Count; i++)
                {
                    if (string.IsNullOrWhiteSpace(Profiles[i].Id) || i > 0 && string.CompareOrdinal(Profiles[i - 1].Id, Profiles[i].Id) >= 0 ||
                        !TryAmount(Profiles[i].Mana, out decimal amount) || amount == 0) return false;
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
