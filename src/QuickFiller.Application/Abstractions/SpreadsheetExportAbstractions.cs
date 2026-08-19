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

/// <summary>
/// Gera a planilha (com as correcoes ja aplicadas) a partir do valor transcrito. Formato de
/// arquivo (.xlsx/.csv/.json) e um detalhe de apresentacao; quem decide colunas/avisos/cores
/// e a camada de dominio (QuickFiller.Domain.Warnings), nao esta classe.
/// </summary>
public interface ISpreadsheetExportService
{
    SpreadsheetExportResult Export(DocumentKind kind, JsonElement value, SpreadsheetFormat format);
}
