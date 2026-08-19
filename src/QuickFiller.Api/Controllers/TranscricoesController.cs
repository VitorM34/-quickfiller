using Microsoft.AspNetCore.Mvc;
using QuickFiller.Application.Abstractions;
using QuickFiller.Application.Contracts.Http;
using QuickFiller.Application.UseCases;

namespace QuickFiller.Api.Controllers;

[ApiController]
[Route("api/transcricoes")]
public sealed class TranscricoesController : ControllerBase
{
    private readonly SubmitTranscription _submit;
    private readonly GetTranscription _get;
    private readonly UpdateTranscription _update;
    private readonly ExportTranscriptionSpreadsheet _exportSpreadsheet;

    public TranscricoesController(
        SubmitTranscription submit,
        GetTranscription get,
        UpdateTranscription update,
        ExportTranscriptionSpreadsheet exportSpreadsheet)
    {
        _submit = submit;
        _get = get;
        _update = update;
        _exportSpreadsheet = exportSpreadsheet;
    }

    [HttpPost]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(SubmitTranscriptionResponse), StatusCodes.Status202Accepted)]
    [RequestSizeLimit(25 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 25 * 1024 * 1024)]
    public async Task<IActionResult> Submit(
        IFormFile? arquivo,
        [FromForm] string? tipo,
        CancellationToken cancellationToken)
    {
        if (arquivo is null || arquivo.Length == 0)
        {
            return BadRequest(new { erro = "arquivo is required." });
        }

        await using var stream = arquivo.OpenReadStream();
        var result = await _submit.ExecuteAsync(stream, tipo, cancellationToken);
        if (!result.Success)
        {
            return BadRequest(new { erro = result.Error });
        }

        return Accepted(
            $"/api/transcricoes/{result.Id}",
            new SubmitTranscriptionResponse(result.Id!));
    }

    [HttpGet("{id}")]
    [ProducesResponseType(typeof(TranscriptionResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(string id, CancellationToken cancellationToken)
    {
        var response = await _get.ExecuteAsync(id, cancellationToken);
        return response is null ? NotFound() : Ok(response);
    }

    [HttpPut("{id}")]
    [ProducesResponseType(typeof(TranscriptionResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(
        string id,
        [FromBody] UpdateTranscriptionRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _update.ExecuteAsync(id, request.Value, cancellationToken);
        return result.Status switch
        {
            UpdateTranscriptionStatus.NotFound => NotFound(),
            UpdateTranscriptionStatus.Conflict => Conflict(new { erro = "Transcription is not ready to edit." }),
            UpdateTranscriptionStatus.Updated => Ok(result.Response),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    [HttpGet("{id}/planilha")]
    public async Task<IActionResult> Planilha(
        string id,
        [FromQuery] string? formato,
        CancellationToken cancellationToken)
    {
        if (!TryParseFormato(formato, out var parsedFormato))
        {
            return BadRequest(new { erro = "formato must be 'xlsx', 'csv' or 'json'." });
        }

        var result = await _exportSpreadsheet.ExecuteAsync(id, parsedFormato, cancellationToken);
        switch (result.Status)
        {
            case ExportTranscriptionSpreadsheetStatus.NotFound:
                return NotFound();
            case ExportTranscriptionSpreadsheetStatus.Conflict:
                return Conflict(new { erro = "Transcription is not ready for export yet." });
            case ExportTranscriptionSpreadsheetStatus.Exported:
                var file = result.File!;
                return File(file.Content, file.ContentType, file.FileName);
            default:
                return StatusCode(StatusCodes.Status500InternalServerError);
        }
    }

    private static bool TryParseFormato(string? formato, out SpreadsheetFormat parsed)
    {
        switch ((formato ?? "xlsx").Trim().ToLowerInvariant())
        {
            case "xlsx":
                parsed = SpreadsheetFormat.Xlsx;
                return true;
            case "csv":
                parsed = SpreadsheetFormat.Csv;
                return true;
            case "json":
                parsed = SpreadsheetFormat.Json;
                return true;
            default:
                parsed = default;
                return false;
        }
    }
}
