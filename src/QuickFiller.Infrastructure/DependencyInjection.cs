using QuickFiller.Application.Abstractions;
using QuickFiller.Application.UseCases;
using QuickFiller.Infrastructure.Export;
using QuickFiller.Infrastructure.Extraction;
using QuickFiller.Infrastructure.Persistence;
using QuickFiller.Infrastructure.Processing;

namespace Microsoft.Extensions.DependencyInjection;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddQuickFillerInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<ITranscriptionStore, InMemoryTranscriptionStore>();
        services.AddSingleton<IProcessingQueue, ChannelProcessingQueue>();
        services.AddSingleton<QuickFiller.Infrastructure.Extraction.TimeCard.SiponTimeCardExtractor>();
        services.AddSingleton<QuickFiller.Infrastructure.Extraction.TimeCard.Ocr.OcrToolchain>();
        services.AddSingleton<QuickFiller.Infrastructure.Extraction.TimeCard.Ocr.OcrTimeCardExtractor>();
        services.AddSingleton<QuickFiller.Infrastructure.Extraction.Payslip.DeclaracaoRemuneracaoPayslipExtractor>();
        services.AddSingleton<FakeDocumentExtractor>();
        services.AddSingleton<IDocumentExtractor, CompositeDocumentExtractor>();
        services.AddSingleton<ISpreadsheetExportService, SpreadsheetExportService>();
        services.AddSingleton<SubmitTranscription>();
        services.AddSingleton<GetTranscription>();
        services.AddSingleton<GetTranscriptionPdf>();
        services.AddSingleton<UpdateTranscription>();
        services.AddSingleton<ChangeTranscriptionTipo>();
        services.AddSingleton<ExportTranscriptionSpreadsheet>();
        services.AddHostedService<TranscriptionWorker>();
        return services;
    }
}
