using System.Text.Json;
using QuickFiller.Application.Contracts.TimeCard;

namespace QuickFiller.Infrastructure.Extraction.TimeCard.Ocr;

/// <summary>
/// Fallback usado quando <see cref="SiponTimeCardExtractor"/> nao encontra nenhum dia (PDF sem
/// camada de texto real). Rasteriza e roda OCR (<see cref="OcrToolchain"/>); se nenhum parser
/// conhecido reconhecer o layout, devolve null em vez de inventar dados.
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
