using System.Text.Json;
using QuickFiller.Infrastructure.Extraction.TimeCard;

namespace QuickFiller.Infrastructure.Tests;

public sealed class SiponTimeCardExtractorTests
{
    private static readonly Lazy<JsonElement> ExtractedTimeCard01 = new(() =>
        new SiponTimeCardExtractor().Extract(ReadExample("time-card-01.pdf")));

    [Fact]
    public void Extracts_one_page_entry_per_pdf_page()
    {
        var pages = ExtractedTimeCard01.Value.GetProperty("pages");

        Assert.Equal(5, pages.GetArrayLength());
        Assert.Equal(1, pages[0].GetProperty("page").GetInt32());
        Assert.Equal(5, pages[4].GetProperty("page").GetInt32());
    }

    [Fact]
    public void Builds_date_raw_from_dia_and_mes_ano_header()
    {
        var firstPage = ExtractedTimeCard01.Value.GetProperty("pages")[0];
        var days = firstPage.GetProperty("days");

        Assert.Equal("01/07/2012", days[0].GetProperty("date_raw").GetString());
        Assert.Equal("02/07/2012", days[1].GetProperty("date_raw").GetString());
    }

    [Fact]
    public void A_day_with_only_jornada_has_no_punches()
    {
        var firstPage = ExtractedTimeCard01.Value.GetProperty("pages")[0];
        var day1 = firstPage.GetProperty("days")[0];

        Assert.Equal("01/07/2012", day1.GetProperty("date_raw").GetString());
        Assert.Equal(0, day1.GetProperty("punches").GetArrayLength());
    }

    [Fact]
    public void A_day_split_across_two_physical_lines_merges_into_four_punches_in_order()
    {
        var firstPage = ExtractedTimeCard01.Value.GetProperty("pages")[0];
        var day2 = firstPage.GetProperty("days")[1];
        var punches = day2.GetProperty("punches");

        Assert.Equal(4, punches.GetArrayLength());
        AssertPunch(punches[0], "IN", "09:03");
        AssertPunch(punches[1], "OUT", "14:05");
        AssertPunch(punches[2], "IN", "15:12");
        AssertPunch(punches[3], "OUT", "18:36");
    }

    [Fact]
    public void A_continuation_line_that_repeats_the_day_prefix_still_merges_into_the_same_day()
    {
        // "17 - TER 08:00 09:09 13:01 ..." seguido por "17 - TER 08:00 14:16 18:50 ...":
        // o dia se repete, entao a segunda linha fisica precisa ser tratada como continuacao,
        // nao como um novo dia 17 duplicado em days[].
        var firstPage = ExtractedTimeCard01.Value.GetProperty("pages")[0];
        var days = firstPage.GetProperty("days");

        var day17Occurrences = Enumerable.Range(0, days.GetArrayLength())
            .Select(i => days[i])
            .Count(d => d.GetProperty("date_raw").GetString() == "17/07/2012");

        Assert.Equal(1, day17Occurrences);

        var day17 = Enumerable.Range(0, days.GetArrayLength())
            .Select(i => days[i])
            .First(d => d.GetProperty("date_raw").GetString() == "17/07/2012");

        Assert.Equal(4, day17.GetProperty("punches").GetArrayLength());
    }

    [Fact]
    public void A_line_with_only_occurrence_text_and_no_times_yields_no_punches()
    {
        var secondPage = ExtractedTimeCard01.Value.GetProperty("pages")[1];
        var days = secondPage.GetProperty("days");

        var destacamentoDay = Enumerable.Range(0, days.GetArrayLength())
            .Select(i => days[i])
            .First(d => d.GetProperty("date_raw").GetString() == "09/08/2012");

        Assert.Equal(0, destacamentoDay.GetProperty("punches").GetArrayLength());
    }

    [Fact]
    public void A_single_time_value_without_a_matching_pair_yields_an_odd_punch_count()
    {
        var fourthPage = ExtractedTimeCard01.Value.GetProperty("pages")[3];
        var days = fourthPage.GetProperty("days");

        var day29 = Enumerable.Range(0, days.GetArrayLength())
            .Select(i => days[i])
            .First(d => d.GetProperty("date_raw").GetString() == "29/10/2012");

        Assert.Equal(1, day29.GetProperty("punches").GetArrayLength());
        AssertPunch(day29.GetProperty("punches")[0], "IN", "09:23");
    }

    private static void AssertPunch(JsonElement punch, string kind, string time)
    {
        Assert.Equal(kind, punch.GetProperty("kind").GetString());
        Assert.Equal(time, punch.GetProperty("time_raw").GetString());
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
