using System;

namespace DungeonBuilder.M0
{
    public static class PlayerResearchStatusTextPresenter
    {
        internal const string AwaitingTickKey = "ui.research.awaiting_completion_tick";
        private const string TimedProgressKey = "ui.research.timed_progress";

        internal static long DisplayElapsedSeconds(ResearchProgressState progress, int unitsPerSecond,
            long durationSeconds, long? observedThrough)
        {
            long committed = (long)progress.ProgressUnits;
            if (!(observedThrough is long through) || progress.StartClosedThrough < 0 || through < progress.StartClosedThrough)
                return Math.Min(durationSeconds, committed / unitsPerSecond);

            long foreground = through - progress.StartClosedThrough;
            long offline = progress.UsesOfflineTiming
                ? progress.OfflineEligible100ns / (TimeSpan.TicksPerSecond / unitsPerSecond)
                : 0;
            long required = checked(durationSeconds * unitsPerSecond);
            long elapsed = Math.Min(foreground, required);
            elapsed += Math.Min(offline, required - elapsed);
            return Math.Min(durationSeconds, Math.Max(committed, elapsed) / unitsPerSecond);
        }

        internal static string PresentCountdown(long elapsed, long duration, Func<string, string> localize,
            IFormatProvider culture) => elapsed == duration ? localize(AwaitingTickKey) :
            string.Format(culture, localize(TimedProgressKey), elapsed, duration, duration - elapsed);

        public static string Present(
            string statusLocalizationKey,
            PlayerResearchAuthoritySummary authority,
            Func<string, string, string> localize,
            IFormatProvider culture = null)
        {
            string key = string.IsNullOrWhiteSpace(statusLocalizationKey)
                ? PlayerResearchActionHandler.BlockedInvalidKey
                : statusLocalizationKey;
            string localized = localize == null ? key : localize(key, key);
            if (key != PlayerResearchActionHandler.InProgressFormatKey || authority?.State != PlayerResearchAuthorityState.InProgress)
            {
                return localized;
            }

            if (authority.DurationSeconds is double duration && authority.RemainingSeconds is double remaining)
            {
                return string.Format(culture, localize?.Invoke(TimedProgressKey, TimedProgressKey) ?? TimedProgressKey,
                    Math.Floor(duration - remaining), duration, Math.Ceiling(remaining));
            }
            return string.Format(culture, localized, authority.ProgressUnits, authority.RequiredProgressUnits);
        }
    }
}
