using System.Text.Json;
using QuickFiller.Domain;

namespace QuickFiller.Application.Abstractions;

public interface ITranscriptionStore
{
    Task SaveNewAsync(Transcription transcription, byte[] pdfBytes, CancellationToken cancellationToken);
    Task<Transcription?> GetAsync(string id, CancellationToken cancellationToken);
    Task<byte[]?> GetPdfAsync(string id, CancellationToken cancellationToken);
    Task UpdateAsync(Transcription transcription, CancellationToken cancellationToken);
}

public interface IProcessingQueue
{
    ValueTask EnqueueAsync(string transcriptionId, CancellationToken cancellationToken);
    IAsyncEnumerable<string> ReadAllAsync(CancellationToken cancellationToken);
}

public interface IDocumentExtractor
{
    Task<JsonElement> ExtractAsync(byte[] pdfBytes, DocumentKind kind, CancellationToken cancellationToken);
}
