using System.Globalization;

namespace QuickFiller.Domain.Warnings;

public readonly record struct MonthCompetency(int Year, int Month, bool IsValid)
{
    public static MonthCompetency Parse(string year, string month)
    {
        ArgumentNullException.ThrowIfNull(year);
        ArgumentNullException.ThrowIfNull(month);

        if (!TryParseComponent(year, out var yearValue) || !TryParseComponent(month, out var monthValue))
        {
            return new MonthCompetency(-1, -1, IsValid: false);
        }

        var isValid = monthValue is >= 1 and <= 12 && yearValue >= 1;
        return new MonthCompetency(yearValue, monthValue, isValid);
    }

    public MonthCompetency NextExpected() =>
        Month == 12
            ? new MonthCompetency(Year + 1, 1, IsValid: true)
            : new MonthCompetency(Year, Month + 1, IsValid: true);

    private static bool TryParseComponent(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
}
