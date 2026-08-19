using System.Text.Json;
using System.Text.RegularExpressions;
using QuickFiller.Application.Contracts.Payslip;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace QuickFiller.Infrastructure.Extraction.Payslip;

/// <summary>
/// Layout "Declaração Remuneração - Folha de Pagamento" (payroll-02): cada página pode ter
/// dois blocos com a mesma competência ("Folha de Pagamento: MÊS" e "... : ACERTO"). Os dois
/// viram entradas separadas em pages[] porque compartilham codigos de verba (ex: 875) com
/// valores diferentes - misturar num fields[] so quebraria a matriz da planilha.
/// </summary>
public sealed class DeclaracaoRemuneracaoPayslipExtractor
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = null };

    private static readonly Regex MonthYearPattern = new(
        @"Mês/Ano:\s*(?<month>\d{2})/(?<year>\d{4})",
        RegexOptions.Compiled);

    private static readonly Regex HeaderRowPattern = new(@"^Verba\s+Nome\b", RegexOptions.Compiled);

    private static readonly Regex FieldLinePattern = new(@"^(?<code>\d{3,4})\s+(?<rest>.+)$", RegexOptions.Compiled);

    private static readonly Regex MoneyTokenPattern = new(@"^-?\d{1,3}(\.\d{3})*,\d{2}$", RegexOptions.Compiled);

    private static readonly Regex BasesPairPattern = new(
        @"([\p{L}0-9 .()%ºª/]+?):\s*(-?\d{1,3}(?:\.\d{3})*,\d{2})",
        RegexOptions.Compiled);

    public JsonElement Extract(byte[] pdfBytes)
    {
        using var document = PdfDocument.Open(pdfBytes);

        var pages = new List<PageResultHolerite>();
        foreach (var page in document.GetPages())
        {
            var lines = BuildReadingOrderLines(page);
            ExtractPage(page.Number, lines, pages);
        }

        var value = new PayslipValue(pages);
        return JsonSerializer.SerializeToElement(value, JsonOptions);
    }

    /// <summary>
    /// payroll-02 tem layout multi-coluna onde a ordem do content stream do PDF nao segue a
    /// ordem visual (ContentOrderTextExtractor embaralha valor/label/codigo). Reconstruimos as
    /// linhas agrupando palavras por Y (linha visual) e ordenando por X (esquerda->direita),
    /// que reproduz a ordem de leitura correta.
    /// </summary>
    private static List<string> BuildReadingOrderLines(Page page)
    {
        return page.GetWords()
            .GroupBy(w => Math.Round(w.BoundingBox.Bottom, 0))
            .OrderByDescending(g => g.Key)
            .Select(g => string.Join(" ", g.OrderBy(w => w.BoundingBox.Left).Select(w => w.Text)))
            .ToList();
    }

    private static void ExtractPage(int pageNumber, List<string> lines, List<PageResultHolerite> pages)
    {
        string? year = null;
        string? month = null;
        var fields = new List<Field>();
        var bases = new List<Base>();

        void FinalizePending()
        {
            if (year is not null && month is not null && (fields.Count > 0 || bases.Count > 0))
            {
                pages.Add(new PageResultHolerite(pageNumber, year, month, fields, bases));
            }

            fields = [];
            bases = [];
        }

        foreach (var line in lines)
        {
            var monthYearMatch = MonthYearPattern.Match(line);
            if (monthYearMatch.Success)
            {
                FinalizePending();
                month = monthYearMatch.Groups["month"].Value;
                year = monthYearMatch.Groups["year"].Value;
                continue;
            }

            if (HeaderRowPattern.IsMatch(line))
            {
                continue;
            }

            var fieldMatch = FieldLinePattern.Match(line);
            if (fieldMatch.Success && year is not null)
            {
                var field = TryParseFieldLine(fieldMatch.Groups["code"].Value, fieldMatch.Groups["rest"].Value);
                if (field is not null)
                {
                    fields.Add(field);
                    continue;
                }
            }

            if (year is not null)
            {
                foreach (Match basesMatch in BasesPairPattern.Matches(line))
                {
                    bases.Add(new Base(basesMatch.Groups[1].Value.Trim(), basesMatch.Groups[2].Value));
                }
            }
        }

        FinalizePending();
    }

    private static Field? TryParseFieldLine(string code, string rest)
    {
        var tokens = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        var moneyTokens = new List<string>();
        var labelEnd = tokens.Length;
        while (labelEnd > 0 && MoneyTokenPattern.IsMatch(tokens[labelEnd - 1]))
        {
            moneyTokens.Insert(0, tokens[labelEnd - 1]);
            labelEnd--;
        }

        if (moneyTokens.Count == 0 || labelEnd == 0)
        {
            return null;
        }

        var label = string.Join(' ', tokens[..labelEnd]);
        var value = moneyTokens[^1];
        var reference = moneyTokens.Count > 1 ? moneyTokens[0] : string.Empty;

        return new Field(code, label, reference, value);
    }
}
