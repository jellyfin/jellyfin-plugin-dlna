using System.Globalization;
using Jellyfin.Plugin.Dlna.Didl;
using Xunit;

namespace Jellyfin.Plugin.Dlna.Tests;

public class DurationFormatterTests
{
    public static TheoryData<long, string, string> Cases
    {
        get
        {
            var data = new TheoryData<long, string, string>();
            var durations = new (long Ticks, string Expected)[]
            {
                (4299733330, "0:07:09.973"),
                (6215733330, "0:10:21.573"),
                (10880666670, "0:18:08.066"),
                (0, "0:00:00.000"),
                (10000000, "0:00:01.000"),
                (9999999, "0:00:00.999"),
                (900001234567, "25:00:00.123"),
                (3599999999999999, "99999:59:59.999"),
            };

            foreach (var culture in new[] { "en-GB", "fr-FR", "ar-SA" })
            {
                foreach (var (ticks, expected) in durations)
                {
                    data.Add(ticks, expected, culture);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void FormatTicks_UsesElapsedHoursAndMilliseconds(long ticks, string expected, string culture)
    {
        var previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            Assert.Equal(expected, DurationFormatter.FormatTicks(ticks));
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }
}
