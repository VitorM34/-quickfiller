using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using QuickFiller.Infrastructure.Extraction.TimeCard.Ocr;

namespace QuickFiller.Infrastructure.Tests;

/// <summary>
/// Testa o fallback de OCR contra o PDF real time-card-02.pdf (layout "Ponto Eletronico",
/// glifos vetoriais — 0 caracteres extraiveis via PdfPig, ver PROCESSO.md item 4).
///
/// Esses testes shell-out pra poppler (pdftoppm) + tesseract, que nao sao dependencias .NET —
/// sao binarios de sistema (brew install poppler tesseract tesseract-lang em dev, apt-get
/// poppler-utils/tesseract-ocr/tesseract-ocr-por no Dockerfile). Se nao estiverem no PATH da
/// maquina rodando `dotnet test`, os testes fazem um skip manual (xunit 2.x nao tem
/// Assert.Skip dinamico) em vez de falhar — assim `dotnet test` continua verde numa maquina
/// sem essas ferramentas instaladas, e valida de verdade quando elas existem (como no Docker,
/// ou nesta maquina de desenvolvimento).
/// </summary>
public sealed class OcrTimeCardExtractorTests
{
    private static readonly OcrToolchain Toolchain = new(NullLogger<OcrToolchain>.Instance);
    private static readonly Lazy<JsonElement?> ExtractedTimeCard02 = new(() =>
        new OcrTimeCardExtractor(Toolchain, NullLogger<OcrTimeCardExtractor>.Instance).TryExtract(ReadExample("time-card-02.pdf")));

    [Fact]
    public void Recognizes_the_layout_and_extracts_all_five_pages()
    {
        if (!Toolchain.IsAvailable())
        {
            return; // poppler/tesseract nao instalados nesta maquina - skip manual, ver doc da classe.
        }

        var result = ExtractedTimeCard02.Value;
        Assert.NotNull(result);

        var pages = result!.Value.GetProperty("pages");
        Assert.Equal(5, pages.GetArrayLength());
    }

    [Fact]
    public void A_day_marked_Feriado_or_Descanso_Semanal_yields_no_punches()
    {
        if (!Toolchain.IsAvailable())
        {
            return;
        }

        var firstPage = ExtractedTimeCard02.Value!.Value.GetProperty("pages")[0];
        var days = firstPage.GetProperty("days");

        var day1 = FindDay(days, "01/05/2010");
        Assert.Equal(0, day1.GetProperty("punches").GetArrayLength());
    }

    [Fact]
    public void A_day_with_entrada_saida_and_one_intervalo_yields_four_punches_in_chronological_order()
    {
        if (!Toolchain.IsAvailable())
        {
            return;
        }

        var firstPage = ExtractedTimeCard02.Value!.Value.GetProperty("pages")[0];
        var days = firstPage.GetProperty("days");

        var day18 = FindDay(days, "18/05/2010");
        var punches = day18.GetProperty("punches");

        Assert.Equal(4, punches.GetArrayLength());
        AssertPunch(punches[0], "IN", "09:00");
        AssertPunch(punches[1], "OUT", "12:00");
        AssertPunch(punches[2], "IN", "13:00");
        AssertPunch(punches[3], "OUT", "18:00");
    }

    [Fact]
    public void Days_are_reconstructed_across_all_five_months_present_in_the_document()
    {
        if (!Toolchain.IsAvailable())
        {
            return;
        }

        var pages = ExtractedTimeCard02.Value!.Value.GetProperty("pages");

        // Pagina 1 = 05/2010, pagina 5 = 09/2010: confirma que o parser le "Mes/Ano" de cada
        // pagina de novo (nao arrasta o mes da pagina anterior).
        var lastDayFirstPage = LastDay(pages[0].GetProperty("days"));
        var firstDayLastPage = FirstDayWithPunches(pages[4].GetProperty("days"));

        Assert.EndsWith("/05/2010", lastDayFirstPage.GetProperty("date_raw").GetString());
        Assert.EndsWith("/09/2010", firstDayLastPage.GetProperty("date_raw").GetString());
    }

    private static JsonElement FindDay(JsonElement days, string dateRaw) =>
        Enumerable.Range(0, days.GetArrayLength())
            .Select(i => days[i])
            .First(d => d.GetProperty("date_raw").GetString() == dateRaw);

    private static JsonElement LastDay(JsonElement days) => days[days.GetArrayLength() - 1];

    private static JsonElement FirstDayWithPunches(JsonElement days) =>
        Enumerable.Range(0, days.GetArrayLength())
            .Select(i => days[i])
            .First(d => d.GetProperty("punches").GetArrayLength() > 0);

    private static void AssertPunch(JsonElement punch, string kind, string time)
    {
        Assert.Equal(kind, punch.GetProperty("kind").GetString());
        Assert.Equal(time, punch.GetProperty("time_hhmm").GetString());
    }

    private static byte[] ReadExample(string fileName)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "exemplos")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new InvalidOperationException("Could not locate the 'exemplos' directory from the test output path.");
        }

        return File.ReadAllBytes(Path.Combine(directory.FullName, "exemplos", fileName));
    }
}
