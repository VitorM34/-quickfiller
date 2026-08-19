using System.Text.Json.Serialization;

namespace QuickFiller.Application.Contracts.Payslip;

public sealed record Base(
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("value")] string Value);
