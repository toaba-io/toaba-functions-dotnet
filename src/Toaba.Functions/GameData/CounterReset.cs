using System;
using System.Globalization;
using System.Text.Json;

namespace Toaba
{
    // A counter's reset: every Every units counted from Anchor on the app's clock, a unit being Ticks long, or a month when Ticks is 0.
    internal sealed record CounterReset(long Ticks, int Every, DateTime Anchor)
    {
        /// <summary>The reset a manifest gives a counter, or null when this version can't read it.</summary>
        public static CounterReset? Read(JsonElement reset) =>
            reset.ValueKind == JsonValueKind.Object
            && reset.TryGetProperty("unit", out var unit) && unit.ValueKind == JsonValueKind.String
            && UnitTicks(unit.GetString()) is { } ticks
            && reset.TryGetProperty("every", out var every) && every.ValueKind == JsonValueKind.Number && every.TryGetInt32(out var count) && count >= 1
            && reset.TryGetProperty("anchor", out var anchor) && anchor.ValueKind == JsonValueKind.String
            && DateTime.TryParseExact(anchor.GetString(), "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
                ? new CounterReset(ticks, count, start)
                : null;

        /// <summary>
        /// The first boundary strictly after <paramref name="time"/> on the clock that is UTC plus <paramref name="offset"/>,
        /// or null when it is beyond the calendar.
        /// </summary>
        public DateTimeOffset? ExpireTime(DateTimeOffset time, TimeSpan offset)
        {
            try
            {
                var now = time.ToOffset(offset).DateTime;
                var units = Ticks == 0 ? (now.Year - Anchor.Year) * 12L + now.Month - Anchor.Month : (now - Anchor).Ticks / Ticks;
                var n = units / Every * Every;
                var at = At(n);
                return new DateTimeOffset(at > now ? at : At(n + Every), offset).ToUniversalTime();
            }
            catch (Exception error) when (error is ArgumentOutOfRangeException or OverflowException)
            {
                return null;
            }
        }

        static long? UnitTicks(string? unit) => unit switch
        {
            "minute" => TimeSpan.TicksPerMinute,
            "hour" => TimeSpan.TicksPerHour,
            "day" => TimeSpan.TicksPerDay,
            "month" => 0,
            _ => null,
        };

        // Months from the anchor each time, so an anchor on the 31st falls on the last day of shorter months without drifting.
        DateTime At(long n) => Ticks == 0 ? Anchor.AddMonths(checked((int)n)) : Anchor.AddTicks(checked(n * Ticks));
    }
}
