using System.Text.Json;
using QuickFiller.Application.Abstractions;
using QuickFiller.Domain;
using QuickFiller.Infrastructure.Extraction.Payslip;
using QuickFiller.Infrastructure.Extraction.TimeCard;
using QuickFiller.Infrastructure.Extraction.TimeCard.Ocr;

namespace QuickFiller.Infrastructure.Extraction;

/// <summary>
/// Escolhe o extrator real quando ja existe suporte pro layout. Para cartao de ponto, tenta
/// primeiro o texto direto (<see cref="SiponTimeCardExtractor"/>, rapido, layout SIPON); se
/// nenhuma pagina retornar dias (sinal de PDF sem camada de texto real), tenta o fallback OCR
/// (<see cref="OcrTimeCardExtractor"/>). Se nem OCR reconhecer o layout, ou os binarios de OCR
/// nao estiverem disponiveis no ambiente, mantem o resultado vazio honesto (pages/days vazios)
/// em vez de inventar dados — por isso o `_fallback` (FakeDocumentExtractor) nunca e chamado
/// hoje pelos dois DocumentKind existentes; so sobra pra um terceiro tipo hipotetico futuro.
/// </summary>
public sealed class CompositeDocumentExtractor : IDocumentExtractor
{
    private readonly SiponTimeCardExtractor _timeCardExtractor;
    private readonly OcrTimeCardExtractor _ocrTimeCardExtractor;
    private readonly DeclaracaoRemuneracaoPayslipExtractor _payslipExtractor;
    private readonly FakeDocumentExtractor _fallback;

    public CompositeDocumentExtractor(
        SiponTimeCardExtractor timeCardExtractor,
        OcrTimeCardExtractor ocrTimeCardExtractor,
        DeclaracaoRemuneracaoPayslipExtractor payslipExtractor,
        FakeDocumentExtractor fallback)
    {
        _timeCardExtractor = timeCardExtractor;
        _ocrTimeCardExtractor = ocrTimeCardExtractor;
        _payslipExtractor = payslipExtractor;
        _fallback = fallback;
    }

    public Task<JsonElement> ExtractAsync(byte[] pdfBytes, DocumentKind kind, CancellationToken cancellationToken)
    {
        if (kind == DocumentKind.TimeCard)
        {
            var direct = _timeCardExtractor.Extract(pdfBytes);
            if (HasAnyDay(direct))
            {
                return Task.FromResult(direct);
            }

            var ocrResult = _ocrTimeCardExtractor.TryExtract(pdfBytes);
            return Task.FromResult(ocrResult ?? direct);
        }

        if (kind == DocumentKind.Payslip)
        {
            return Task.FromResult(_payslipExtractor.Extract(pdfBytes));
        }

        return _fallback.ExtractAsync(pdfBytes, kind, cancellationToken);
    }

    private static bool HasAnyDay(JsonElement timeCardValue) =>
        timeCardValue.GetProperty("pages").EnumerateArray()
            .Any(page => page.GetProperty("days").GetArrayLength() > 0);
}
