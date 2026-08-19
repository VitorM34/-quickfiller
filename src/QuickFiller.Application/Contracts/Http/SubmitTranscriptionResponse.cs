using System.Text.Json.Serialization;

namespace QuickFiller.Application.Contracts.Http;

public sealed record SubmitTranscriptionResponse(
    [property: JsonPropertyName("id")] string Id);
