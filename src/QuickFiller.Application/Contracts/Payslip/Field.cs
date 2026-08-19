using System.Text.Json.Serialization;

namespace QuickFiller.Application.Contracts.Payslip;

public sealed record Field(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("reference")] string Reference,
    [property: JsonPropertyName("value")] string Value);
