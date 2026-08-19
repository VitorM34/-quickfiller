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

    /// <summary>
    /// "Nunca invente um valor": qualquer "?" (marcado por caractere no momento da extracao)
    /// em qualquer coluna da pagina precisa destacar a linha pro usuario revisar.
    /// </summary>
    public static bool HasUncertainty(IEnumerable<string> rawValues) =>
        rawValues.Any(v => v.Contains('?'));
}
