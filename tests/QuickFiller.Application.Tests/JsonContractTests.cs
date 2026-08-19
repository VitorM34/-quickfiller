using System.Text.Json;
using QuickFiller.Application.Contracts;
using QuickFiller.Application.Contracts.Http;
using QuickFiller.Application.Contracts.Payslip;
using QuickFiller.Application.Contracts.TimeCard;

namespace QuickFiller.Application.Tests;

public sealed class JsonContractTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    [Fact]
    public void TimeCard_uses_literal_json_names_not_camel_case()
    {
        var value = new TimeCardValue(
        [
            new PageResult(
                1,
                [
                    new Day(
                        "21/05/2019",
                        [
                            new Punch(TranscriptionContract.PunchIn, "08:25", "08:25"),
                            new Punch(TranscriptionContract.PunchOut, "0?:25", "0?:25")
                        ])
                ])
        ]);

        var json = JsonSerializer.Serialize(value, WebJson);

        Assert.Contains("\"pages\"", json);
        Assert.Contains("\"page\"", json);
        Assert.Contains("\"days\"", json);
        Assert.Contains("\"date_raw\"", json);
        Assert.Contains("\"punches\"", json);
        Assert.Contains("\"kind\"", json);
        Assert.Contains("\"time_raw\"", json);
        Assert.Contains("\"time_hhmm\"", json);
        Assert.DoesNotContain("dateRaw", json);
        Assert.DoesNotContain("DateRaw", json);
        Assert.DoesNotContain("timeHhmm", json);
        Assert.DoesNotContain("timeRaw", json);
    }

    [Fact]
    public void Payslip_keeps_money_and_month_as_strings()
    {
        var value = new PayslipValue(
        [
            new PageResultHolerite(
                1,
                "2020",
                "01",
                [new Field("0010", "Salário Base", "220,00", "2.389,77")],
                [new Base("Base INSS", "2.545,68")])
        ]);

        var json = JsonSerializer.Serialize(value, WebJson);

        Assert.Contains("\"year\":\"2020\"", json);
        Assert.Contains("\"month\":\"01\"", json);
        Assert.Contains("\"fields\"", json);
        Assert.Contains("\"bases\"", json);
        Assert.Contains("\"2.389,77\"", json);
        Assert.DoesNotContain("2.38977", json);
        Assert.DoesNotContain("\"month\":1", json);
    }

    [Fact]
    public void Http_envelope_uses_portuguese_field_names()
    {
        var response = new TranscriptionResponse(
            "abc123",
            TranscriptionContract.TipoCartaoPonto,
            TranscriptionContract.StatusProcessando,
            null,
            null);

        var json = JsonSerializer.Serialize(response, WebJson);

        Assert.Contains("\"id\"", json);
        Assert.Contains("\"tipo\"", json);
        Assert.Contains("\"status\"", json);
        Assert.Contains("\"erro\"", json);
        Assert.Contains("\"value\"", json);
        Assert.Contains("\"cartao-ponto\"", json);
        Assert.Contains("\"processando\"", json);
        Assert.DoesNotContain("Tipo", json);
        Assert.DoesNotContain("Status", json);
    }
}
