using System.Globalization;

namespace QuickFiller.Domain;

public readonly record struct BrazilianDate(int Day, int Month, int Year, bool IsValid)
{
    public static BrazilianDate Parse(string dateRaw)
    {
        ArgumentNullException.ThrowIfNull(dateRaw);

        var parts = dateRaw.Split('/');
        if (parts.Length != 3
            || !TryParseComponent(parts[0], out var day)
            || !TryParseComponent(parts[1], out var month)
            || !TryParseComponent(parts[2], out var year))
        {
            return new BrazilianDate(-1, -1, -1, IsValid: false);
        }

        return new BrazilianDate(day, month, year, IsRealCalendarDate(day, month, year));
    }

    private static bool TryParseComponent(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    private static bool IsRealCalendarDate(int day, int month, int year)
    {
        if (month is < 1 or > 12 || day < 1 || year < 1)
        {
            return false;
        }

        return day <= DateTime.DaysInMonth(year, month);
    }
}
