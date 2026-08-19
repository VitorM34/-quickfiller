using System.Text.RegularExpressions;
using QuickFiller.Application.Contracts;
using QuickFiller.Application.Contracts.TimeCard;

namespace QuickFiller.Infrastructure.Extraction.TimeCard.Ocr;

/// <summary>
/// Parser para o layout "Ponto Eletronico" (cabecalho "Mes/Ano", tabela com colunas
/// Dia | Entrada Saida | Intervalo 1 | Intervalo 2 | Intervalo 3 | ...), usado em
/// time-card-02.pdf. Esse PDF nao tem camada de texto real (glifos vetoriais — 0 caracteres
/// extraiveis via PdfPig), entao esse parser roda sobre o texto que sai do OCR
/// (<see cref="OcrToolchain"/>), nao sobre o PDF diretamente.
///
/// Diferente do SIPON (time-card-01), aqui "Entrada Saida" e o par (primeira batida do dia,
/// ultima batida do dia) e cada "Intervalo N" e uma pausa no meio — as colunas nao estao em
/// ordem cronologica na tabela. Em vez de tentar reconhecer cada coluna individualmente (fragil
/// contra ruido de OCR: tracos, pipes de grade reconhecidos como texto, "—" no lugar de "-"),
/// o parser extrai todos os tokens HH:MM da linha e ordena por horario — isso reconstroi a
/// ordem cronologica real (Entrada, Intervalo1-saida, Intervalo1-volta, ..., Saida) sem
/// depender da posicao de cada coluna.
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
