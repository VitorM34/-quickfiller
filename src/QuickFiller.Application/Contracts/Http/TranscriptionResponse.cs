using System.Text.Json;
using System.Text.Json.Serialization;

namespace QuickFiller.Application.Contracts.Http;

public sealed record TranscriptionResponse(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("tipo")] string Tipo,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("erro")] string? Erro,
    [property: JsonPropertyName("value")] JsonElement? Value);
