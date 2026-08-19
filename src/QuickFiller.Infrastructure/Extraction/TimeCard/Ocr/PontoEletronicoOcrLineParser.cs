using System.Text.RegularExpressions;
using QuickFiller.Application.Contracts;
using QuickFiller.Application.Contracts.TimeCard;

namespace QuickFiller.Infrastructure.Extraction.TimeCard.Ocr;

/// <summary>
/// Parser para o layout "Ponto Eletronico" (time-card-02.pdf, sem camada de texto real),
/// que roda sobre o texto do OCR (<see cref="OcrToolchain"/>). As colunas "Entrada Saida" e
/// "Intervalo N" nao estao em ordem cronologica na tabela, entao em vez de mapear cada coluna
/// o parser extrai todos os tokens HH:MM da linha e ordena por horario.
/// </summary>
public static class PontoEletronicoOcrLineParser
{
    private static readonly Regex MonthYearPattern = new(
        @"M[eê]s\s*/\s*Ano\s*:?\s*(?<month>\d{1,2})\s*/\s*(?<year>\d{4})",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex DayLinePattern = new(
        @"^\s*(?<day>\d{1,2})\s+(?<weekday>SEG|TER|QUA|QUI|SEX|SAB|DOM)\b(?<rest>.*)$",
        RegexOptions.Compiled);

    private static readonly Regex TimeTokenPattern = new(@"(?<h>\d{1,2}):(?<m>\d{2})", RegexOptions.Compiled);

    public static bool LooksLikeThisLayout(IReadOnlyList<string> lines) =>
        lines.Any(l => MonthYearPattern.IsMatch(l)) && lines.Any(l => DayLinePattern.IsMatch(l));

    public static PageResult? ParsePage(int pageNumber, string ocrText)
    {
        var lines = ocrText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (!LooksLikeThisLayout(lines))
        {
            return null;
        }

        int? month = null;
        int? year = null;
        var days = new List<Day>();

        foreach (var line in lines)
        {
            var monthYearMatch = MonthYearPattern.Match(line);
            if (monthYearMatch.Success)
            {
                month = int.Parse(monthYearMatch.Groups["month"].Value);
                year = int.Parse(monthYearMatch.Groups["year"].Value);
                continue;
            }

            var dayMatch = DayLinePattern.Match(line);
            if (!dayMatch.Success || month is null || year is null)
            {
                continue;
            }

            var dayNumber = int.Parse(dayMatch.Groups["day"].Value);
            var dateRaw = $"{dayNumber:D2}/{month.Value:D2}/{year.Value:D4}";

            var timeTokens = TimeTokenPattern.Matches(dayMatch.Groups["rest"].Value)
                .Select(m => (Raw: m.Value, Minutes: int.Parse(m.Groups["h"].Value) * 60 + int.Parse(m.Groups["m"].Value)))
                .OrderBy(t => t.Minutes)
                .ToList();

            var punches = new List<Punch>();
            var kind = TranscriptionContract.PunchIn;
            foreach (var token in timeTokens)
            {
                punches.Add(new Punch(kind, token.Raw, token.Raw));
                kind = kind == TranscriptionContract.PunchIn ? TranscriptionContract.PunchOut : TranscriptionContract.PunchIn;
            }

            days.Add(new Day(dateRaw, punches));
        }

        return new PageResult(pageNumber, days);
    }
}
