using System.Text.Json;
using QuickFiller.Infrastructure.Extraction.Payslip;

namespace QuickFiller.Infrastructure.Tests;

public sealed class DeclaracaoRemuneracaoPayslipExtractorTests
{
    private static readonly Lazy<JsonElement> ExtractedPayroll02 = new(() =>
        new DeclaracaoRemuneracaoPayslipExtractor().Extract(ReadExample("payroll-02.pdf")));

    [Fact]
    public void Every_page_of_the_document_yields_a_MES_and_an_ACERTO_entry()
    {
        // Sanidade sobre o documento inteiro (5 paginas): todas seguem o mesmo padrao de dois
        // blocos por pagina, entao devemos terminar com exatamente 2 entradas por numero de pagina.
        var pages = ExtractedPayroll02.Value.GetProperty("pages");
        var entriesByPage = Enumerable.Range(0, pages.GetArrayLength())
            .Select(i => pages[i])
            .GroupBy(p => p.GetProperty("page").GetInt32())
            .ToDictionary(g => g.Key, g => g.Count());

        Assert.Equal(5, entriesByPage.Count);
        Assert.All(entriesByPage.Values, count => Assert.Equal(2, count));
    }

    [Fact]
    public void First_page_yields_two_entries_for_MES_and_ACERTO_with_same_competency()
    {
        var pages = ExtractedPayroll02.Value.GetProperty("pages");

        var firstPageEntries = Enumerable.Range(0, pages.GetArrayLength())
            .Select(i => pages[i])
            .Where(p => p.GetProperty("page").GetInt32() == 1)
            .ToList();

        Assert.Equal(2, firstPageEntries.Count);
        Assert.All(firstPageEntries, p =>
        {
            Assert.Equal("2018", p.GetProperty("year").GetString());
            Assert.Equal("08", p.GetProperty("month").GetString());
        });
    }

    [Fact]
    public void MES_entry_parses_code_803_with_reference_and_value()
    {
        var mesEntry = FirstPageEntries()[0];
        var field803 = FindField(mesEntry, "803");

        Assert.Equal("PREVI PESSOAL PB2", field803.GetProperty("label").GetString());
        Assert.Equal("6.188,63", field803.GetProperty("reference").GetString());
        Assert.Equal("-433,20", field803.GetProperty("value").GetString());
    }

    [Fact]
    public void ACERTO_entry_parses_the_same_code_875_with_different_values_than_MES()
    {
        var mesEntry = FirstPageEntries()[0];
        var acertoEntry = FirstPageEntries()[1];

        var mesField875 = FindField(mesEntry, "875");
        var acertoField875 = FindField(acertoEntry, "875");

        // Mesmo codigo (875 - IMPOSTO DE RENDA-FONTE) e mesma competencia (08/2018), mas
        // valores diferentes entre MES e ACERTO: exatamente o caso que exige pages[] separados
        // em vez de mesclar num unico fields[] (colidiria por code).
        Assert.Equal("-473,44", mesField875.GetProperty("value").GetString());
        Assert.Equal("3,26", acertoField875.GetProperty("value").GetString());
        Assert.Equal("11,87", acertoField875.GetProperty("reference").GetString());
    }

    [Fact]
    public void ACERTO_field_with_no_reference_leaves_it_empty_and_keeps_trailing_text_in_label()
    {
        var acertoEntry = FirstPageEntries()[1];
        var field058 = FindField(acertoEntry, "058");

        Assert.Equal("HORA EXTRA-BCO HORAS-CONV JULHO/18", field058.GetProperty("label").GetString());
        Assert.Equal(string.Empty, field058.GetProperty("reference").GetString());
        Assert.Equal("-12,89", field058.GetProperty("value").GetString());
    }

    [Fact]
    public void Bases_pairs_are_extracted_from_the_summary_lines_of_the_MES_block()
    {
        var mesEntry = FirstPageEntries()[0];
        var bases = mesEntry.GetProperty("bases");

        var basesByLabel = Enumerable.Range(0, bases.GetArrayLength())
            .Select(i => bases[i])
            .ToDictionary(b => b.GetProperty("label").GetString()!, b => b.GetProperty("value").GetString()!);

        Assert.Equal("6.188,63", basesByLabel["Proventos Bruto"]);
        Assert.Equal("4.351,55", basesByLabel["Proventos Líquidos"]);
    }

    private static List<JsonElement> FirstPageEntries() =>
        Enumerable.Range(0, ExtractedPayroll02.Value.GetProperty("pages").GetArrayLength())
            .Select(i => ExtractedPayroll02.Value.GetProperty("pages")[i])
            .Where(p => p.GetProperty("page").GetInt32() == 1)
            .ToList();

    private static JsonElement FindField(JsonElement pageEntry, string code)
    {
        var fields = pageEntry.GetProperty("fields");
        return Enumerable.Range(0, fields.GetArrayLength())
            .Select(i => fields[i])
            .First(f => f.GetProperty("code").GetString() == code);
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
