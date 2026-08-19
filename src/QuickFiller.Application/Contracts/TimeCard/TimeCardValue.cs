using System.Text.Json.Serialization;

namespace QuickFiller.Application.Contracts.TimeCard;

public sealed record TimeCardValue(
    [property: JsonPropertyName("pages")] IReadOnlyList<PageResult> Pages);
