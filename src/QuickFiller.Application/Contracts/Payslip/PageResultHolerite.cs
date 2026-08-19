using System.Text.Json.Serialization;

namespace QuickFiller.Application.Contracts.Payslip;

public sealed record PageResultHolerite(
    [property: JsonPropertyName("page")] int Page,
    [property: JsonPropertyName("year")] string Year,
    [property: JsonPropertyName("month")] string Month,
    [property: JsonPropertyName("fields")] IReadOnlyList<Field> Fields,
    [property: JsonPropertyName("bases")] IReadOnlyList<Base> Bases);
