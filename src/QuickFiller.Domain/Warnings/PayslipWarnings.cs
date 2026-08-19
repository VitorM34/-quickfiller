namespace QuickFiller.Domain.Warnings;

public static class PayslipWarnings
{
    public static bool IsPageEmpty(int fieldsCount, int basesCount) =>
        fieldsCount == 0 && basesCount == 0;

    public static bool IsMonthOutOfSequence(MonthCompetency? previousValid, MonthCompetency current)
    {
        if (!current.IsValid || previousValid is null)
        {
            return false;
        }

        var previous = previousValid.Value;
        if (current.Year == previous.Year && current.Month == previous.Month)
        {
            return false;
        }

        var expected = previous.NextExpected();
        return current.Year != expected.Year || current.Month != expected.Month;
    }

    /// <summary>Qualquer "?" (caractere ilegível na extração) em qualquer coluna destaca a linha.</summary>
    public static bool HasUncertainty(IEnumerable<string> rawValues) =>
        rawValues.Any(v => v.Contains('?'));
}
