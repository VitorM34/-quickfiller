namespace QuickFiller.Domain;

public sealed record Transcription(
    string Id,
    DocumentKind Kind,
    TranscriptionStatus Status,
    string? Error,
    string? ValueJson)
{
    public static Transcription Start(string id, DocumentKind kind) =>
        new(id, kind, TranscriptionStatus.Processing, Error: null, ValueJson: null);

    public Transcription Complete(string valueJson) =>
        this with { Status = TranscriptionStatus.Completed, ValueJson = valueJson, Error = null };

    public Transcription Fail(string error) =>
        this with { Status = TranscriptionStatus.Failed, Error = error };

    public Transcription ReplaceValue(string valueJson)
    {
        if (Status != TranscriptionStatus.Completed)
        {
            throw new InvalidOperationException("Only a completed transcription can be edited.");
        }

        return this with { ValueJson = valueJson };
    }

    public Transcription Restart(DocumentKind kind) =>
        this with { Kind = kind, Status = TranscriptionStatus.Processing, Error = null, ValueJson = null };
}
