using QuickFiller.Application.Contracts;
using QuickFiller.Domain;

namespace QuickFiller.Application.Mapping;

public static class TranscriptionMapping
{
    public static bool TryParseTipo(string? tipo, out DocumentKind kind)
    {
        switch (tipo)
        {
            case TranscriptionContract.TipoCartaoPonto:
                kind = DocumentKind.TimeCard;
                return true;
            case TranscriptionContract.TipoHolerite:
                kind = DocumentKind.Payslip;
                return true;
            default:
                kind = default;
                return false;
        }
    }

    public static string ToTipo(DocumentKind kind) => kind switch
    {
        DocumentKind.TimeCard => TranscriptionContract.TipoCartaoPonto,
        DocumentKind.Payslip => TranscriptionContract.TipoHolerite,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static string ToStatus(TranscriptionStatus status) => status switch
    {
        TranscriptionStatus.Processing => TranscriptionContract.StatusProcessando,
        TranscriptionStatus.Completed => TranscriptionContract.StatusConcluido,
        TranscriptionStatus.Failed => TranscriptionContract.StatusErro,
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };
}
