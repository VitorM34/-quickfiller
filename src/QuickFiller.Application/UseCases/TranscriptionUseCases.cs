using System.Text.Json;
using QuickFiller.Application.Abstractions;
using QuickFiller.Application.Contracts;
using QuickFiller.Application.Contracts.Http;
using QuickFiller.Application.Mapping;
using QuickFiller.Domain;

namespace QuickFiller.Application.UseCases;

public sealed class SubmitTranscription
{
    public const long MaxFileSizeBytes = 20 * 1024 * 1024;

    private static readonly byte[] PdfMagicBytes = "%PDF-"u8.ToArray();

    private readonly ITranscriptionStore _store;
    private readonly IProcessingQueue _queue;

    public SubmitTranscription(ITranscriptionStore store, IProcessingQueue queue)
    {
        _store = store;
        _queue = queue;
    }

    public async Task<SubmitTranscriptionResult> ExecuteAsync(
        Stream pdf,
        string? tipo,
        CancellationToken cancellationToken)
    {
        if (!TranscriptionMapping.TryParseTipo(tipo, out var kind))
        {
            return SubmitTranscriptionResult.Invalid(
                $"tipo deve ser '{TranscriptionContract.TipoCartaoPonto}' ou '{TranscriptionContract.TipoHolerite}'.");
        }

        using var buffer = new MemoryStream();
        await pdf.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length == 0)
        {
            return SubmitTranscriptionResult.Invalid("arquivo e obrigatorio.");
        }

        if (buffer.Length > MaxFileSizeBytes)
        {
            return SubmitTranscriptionResult.Invalid(
                $"arquivo excede o tamanho maximo permitido ({MaxFileSizeBytes / (1024 * 1024)}MB).");
        }

        var bytes = buffer.ToArray();
        if (!LooksLikePdf(bytes))
        {
            return SubmitTranscriptionResult.Invalid("arquivo enviado nao e um PDF valido.");
        }

        var id = Guid.NewGuid().ToString();
        var transcription = Transcription.Start(id, kind);
        await _store.SaveNewAsync(transcription, bytes, cancellationToken);
        await _queue.EnqueueAsync(id, cancellationToken);
        return SubmitTranscriptionResult.Accepted(id);
    }

    private static bool LooksLikePdf(byte[] bytes)
    {
        if (bytes.Length < PdfMagicBytes.Length)
        {
            return false;
        }

        for (var i = 0; i < PdfMagicBytes.Length; i++)
        {
            if (bytes[i] != PdfMagicBytes[i])
            {
                return false;
            }
        }

        return true;
    }
}

public sealed record SubmitTranscriptionResult(bool Success, string? Id, string? Error)
{
    public static SubmitTranscriptionResult Accepted(string id) => new(true, id, null);
    public static SubmitTranscriptionResult Invalid(string error) => new(false, null, error);
}

public sealed class GetTranscription
{
    private readonly ITranscriptionStore _store;

    public GetTranscription(ITranscriptionStore store)
    {
        _store = store;
    }

    public async Task<TranscriptionResponse?> ExecuteAsync(string id, CancellationToken cancellationToken)
    {
        var transcription = await _store.GetAsync(id, cancellationToken);
        return transcription is null ? null : ToResponse(transcription);
    }

    internal static TranscriptionResponse ToResponse(Transcription transcription)
    {
        JsonElement? value = null;
        if (transcription.ValueJson is not null)
        {
            value = JsonSerializer.Deserialize<JsonElement>(transcription.ValueJson);
        }

        return new TranscriptionResponse(
            transcription.Id,
            TranscriptionMapping.ToTipo(transcription.Kind),
            TranscriptionMapping.ToStatus(transcription.Status),
            transcription.Error,
            value);
    }
}

public sealed class GetTranscriptionPdf
{
    private readonly ITranscriptionStore _store;

    public GetTranscriptionPdf(ITranscriptionStore store)
    {
        _store = store;
    }

    public Task<byte[]?> ExecuteAsync(string id, CancellationToken cancellationToken) =>
        _store.GetPdfAsync(id, cancellationToken);
}

// Reprocessa os bytes já guardados com outro tipo, sem exigir reenvio do arquivo.
public sealed class ChangeTranscriptionTipo
{
    private readonly ITranscriptionStore _store;
    private readonly IProcessingQueue _queue;

    public ChangeTranscriptionTipo(ITranscriptionStore store, IProcessingQueue queue)
    {
        _store = store;
        _queue = queue;
    }

