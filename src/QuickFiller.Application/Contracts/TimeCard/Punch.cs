using System.Text.Json.Serialization;

namespace QuickFiller.Application.Contracts.TimeCard;

public sealed record Punch(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("time_raw")] string TimeRaw,
    [property: JsonPropertyName("time_hhmm")] string TimeHhmm);
