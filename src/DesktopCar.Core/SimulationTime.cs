namespace DesktopCar.Core;

// A missing deadline is inactive/already due; a missing last occurrence is infinitely old.
internal static class SimulationTime
{
    internal static bool IsBefore(TimeSpan now, TimeSpan? deadline)
        => deadline.HasValue && now < deadline.Value;

    internal static bool IsDue(TimeSpan now, TimeSpan? deadline)
        => !deadline.HasValue || now >= deadline.Value;

    internal static TimeSpan Elapsed(TimeSpan now, TimeSpan? since)
        => since.HasValue ? now - since.Value : TimeSpan.MaxValue;

    internal static TimeSpan Remaining(TimeSpan? deadline, TimeSpan now)
        => deadline.HasValue && deadline.Value > now ? deadline.Value - now : TimeSpan.Zero;

    internal static TimeSpan AddSeconds(this TimeSpan time, double seconds)
        => time + TimeSpan.FromSeconds(seconds);

    internal static TimeSpan? AddSeconds(this TimeSpan? time, double seconds)
        => time.HasValue ? time.Value.AddSeconds(seconds) : null;

    internal static TimeSpan AddMilliseconds(this TimeSpan time, double milliseconds)
        => time + TimeSpan.FromMilliseconds(milliseconds);

    internal static TimeSpan AddMinutes(this TimeSpan time, double minutes)
        => time + TimeSpan.FromMinutes(minutes);
}
