using System.Diagnostics;
using System.Text.RegularExpressions;

namespace QuickFiller.Infrastructure.Extraction.TimeCard.Ocr;

/// <summary>
/// Shell-out para poppler (pdftoppm) + tesseract. Nao existe binding nativo .NET que faca as
/// duas coisas de forma simples e sem depender de binarios PDFium platform-specific dentro do
/// pacote NuGet; usar os binarios de linha de comando tem a vantagem de serem os mesmos em dev
/// (brew install poppler tesseract tesseract-lang) e em produção (apt-get install
/// poppler-utils tesseract-ocr tesseract-ocr-por no Dockerfile, mesma base Debian da imagem
/// aspnet:10.0), sem exigir compilar/vendorizar nada.
///
/// Degrada com graca: se os binarios nao estiverem no PATH (ex.: rodando `dotnet test` numa
/// maquina sem as ferramentas instaladas), <see cref="IsAvailable"/> retorna false e quem
/// chama mantem o resultado vazio honesto em vez de quebrar o fluxo de processamento.
/// </summary>
public sealed class OcrToolchain
{
    private static readonly Regex TrailingNumber = new(@"\d+$", RegexOptions.Compiled);

    public bool IsAvailable() => ExistsOnPath("pdftoppm") && ExistsOnPath("tesseract");

    /// <summary>
    /// Rasteriza cada pagina do PDF em PNG (300dpi — resolucao suficiente pra OCR de tabelas
    /// com fonte pequena, testado manualmente contra os PDFs de exemplo) e roda tesseract em
    /// modo --psm 6 (bloco uniforme de texto) em cada uma, na ordem das paginas.
    /// </summary>
    public IReadOnlyList<string> RasterizeAndReadText(byte[] pdfBytes, string language = "por")
    {
        var workDir = Directory.CreateTempSubdirectory("quickfiller-ocr-");
        try
        {
            var pdfPath = Path.Combine(workDir.FullName, "input.pdf");
            File.WriteAllBytes(pdfPath, pdfBytes);

            var prefix = Path.Combine(workDir.FullName, "page");
            RunProcess("pdftoppm", ["-r", "300", "-png", pdfPath, prefix]);

            var pageFiles = Directory.GetFiles(workDir.FullName, "page-*.png")
                .Select(f => new { Path = f, Num = int.Parse(TrailingNumber.Match(Path.GetFileNameWithoutExtension(f)).Value) })
                .OrderBy(x => x.Num)
                .Select(x => x.Path)
                .ToList();

            var texts = new List<string>();
            foreach (var pageFile in pageFiles)
            {
                texts.Add(RunProcess("tesseract", [pageFile, "stdout", "-l", language, "--psm", "6"]));
            }

            return texts;
        }
        finally
        {
            try
            {
                workDir.Delete(recursive: true);
            }
            catch
            {
                // Best-effort: limpeza de temp nao deve derrubar a extracao.
            }
        }
    }

    private static bool ExistsOnPath(string exeName)
    {
        var pathVar = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        return pathVar.Split(Path.PathSeparator)
            .Where(dir => !string.IsNullOrWhiteSpace(dir))
            .Select(dir => Path.Combine(dir, exeName))
            .Any(File.Exists);
    }

    private static string RunProcess(string fileName, IEnumerable<string> args)
    {
        var psi = new ProcessStartInfo(fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        using var process = Process.Start(psi) ?? throw new InvalidOperationException($"Falha ao iniciar {fileName}");
        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"{fileName} falhou (exit {process.ExitCode}): {stderr}");
        }

        return stdout;
    }
}
