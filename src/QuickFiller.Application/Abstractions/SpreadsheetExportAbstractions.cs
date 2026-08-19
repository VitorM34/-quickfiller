using System.Text.Json;
using QuickFiller.Domain;

namespace QuickFiller.Application.Abstractions;

public enum SpreadsheetFormat
{
    Xlsx,
    Csv,
    Json
}

public sealed record SpreadsheetExportResult(byte[] Content, string ContentType, string FileName);

/// <summary>Gera a planilha a partir do valor transcrito já revisado.</summary>
public interface ISpreadsheetExportService
{
    SpreadsheetExportResult Export(DocumentKind kind, JsonElement value, SpreadsheetFormat format);
}
