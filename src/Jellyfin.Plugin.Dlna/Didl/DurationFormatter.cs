using System;
using System.Globalization;

namespace Jellyfin.Plugin.Dlna.Didl;

/// <summary>
/// Formats resource durations using the millisecond precision required by DLNA.
/// </summary>
internal static class DurationFormatter
{
    /// <summary>
    /// Formats a duration without the day component or seven-digit fraction of
    /// the standard TimeSpan constant format. DLNA res@duration uses elapsed
    /// hours and, when present, exactly three fractional-second digits.
    /// </summary>
    /// <param name="ticks">The duration in ticks.</param>
    /// <returns>The duration as H+:MM:SS.sss.</returns>
    internal static string FormatTicks(long ticks)
    {
        var duration = TimeSpan.FromTicks(ticks);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{(long)duration.TotalHours}:{duration.Minutes:00}:{duration.Seconds:00}.{duration.Milliseconds:000}");
    }
}
