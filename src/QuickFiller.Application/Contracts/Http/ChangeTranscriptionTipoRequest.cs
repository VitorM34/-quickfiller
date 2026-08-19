using System.Text.Json.Serialization;

namespace QuickFiller.Application.Contracts.Http;

public sealed record ChangeTranscriptionTipoRequest(
    [property: JsonPropertyName("tipo")] string? Tipo);
