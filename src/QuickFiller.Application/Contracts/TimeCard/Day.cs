using System.Text.Json.Serialization;

namespace QuickFiller.Application.Contracts.TimeCard;

public sealed record Day(
    [property: JsonPropertyName("date_raw")] string DateRaw,
    [property: JsonPropertyName("punches")] IReadOnlyList<Punch> Punches);
