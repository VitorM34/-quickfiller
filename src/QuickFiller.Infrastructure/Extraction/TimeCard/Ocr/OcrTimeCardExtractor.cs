using System.Text.Json;
using QuickFiller.Application.Contracts.TimeCard;

namespace QuickFiller.Infrastructure.Extraction.TimeCard.Ocr;

/// <summary>
/// Fallback usado quando <see cref="SiponTimeCardExtractor"/> (texto direto via PdfPig) nao
/// encontra nenhum dia em nenhuma pagina — sinal de que o PDF nao tem camada de texto real
/// (glifos vetoriais ou scan raster puro, ver PROCESSO.md item 4). Rasteriza cada pagina e
/// roda OCR (<see cref="OcrToolchain"/>), depois tenta os parsers de layout conhecidos.
///
/// Hoje so existe um parser (<see cref="PontoEletronicoOcrLineParser"/>, layout de
/// time-card-02). Se nenhum parser reconhecer o layout — caso de time-card-04, onde o PDF e um
/// scan degradado e o proprio OCR produz texto ilegivel/sem estrutura — devolve null. Quem
/// chama mantem entao o resultado vazio honesto (pages/days vazios) em vez de inventar dados a
/// partir de um OCR sem confianca.
/// </summary>
public sealed class OcrTimeCardExtractor
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = null };

    private readonly OcrToolchain _toolchain;

    public OcrTimeCardExtractor(OcrToolchain toolchain)
    {
        _toolchain = toolchain;
    }

    public bool IsAvailable => _toolchain.IsAvailable();

    public JsonElement? TryExtract(byte[] pdfBytes)
    {
        if (!_toolchain.IsAvailable())
        {
            return null;
        }

        IReadOnlyList<string> pageTexts;
        try
        {
            pageTexts = _toolchain.RasterizeAndReadText(pdfBytes);
        }
        catch
        {
            return null; // poppler/tesseract falhou (pdf malformado, timeout, etc.) - degrada com graca.
        }

        var pages = new List<PageResult>();
        var recognizedAny = false;

        for (var i = 0; i < pageTexts.Count; i++)
        {
            var parsed = PontoEletronicoOcrLineParser.ParsePage(i + 1, pageTexts[i]);
            if (parsed is not null)
            {
                recognizedAny = true;
                pages.Add(parsed);
            }
            else
            {
                pages.Add(new PageResult(i + 1, []));
            }
        }

        if (!recognizedAny)
        {
            return null;
        }

        var value = new TimeCardValue(pages);
        return JsonSerializer.SerializeToElement(value, JsonOptions);
    }
}
