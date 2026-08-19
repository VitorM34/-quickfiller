using System.Text.Json;
using System.Text.RegularExpressions;
using QuickFiller.Application.Contracts.TimeCard;
using QuickFiller.Application.Contracts;
using QuickFiller.Domain;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace QuickFiller.Infrastructure.Extraction.TimeCard;

/// <summary>
/// Layout "SIPON" (time-card-01): tabela Dia/Semana/Jornada/Entrada/Saida/Ocorrencia/Qtde,
/// com Mes/Ano no cabecalho de cada pagina e dias que podem ocupar varias linhas fisicas.
/// </summary>
public sealed class SiponTimeCardExtractor
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = null };

    private static readonly Regex MonthYearPattern = new(
        @"Mes/Ano\s*:\s*(?<month>\d{1,2})\s*/\s*(?<year>\d{4})",
        RegexOptions.Compiled);

    private static readonly Regex DayLinePattern = new(
        @"^(?<day>\d{1,2})\s*-\s*(?<weekday>\S+)\s+(?<rest>.*)$",
        RegexOptions.Compiled);

    private static readonly Regex TimeTokenPattern = new(@"^\d{1,2}:\d{2}$", RegexOptions.Compiled);

    public JsonElement Extract(byte[] pdfBytes)
    {
        using var document = PdfDocument.Open(pdfBytes);

        var pages = new List<PageResult>();
        foreach (var page in document.GetPages())
        {
            var text = ContentOrderTextExtractor.GetText(page);
            pages.Add(ExtractPage(page.Number, text));
        }

        var value = new TimeCardValue(pages);
        return JsonSerializer.SerializeToElement(value, JsonOptions);
    }

    private static PageResult ExtractPage(int pageNumber, string text)
    {
        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

        int? month = null;
        int? year = null;
        var days = new List<MutableDay>();
        string? lastDayNumber = null;
        MutableDay? currentDay = null;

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
            string[] tokens;
            string? dayNumber;
            var hasPrefix = dayMatch.Success;

            if (hasPrefix)
            {
                dayNumber = dayMatch.Groups["day"].Value;
                tokens = dayMatch.Groups["rest"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            }
            else
            {
                if (currentDay is null)
                {
                    continue;
                }

                dayNumber = lastDayNumber;
                tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            }

            var index = 0;

            if (hasPrefix && index < tokens.Length && TimeTokenPattern.IsMatch(tokens[index]))
            {
                index++; // "Jornada": duracao esperada do turno, nao e uma batida.
            }

            if (dayNumber != lastDayNumber || currentDay is null)
            {
                if (month is null || year is null || dayNumber is null)
                {
                    continue;
                }

                currentDay = new MutableDay(BuildDateRaw(dayNumber, month.Value, year.Value));
                days.Add(currentDay);
                lastDayNumber = dayNumber;
            }

            var punchesTaken = 0;
            var kind = TranscriptionContract.PunchIn;
            while (index < tokens.Length && punchesTaken < 2 && TimeTokenPattern.IsMatch(tokens[index]))
            {
                currentDay.Punches.Add(new Punch(kind, tokens[index], tokens[index]));
                kind = kind == TranscriptionContract.PunchIn ? TranscriptionContract.PunchOut : TranscriptionContract.PunchIn;
                punchesTaken++;
                index++;
            }
        }

        return new PageResult(pageNumber, days.Select(d => new Day(d.DateRaw, d.Punches)).ToList());
    }

    private static string BuildDateRaw(string dayNumber, int month, int year) =>
        $"{int.Parse(dayNumber):D2}/{month:D2}/{year:D4}";

    private sealed class MutableDay(string dateRaw)
    {
        public string DateRaw { get; } = dateRaw;
        public List<Punch> Punches { get; } = [];
    }
}
