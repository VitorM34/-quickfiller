using System.Text.Json;
using QuickFiller.Application.Abstractions;
using QuickFiller.Application.Contracts;
using QuickFiller.Application.Contracts.Payslip;
using QuickFiller.Application.Contracts.TimeCard;
using QuickFiller.Domain;

namespace QuickFiller.Infrastructure.Extraction;

public sealed class FakeDocumentExtractor : IDocumentExtractor
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = null
    };

    private readonly TimeSpan _delay;

    public FakeDocumentExtractor() : this(TimeSpan.FromMilliseconds(400))
    {
    }

    public FakeDocumentExtractor(TimeSpan delay)
    {
        _delay = delay;
    }

    public async Task<JsonElement> ExtractAsync(
        byte[] pdfBytes,
        DocumentKind kind,
        CancellationToken cancellationToken)
    {
        _ = pdfBytes;
        // Delay so GET can observe processando before the fake payload lands.
        if (_delay > TimeSpan.Zero)
        {
            await Task.Delay(_delay, cancellationToken);
        }

        object value = kind == DocumentKind.TimeCard ? FakeTimeCard() : FakePayslip();
        return JsonSerializer.SerializeToElement(value, JsonOptions);
    }

    private static TimeCardValue FakeTimeCard() => new(
    [
        new PageResult(
            1,
            [
                new Day(
                    "21/05/2019",
                    [
                        new Punch(TranscriptionContract.PunchIn, "08:25", "08:25"),
                        new Punch(TranscriptionContract.PunchOut, "18:25", "18:25")
                    ])
            ])
    ]);

    private static PayslipValue FakePayslip() => new(
    [
        new PageResultHolerite(
            1,
            "2020",
            "01",
            [new Field("0010", "Salário Base", "220,00", "2.389,77")],
            [new Base("Base INSS", "2.545,68")])
    ]);
}
