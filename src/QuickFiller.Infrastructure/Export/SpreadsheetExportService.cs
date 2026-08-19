using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using QuickFiller.Application.Abstractions;
using QuickFiller.Application.Contracts;
using QuickFiller.Application.Contracts.Payslip;
using QuickFiller.Application.Contracts.TimeCard;
using QuickFiller.Domain;
using QuickFiller.Domain.Warnings;

namespace QuickFiller.Infrastructure.Export;

/// <summary>
/// Gera a planilha final (GET /api/transcricoes/:id/planilha) a partir do valor ja corrigido
/// pelo usuario. Colunas e cores seguem o contrato literal do desafio: cabecalho #173772,
/// aviso leve (avulso/incerto) em amarelo #FFF3CD, aviso grave (fora de sequencia) em vermelho
/// #F8D7DA com borda esquerda #DC3545 - vermelho tem prioridade sobre amarelo quando os dois
/// se aplicam na mesma linha.
/// </summary>
public sealed class SpreadsheetExportService : ISpreadsheetExportService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = null };

    private static readonly XLColor HeaderFill = XLColor.FromHtml("#173772");
    private static readonly XLColor YellowFill = XLColor.FromHtml("#FFF3CD");
    private static readonly XLColor RedFill = XLColor.FromHtml("#F8D7DA");
    private static readonly XLColor RedBorder = XLColor.FromHtml("#DC3545");

    public SpreadsheetExportResult Export(DocumentKind kind, JsonElement value, SpreadsheetFormat format)
    {
        var sheet = kind == DocumentKind.TimeCard
            ? BuildTimeCardSheet(value)
            : BuildPayslipSheet(value);

        var fileNameBase = kind == DocumentKind.TimeCard ? "cartao-ponto" : "holerite";

        return format switch
        {
            SpreadsheetFormat.Xlsx => ToXlsx(sheet, fileNameBase),
            SpreadsheetFormat.Csv => ToCsv(sheet, fileNameBase),
            SpreadsheetFormat.Json => ToJson(sheet, fileNameBase),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, null)
        };
    }

    // ---- montagem das linhas (regras de negocio vem de QuickFiller.Domain.Warnings) ----

    private static ExportSheet BuildTimeCardSheet(JsonElement value)
    {
        var timeCard = JsonSerializer.Deserialize<TimeCardValue>(value.GetRawText(), JsonOptions)
            ?? new TimeCardValue([]);

        var allDays = timeCard.Pages.SelectMany(p => p.Days).ToList();
        var maxEntradas = allDays.Max(d => d.Punches.Count(p => p.Kind == TranscriptionContract.PunchIn), 0);
        var maxSaidas = allDays.Max(d => d.Punches.Count(p => p.Kind == TranscriptionContract.PunchOut), 0);
        // Pares Entrada/Saida seguem o dia com mais batidas, pra nao truncar nenhum valor real.
        var maxPunches = allDays.Max(d => d.Punches.Count, 0);
        var maxPairs = new[] { maxEntradas, maxSaidas, (maxPunches + 1) / 2 }.Max();

        // Contrato literal: "Data, seguida de Entrada 1, Saida 1, Entrada 2, Saida 2, ...
        // alternando" - colunas intercaladas por par, nao agrupadas por tipo.
        var headers = new List<string> { "Data" };
        for (var i = 1; i <= maxPairs; i++)
        {
            headers.Add($"Entrada {i}");
            headers.Add($"Saída {i}");
        }

        headers.Add("Avisos");

        var rows = new List<ExportRow>();
        BrazilianDate? previous = null;
        foreach (var day in allDays)
        {
            var current = BrazilianDate.Parse(day.DateRaw);
            var odd = TimeCardWarnings.HasOddPunchCount(day.Punches.Count);
            var outOfSequence = TimeCardWarnings.IsDateOutOfSequence(previous, current);
            var uncertain = TimeCardWarnings.HasUncertainty(day.DateRaw, day.Punches.Select(p => p.TimeRaw));
            if (current.IsValid)
            {
                previous = current;
            }

            var entradas = new string[maxPairs];
            var saidas = new string[maxPairs];
            var nextEntrada = 0;
            var nextSaida = 0;
            foreach (var punch in day.Punches)
            {
                if (punch.Kind == TranscriptionContract.PunchIn && nextEntrada < maxPairs)
                {
                    entradas[nextEntrada++] = punch.TimeRaw;
                }
                else if (punch.Kind == TranscriptionContract.PunchOut && nextSaida < maxPairs)
                {
                    saidas[nextSaida++] = punch.TimeRaw;
                }
            }

            var warnings = new List<string>();
            if (odd) warnings.Add("batidas ímpares");
            if (outOfSequence) warnings.Add("data fora de sequência");
            if (uncertain) warnings.Add("valor incerto (contém ?)");

            var values = new List<string> { day.DateRaw };
            for (var i = 0; i < maxPairs; i++)
            {
                values.Add(entradas[i] ?? string.Empty);
                values.Add(saidas[i] ?? string.Empty);
            }

            values.Add(string.Join(" | ", warnings));

            rows.Add(new ExportRow(values, warnings, Severity(outOfSequence, odd || uncertain)));
        }

        return new ExportSheet("Cartão de Ponto", headers, rows);
    }

    private static ExportSheet BuildPayslipSheet(JsonElement value)
    {
        var payslip = JsonSerializer.Deserialize<PayslipValue>(value.GetRawText(), JsonOptions)
            ?? new PayslipValue([]);

        var codeOrder = new List<string>();
        var codeLabels = new Dictionary<string, string>();
        var baseOrder = new List<string>();
        foreach (var page in payslip.Pages)
        {
            foreach (var field in page.Fields)
            {
                if (codeLabels.TryAdd(field.Code, field.Label))
                {
                    codeOrder.Add(field.Code);
                }
            }

            foreach (var b in page.Bases)
            {
                if (!baseOrder.Contains(b.Label))
                {
                    baseOrder.Add(b.Label);
                }
            }
        }

        var headers = new List<string> { "Pág.", "Mês", "Ano" };
        headers.AddRange(codeOrder.Select(c => codeLabels[c]));
        headers.AddRange(baseOrder);
        headers.Add("Avisos");

        var rows = new List<ExportRow>();
        MonthCompetency? previous = null;
        foreach (var page in payslip.Pages)
        {
            var competency = MonthCompetency.Parse(page.Year, page.Month);
            var empty = PayslipWarnings.IsPageEmpty(page.Fields.Count, page.Bases.Count);
            var outOfSequence = PayslipWarnings.IsMonthOutOfSequence(previous, competency);

            var rawValues = new List<string> { page.Year, page.Month };
            rawValues.AddRange(page.Fields.Select(f => f.Value));
            rawValues.AddRange(page.Bases.Select(b => b.Value));
            var uncertain = PayslipWarnings.HasUncertainty(rawValues);

            if (competency.IsValid)
            {
                previous = competency;
            }

            var fieldValues = codeOrder.ToDictionary(c => c, _ => string.Empty);
            foreach (var field in page.Fields)
            {
                fieldValues[field.Code] = field.Value;
            }

            var baseValues = baseOrder.ToDictionary(l => l, _ => string.Empty);
            foreach (var b in page.Bases)
            {
                baseValues[b.Label] = b.Value;
            }

            var warnings = new List<string>();
            if (empty) warnings.Add("página vazia");
            if (outOfSequence) warnings.Add("mês fora de sequência");
            if (uncertain) warnings.Add("valor incerto (contém ?)");

            var values = new List<string> { page.Page.ToString(), page.Month, page.Year };
            values.AddRange(codeOrder.Select(c => fieldValues[c]));
            values.AddRange(baseOrder.Select(l => baseValues[l]));
            values.Add(string.Join(" | ", warnings));

            rows.Add(new ExportRow(values, warnings, Severity(outOfSequence, empty || uncertain)));
        }

        return new ExportSheet("Holerite", headers, rows);
    }

    private static RowSeverity Severity(bool isRed, bool isYellow) =>
        isRed ? RowSeverity.Red : isYellow ? RowSeverity.Yellow : RowSeverity.None;

    // ---- serializacao ----

    private static SpreadsheetExportResult ToXlsx(ExportSheet sheet, string fileNameBase)
    {
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add(sheet.Title);

        for (var c = 0; c < sheet.Headers.Count; c++)
        {
            var cell = ws.Cell(1, c + 1);
            cell.Value = sheet.Headers[c];
            cell.Style.Fill.BackgroundColor = HeaderFill;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Font.Bold = true;
        }

        for (var r = 0; r < sheet.Rows.Count; r++)
        {
            var row = sheet.Rows[r];
            var excelRow = r + 2;
            for (var c = 0; c < row.Values.Count; c++)
            {
                ws.Cell(excelRow, c + 1).Value = row.Values[c];
            }

            if (row.Severity == RowSeverity.None || row.Values.Count == 0)
            {
                continue;
            }

            var range = ws.Range(excelRow, 1, excelRow, row.Values.Count);
            if (row.Severity == RowSeverity.Red)
            {
                range.Style.Fill.BackgroundColor = RedFill;
                var firstCell = ws.Cell(excelRow, 1);
                firstCell.Style.Border.LeftBorder = XLBorderStyleValues.Thick;
                firstCell.Style.Border.LeftBorderColor = RedBorder;
            }
            else
            {
                range.Style.Fill.BackgroundColor = YellowFill;
            }
        }

        ws.Columns().AdjustToContents();
        ws.SheetView.FreezeRows(1);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new SpreadsheetExportResult(
            stream.ToArray(),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"{fileNameBase}.xlsx");
    }

    private static SpreadsheetExportResult ToCsv(ExportSheet sheet, string fileNameBase)
    {
        var sb = new StringBuilder();
        sb.Append(string.Join(',', sheet.Headers.Select(CsvEscape))).Append("\r\n");
        foreach (var row in sheet.Rows)
        {
            sb.Append(string.Join(',', row.Values.Select(CsvEscape))).Append("\r\n");
        }

        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetBytes(sb.ToString());
        return new SpreadsheetExportResult(bytes, "text/csv; charset=utf-8", $"{fileNameBase}.csv");
    }

    private static string CsvEscape(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        return value;
    }

    private static SpreadsheetExportResult ToJson(ExportSheet sheet, string fileNameBase)
    {
        var rows = sheet.Rows.Select(row =>
        {
            var obj = new Dictionary<string, object?>();
            for (var i = 0; i < sheet.Headers.Count; i++)
            {
                obj[sheet.Headers[i]] = row.Values[i];
            }

            obj["avisos"] = row.Warnings;
            obj["cor"] = row.Severity switch
            {
                RowSeverity.Red => "vermelho",
                RowSeverity.Yellow => "amarelo",
                _ => null
            };
            return obj;
        }).ToList();

        var json = JsonSerializer.Serialize(rows, new JsonSerializerOptions { WriteIndented = true });
        return new SpreadsheetExportResult(Encoding.UTF8.GetBytes(json), "application/json", $"{fileNameBase}.json");
    }

    private sealed record ExportSheet(string Title, IReadOnlyList<string> Headers, IReadOnlyList<ExportRow> Rows);

    private sealed record ExportRow(IReadOnlyList<string> Values, IReadOnlyList<string> Warnings, RowSeverity Severity);

    private enum RowSeverity
    {
        None,
        Yellow,
        Red
    }
}

internal static class EnumerableExtensions
{
    public static int Max<T>(this IEnumerable<T> source, Func<T, int> selector, int fallbackIfEmpty)
    {
        var any = false;
        var max = fallbackIfEmpty;
        foreach (var item in source)
        {
            var v = selector(item);
            if (!any || v > max)
            {
                max = v;
                any = true;
            }
        }

        return any ? max : fallbackIfEmpty;
    }
}
