using System.Threading.Channels;
using TmsApi.Application.Transcripts;
using TmsApi.Infrastructure.Transcripts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;   // for BackgroundService
using Microsoft.Extensions.DependencyInjection; // for IServiceScopeFactory
namespace TmsApi.Infrastructure.Workers;



public class TranscriptWorker(
    Channel<TranscriptRequest> channel,
    IServiceScopeFactory scopeFactory,
    ITranscriptStatusStore statusStore,
    ILogger<TranscriptWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        logger.LogInformation("Transcript worker started.");

        await foreach (var request in channel.Reader.ReadAllAsync(ct))
        {
            var reportId = request.ReportId ?? throw new InvalidOperationException("ReportId must be set before queueing.");

            try
            {
                await statusStore.MarkProcessingAsync(reportId, ct);
                logger.LogInformation("Generating transcript {ReportId} for student {StudentId}", reportId, request.StudentId);

                using var scope = scopeFactory.CreateScope();
                // Simulate long work
                await Task.Delay(TimeSpan.FromSeconds(5), ct);

                var downloadUrl = $"/api/v2/transcripts/{reportId}/download";
                await statusStore.MarkReadyAsync(reportId, downloadUrl, ct);

                logger.LogInformation("Transcript ready: {ReportId}", reportId);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to generate transcript {ReportId}", reportId);
                await statusStore.MarkFailedAsync(reportId, ex.Message, CancellationToken.None);
            }
        }
    }
}