    public async Task<ChangeTranscriptionTipoResult> ExecuteAsync(
        string id,
        string? tipo,
        CancellationToken cancellationToken)
    {
        if (!TranscriptionMapping.TryParseTipo(tipo, out var kind))
        {
            return ChangeTranscriptionTipoResult.Invalid(
                $"tipo deve ser '{TranscriptionContract.TipoCartaoPonto}' ou '{TranscriptionContract.TipoHolerite}'.");
        }

        var transcription = await _store.GetAsync(id, cancellationToken);
        if (transcription is null)
        {
            return ChangeTranscriptionTipoResult.NotFound();
        }

        var pdfBytes = await _store.GetPdfAsync(id, cancellationToken);
        if (pdfBytes is null)
        {
            return ChangeTranscriptionTipoResult.NotFound();
        }

        var restarted = transcription.Restart(kind);
        await _store.UpdateAsync(restarted, cancellationToken);
        await _queue.EnqueueAsync(id, cancellationToken);
        return ChangeTranscriptionTipoResult.Ok(GetTranscription.ToResponse(restarted));
    }
}

public sealed record ChangeTranscriptionTipoResult(
    ChangeTranscriptionTipoStatus Status,
    TranscriptionResponse? Response,
    string? Error)
{
    public static ChangeTranscriptionTipoResult NotFound() =>
        new(ChangeTranscriptionTipoStatus.NotFound, null, null);

    public static ChangeTranscriptionTipoResult Invalid(string error) =>
        new(ChangeTranscriptionTipoStatus.Invalid, null, error);

    public static ChangeTranscriptionTipoResult Ok(TranscriptionResponse response) =>
        new(ChangeTranscriptionTipoStatus.Updated, response, null);
}

public enum ChangeTranscriptionTipoStatus
{
    NotFound,
    Invalid,
    Updated
}

public sealed class UpdateTranscription
{
    private readonly ITranscriptionStore _store;

    public UpdateTranscription(ITranscriptionStore store)
    {
        _store = store;
    }

    public async Task<UpdateTranscriptionResult> ExecuteAsync(
        string id,
        JsonElement value,
        CancellationToken cancellationToken)
    {
        var transcription = await _store.GetAsync(id, cancellationToken);
        if (transcription is null)
        {
            return UpdateTranscriptionResult.NotFound();
        }

        if (transcription.Status != TranscriptionStatus.Completed)
        {
            return UpdateTranscriptionResult.Conflict();
        }

        var updated = transcription.ReplaceValue(value.GetRawText());
        await _store.UpdateAsync(updated, cancellationToken);
        return UpdateTranscriptionResult.Ok(GetTranscription.ToResponse(updated));
    }
}

public sealed record UpdateTranscriptionResult(
    UpdateTranscriptionStatus Status,
    TranscriptionResponse? Response)
{
    public static UpdateTranscriptionResult NotFound() => new(UpdateTranscriptionStatus.NotFound, null);
    public static UpdateTranscriptionResult Conflict() => new(UpdateTranscriptionStatus.Conflict, null);
    public static UpdateTranscriptionResult Ok(TranscriptionResponse response) =>
        new(UpdateTranscriptionStatus.Updated, response);
}

public enum UpdateTranscriptionStatus
{
    NotFound,
    Conflict,
    Updated
}

public sealed class ExportTranscriptionSpreadsheet
{
    private readonly ITranscriptionStore _store;
    private readonly ISpreadsheetExportService _export;

    public ExportTranscriptionSpreadsheet(ITranscriptionStore store, ISpreadsheetExportService export)
    {
        _store = store;
        _export = export;
    }

    public async Task<ExportTranscriptionSpreadsheetResult> ExecuteAsync(
        string id,
        SpreadsheetFormat format,
        CancellationToken cancellationToken)
    {
        var transcription = await _store.GetAsync(id, cancellationToken);
        if (transcription is null)
        {
            return ExportTranscriptionSpreadsheetResult.NotFound();
        }

        if (transcription.Status != TranscriptionStatus.Completed || transcription.ValueJson is null)
        {
            return ExportTranscriptionSpreadsheetResult.Conflict();
        }

        var value = JsonSerializer.Deserialize<JsonElement>(transcription.ValueJson);
        var file = _export.Export(transcription.Kind, value, format);
        return ExportTranscriptionSpreadsheetResult.Ok(file);
    }
}

public sealed record ExportTranscriptionSpreadsheetResult(
    ExportTranscriptionSpreadsheetStatus Status,
    SpreadsheetExportResult? File)
{
    public static ExportTranscriptionSpreadsheetResult NotFound() =>
        new(ExportTranscriptionSpreadsheetStatus.NotFound, null);

    public static ExportTranscriptionSpreadsheetResult Conflict() =>
        new(ExportTranscriptionSpreadsheetStatus.Conflict, null);

    public static ExportTranscriptionSpreadsheetResult Ok(SpreadsheetExportResult file) =>
        new(ExportTranscriptionSpreadsheetStatus.Exported, file);
}

public enum ExportTranscriptionSpreadsheetStatus
{
    NotFound,
    Conflict,
    Exported
}
