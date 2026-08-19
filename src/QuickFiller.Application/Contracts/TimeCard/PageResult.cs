using System.Text.Json.Serialization;

namespace QuickFiller.Application.Contracts.TimeCard;

public sealed record PageResult(
    [property: JsonPropertyName("page")] int Page,
    [property: JsonPropertyName("days")] IReadOnlyList<Day> Days);
