namespace QuickFiller.Domain.Warnings;

public static class TimeCardWarnings
{
    public static bool HasOddPunchCount(int punchCount) => punchCount % 2 != 0;

    public static bool IsDateOutOfSequence(BrazilianDate? previous, BrazilianDate current)
    {
        if (!current.IsValid)
        {
            return true;
        }

        if (previous is null || !previous.Value.IsValid)
        {
            return false;
        }

        return Ordinal(current) < Ordinal(previous.Value);
    }

    private static int Ordinal(BrazilianDate date) => date.Year * 10000 + date.Month * 100 + date.Day;

    /// <summary>Linha com "?" (caractere ilegível na extração) precisa ser destacada pro usuário revisar.</summary>
    public static bool HasUncertainty(string dateRaw, IEnumerable<string> timeRaws) =>
        dateRaw.Contains('?') || timeRaws.Any(t => t.Contains('?'));
}
