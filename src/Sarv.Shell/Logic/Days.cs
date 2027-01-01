using System.Globalization;

namespace Sarv.Shell.Logic;

/// <summary>Days as people say them.</summary>
internal static class Days
{
    /// <param name="day">In the student's own time, as is <paramref name="now"/>.</param>
    public static string Name(DateTime day, DateTime now) => (now.Date - day.Date).Days switch
    {
        0 => Texts.Get(Text.Today),
        1 => Texts.Get(Text.Yesterday),
        _ => day.Year == now.Year ? day.ToString("d MMMM", CultureInfo.CurrentCulture) : WithYear(day),
    };

    /// <summary>For what is read on other days too.</summary>
    public static string WithYear(DateTime day) => day.ToString("d MMMM yyyy", CultureInfo.CurrentCulture);
}
