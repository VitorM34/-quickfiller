using System.Text.Json.Serialization;

namespace QuickFiller.Application.Contracts.Payslip;

public sealed record PayslipValue(
    [property: JsonPropertyName("pages")] IReadOnlyList<PageResultHolerite> Pages);
