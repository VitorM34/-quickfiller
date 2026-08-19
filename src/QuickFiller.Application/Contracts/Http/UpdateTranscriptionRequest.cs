using System.Text.Json;
using System.Text.Json.Serialization;

namespace QuickFiller.Application.Contracts.Http;

public sealed record UpdateTranscriptionRequest(
    [property: JsonPropertyName("value")] JsonElement Value);
