using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using QuickFiller.Application.Contracts;
using QuickFiller.Application.UseCases;
using QuickFiller.Infrastructure.Extraction;
using QuickFiller.Infrastructure.Persistence;
using QuickFiller.Infrastructure.Processing;

namespace QuickFiller.Application.Tests;

public sealed class TranscriptionPipelineTests
{
    [Fact]
    public async Task Submit_then_poll_reaches_concluido_with_value()
    {
        var store = new InMemoryTranscriptionStore();
        var queue = new ChannelProcessingQueue();
        var extractor = new FakeDocumentExtractor(TimeSpan.Zero);
        var submit = new SubmitTranscription(store, queue);
        var get = new GetTranscription(store);
        var worker = new TranscriptionWorker(store, queue, extractor, NullLogger<TranscriptionWorker>.Instance);

        await using var pdf = new MemoryStream("%PDF-1.4\nfake-pdf"u8.ToArray());
        var submitted = await submit.ExecuteAsync(pdf, TranscriptionContract.TipoCartaoPonto, CancellationToken.None);

        Assert.True(submitted.Success);
        var processing = await get.ExecuteAsync(submitted.Id!, CancellationToken.None);
        Assert.Equal(TranscriptionContract.StatusProcessando, processing!.Status);
        Assert.Null(processing.Value);

        await worker.StartAsync(CancellationToken.None);
        var completed = await WaitUntilCompleted(get, submitted.Id!);
        await worker.StopAsync(CancellationToken.None);

        Assert.Equal(TranscriptionContract.StatusConcluido, completed.Status);
        Assert.NotNull(completed.Value);
        Assert.Contains("\"date_raw\"", completed.Value!.Value.GetRawText());
        Assert.Contains("\"punches\"", completed.Value.Value.GetRawText());
    }

    [Fact]
    public async Task Put_replaces_value_after_concluido()
    {
        var store = new InMemoryTranscriptionStore();
        var queue = new ChannelProcessingQueue();
        var extractor = new FakeDocumentExtractor(TimeSpan.Zero);
        var submit = new SubmitTranscription(store, queue);
        var get = new GetTranscription(store);
        var update = new UpdateTranscription(store);
        var worker = new TranscriptionWorker(store, queue, extractor, NullLogger<TranscriptionWorker>.Instance);

        await using var pdf = new MemoryStream("%PDF-1.4\nfake-pdf"u8.ToArray());
        var submitted = await submit.ExecuteAsync(pdf, TranscriptionContract.TipoHolerite, CancellationToken.None);
        await worker.StartAsync(CancellationToken.None);
        await WaitUntilCompleted(get, submitted.Id!);

        var edited = JsonSerializer.SerializeToElement(
            new { pages = Array.Empty<object>() });
        var result = await update.ExecuteAsync(submitted.Id!, edited, CancellationToken.None);
        await worker.StopAsync(CancellationToken.None);

        Assert.Equal(UpdateTranscriptionStatus.Updated, result.Status);
        Assert.Contains("\"pages\"", result.Response!.Value!.Value.GetRawText());
    }

    [Fact]
    public async Task Submit_rejects_bytes_that_do_not_look_like_a_pdf()
    {
        var store = new InMemoryTranscriptionStore();
        var queue = new ChannelProcessingQueue();
        var submit = new SubmitTranscription(store, queue);

        await using var notAPdf = new MemoryStream("isso nao e um pdf"u8.ToArray());
        var result = await submit.ExecuteAsync(notAPdf, TranscriptionContract.TipoCartaoPonto, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("PDF", result.Error);
    }

    [Fact]
    public async Task Submit_rejects_files_above_the_size_limit()
    {
        var store = new InMemoryTranscriptionStore();
        var queue = new ChannelProcessingQueue();
        var submit = new SubmitTranscription(store, queue);

        var oversized = new byte[SubmitTranscription.MaxFileSizeBytes + 1];
        "%PDF-1.4"u8.ToArray().CopyTo(oversized, 0);
        await using var pdf = new MemoryStream(oversized);

        var result = await submit.ExecuteAsync(pdf, TranscriptionContract.TipoCartaoPonto, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("tamanho", result.Error);
    }

    private static async Task<Contracts.Http.TranscriptionResponse> WaitUntilCompleted(
        GetTranscription get,
        string id)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var current = await get.ExecuteAsync(id, CancellationToken.None);
            if (current?.Status == TranscriptionContract.StatusConcluido)
            {
                return current;
            }

            await Task.Delay(20);
        }

        throw new TimeoutException("Transcription did not reach concluido.");
    }
}
