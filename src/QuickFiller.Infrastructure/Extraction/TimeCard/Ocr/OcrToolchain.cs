using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace QuickFiller.Infrastructure.Extraction.TimeCard.Ocr;

/// <summary>
/// Shell-out para poppler (pdftoppm) + tesseract: evita depender de binarios PDFium
/// platform-specific e usa as mesmas ferramentas de linha de comando em dev e produção.
/// Se os binarios nao estiverem no PATH, <see cref="IsAvailable"/> retorna false.
/// </summary>
public sealed class OcrToolchain
{
    private static readonly Regex TrailingNumber = new(@"\d+$", RegexOptions.Compiled);

    // Evita que um binario externo travado deixe a transcricao presa em "processando" pra sempre.
    // Generoso de proposito: em ambientes com CPU bem limitada (ex: plano free do Render, 0.1 CPU),
    // rasterizar+OCR uma pagina em 300dpi pode ser bem mais lento que em uma maquina de dev local.
    private const int ProcessTimeoutMs = 180_000;

    private readonly ILogger<OcrToolchain> _logger;

    public OcrToolchain(ILogger<OcrToolchain> logger)
    {
        _logger = logger;
    }

    public bool IsAvailable() => ExistsOnPath("pdftoppm") && ExistsOnPath("tesseract");

    /// <summary>
    /// Rasteriza cada pagina do PDF em PNG (300dpi) e roda tesseract (--psm 6) em cada uma.
    /// </summary>
    public IReadOnlyList<string> RasterizeAndReadText(byte[] pdfBytes, string language = "por")
    {
        var workDir = Directory.CreateTempSubdirectory("quickfiller-ocr-");
        try
        {
            var pdfPath = Path.Combine(workDir.FullName, "input.pdf");
            File.WriteAllBytes(pdfPath, pdfBytes);

            var prefix = Path.Combine(workDir.FullName, "page");
            // 300dpi era mais preciso, mas rasterizar+OCR fica muito lento em CPU limitada
            // (Render free tier, 0.1 CPU) - 200dpi corta o tempo de forma significativa sem
            // perder a legibilidade do layout "Ponto Eletronico" (texto grande, tabela simples).
            RunProcess("pdftoppm", ["-r", "200", "-png", pdfPath, prefix]);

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
                // best-effort: limpeza de temp nao deve derrubar a extracao.
            }
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // best-effort: deixa a excecao de timeout seguir.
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

    private string RunProcess(string fileName, IEnumerable<string> args)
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

        // Le stdout/stderr em paralelo: ReadToEnd() sincrono de um so pipe pode deadlockar se
        // o outro encher o buffer do SO e o processo filho travar tentando escrever nele.
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(ProcessTimeoutMs))
        {
            TryKill(process);
            _logger.LogError("{FileName} excedeu o tempo limite ({TimeoutMs}ms) e foi encerrado.", fileName, ProcessTimeoutMs);
            throw new InvalidOperationException($"{fileName} excedeu o tempo limite ({ProcessTimeoutMs}ms) e foi encerrado.");
        }

        Task.WaitAll(stdoutTask, stderrTask);
        var stdout = stdoutTask.Result;
        var stderr = stderrTask.Result;

        if (process.ExitCode != 0)
        {
            _logger.LogError("{FileName} falhou (exit {ExitCode}): {Stderr}", fileName, process.ExitCode, stderr);
            throw new InvalidOperationException($"{fileName} falhou (exit {process.ExitCode}): {stderr}");
        }

        return stdout;
    }
}
