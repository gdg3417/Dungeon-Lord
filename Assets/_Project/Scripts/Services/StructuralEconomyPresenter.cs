using System;
using System.Globalization;
using DungeonBuilder.M0.Economy;
using DungeonBuilder.M0.Gameplay.DungeonSpatial;

namespace DungeonBuilder.M0
{
    public static class StructuralEconomyPresenter
    {
        public const double WholeBalancePassiveManaPerHourThreshold =
            PlayerManaPresentationFormatter.WholeBalancePassiveManaPerHourThreshold;

        public static string FormatTransactionAmount(double value) =>
            PlayerManaPresentationFormatter.FormatDiscreteAmount(value,
                CultureInfo.InvariantCulture);

        public static string FormatBalance(double value, double passiveManaPerHour,
            bool hasFractionalTransaction)
        {
            return hasFractionalTransaction
                ? FormatTransactionAmount(value)
                : PlayerManaPresentationFormatter.FormatLiveBalance(value, passiveManaPerHour,
                    CultureInfo.InvariantCulture);
        }

        public static string Present(StructuralEconomyPreview preview, Func<string, string> text,
            double passiveManaPerHour = double.NaN)
        {
            if (preview == null || (preview.Reason != null && preview.Reason != StructuralEconomyService.InsufficientReason && preview.Reason != MonsterRecoveryRules.Insufficient))
                return text(StructuralEconomyService.InvalidReason);
            if (preview.UsesNetSettlement)
            {
                string trapRefund = preview.TrapRetirementCredit > 0 ? "\n" + string.Format(CultureInfo.InvariantCulture,
                    text("ui.dungeon.trap.refund"), FormatTransactionAmount(preview.TrapRetirementCredit)) : string.Empty;
                return string.Format(CultureInfo.InvariantCulture, text("ui.dungeon.route.settlement"),
                    FormatTransactionAmount(preview.GrossCost), FormatTransactionAmount(preview.ReusedInvestment),
                    FormatTransactionAmount(preview.CreditedRefund), FormatTransactionAmount(preview.Refund - preview.CreditedRefund),
                    FormatTransactionAmount(preview.Cost - preview.CreditedRefund), FormatTransactionAmount(preview.ResultingMana),
                    FormatTransactionAmount(preview.RequiredReserveAfter),
                    FormatTransactionAmount(preview.RetainedInvestment), FormatTransactionAmount(preview.Cost),
                    FormatTransactionAmount(preview.RefundBasis), FormatTransactionAmount(preview.ForfeitedInvestment)) + trapRefund + "\n" +
                    text(preview.IsAffordable ? "ui.structural.economy.affordable" : preview.Reason);
            }
            bool hasFractionalTransaction = HasMeaningfulFraction(preview.BaseCost) ||
                HasMeaningfulFraction(preview.Cost) || HasMeaningfulFraction(preview.RefundBasis) ||
                HasMeaningfulFraction(preview.Refund) || HasMeaningfulFraction(preview.CreditedRefund);
            bool removal = preview.Operation == StructuralEditOperation.Deletion ||
                preview.Operation == StructuralEditOperation.OptionalBranchRemoval;
            string amount = removal
                ? string.Format(CultureInfo.InvariantCulture, text("ui.structural.economy.refund"),
                    FormatTransactionAmount(preview.RefundBasis), FormatTransactionAmount(preview.Refund),
                    FormatTransactionAmount(preview.CreditedRefund))
                : string.Format(CultureInfo.InvariantCulture, text("ui.structural.economy.cost"),
                    FormatTransactionAmount(preview.BaseCost), FormatTransactionAmount(preview.Cost));
            if (!removal && preview.ContentAcquisitions > 0)
                amount = string.Format(CultureInfo.InvariantCulture, text("ui.dungeon.content.transaction"),
                    FormatTransactionAmount(preview.Cost), FormatTransactionAmount(preview.Cost - preview.ContentAcquisitionCost),
                    FormatTransactionAmount(preview.ContentAcquisitionCost));
            if (!removal && preview.RefundBasis > 0)
                amount += "\n" + string.Format(CultureInfo.InvariantCulture, text("ui.structural.economy.refund"),
                    FormatTransactionAmount(preview.RefundBasis), FormatTransactionAmount(preview.Refund),
                    FormatTransactionAmount(preview.CreditedRefund));
            return amount + "\n" + string.Format(CultureInfo.InvariantCulture,
                text("ui.structural.economy.balance"),
                FormatBalance(preview.CurrentMana, passiveManaPerHour, hasFractionalTransaction),
                FormatBalance(preview.ResultingMana, passiveManaPerHour, hasFractionalTransaction)) + "\n" +
                text(preview.IsAffordable ? "ui.structural.economy.affordable" : preview.Reason);
        }

        private static bool HasMeaningfulFraction(double value) =>
            Math.Abs(value - Math.Round(value)) > 0.000000001d;
    }
}
