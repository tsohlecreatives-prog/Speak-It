using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EnglishSchool.Modules.Media.Infrastructure;

/// <summary>
/// Refuses to start with the local fake video host outside Development, Testing and Demo: in any real environment
/// uploads would land on the container's disk and vanish on the next deploy (ADR 0014). Demo is the throwaway client
/// demo deployment (ADR 0016), where losing uploads on redeploy is accepted. Staging and Production stay strict.
/// </summary>
internal sealed class MediaEnvironmentCheck(IHostEnvironment environment) : IValidateOptions<MediaOptions>
{
    internal static readonly string[] LocalAllowedIn = [Environments.Development, "Testing", "Demo"];

    public ValidateOptionsResult Validate(string? name, MediaOptions options) =>
        options.UsesBunny || LocalAllowedIn.Contains(environment.EnvironmentName, StringComparer.OrdinalIgnoreCase)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                $"Media:Provider is Local, which is only allowed in {string.Join(" and ", LocalAllowedIn)} " +
                $"(this is {environment.EnvironmentName}). Set Media:Provider to Bunny.");
}

/// <summary>
/// Safety net for the webhook inbox: processes notices whose job never ran (for example the server stopped between
/// storing the notice and running its job). Processing is idempotent, so a notice handled twice is harmless.
/// </summary>
internal sealed partial class WebhookSweep(
    MediaModuleDbContext db,
    WebhookProcessor processor,
    TimeProvider timeProvider,
    ILogger<WebhookSweep> logger)
{
    public const string JobId = "media-webhook-sweep";

    /// <summary>Longer than any scheduled delay (local encoding) plus normal job latency.</summary>
    internal static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(15);

    private const int BatchSize = 100;

    [AutomaticRetry(Attempts = 0)] // it runs again on its schedule
    [DisableConcurrentExecution(timeoutInSeconds: 60)]
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var cutoff = timeProvider.GetUtcNow() - StaleAfter;
        var stale = await db.WebhookEvents.AsNoTracking()
            .Where(e => e.ProcessedAt == null && e.ReceivedAt < cutoff)
            .OrderBy(e => e.ReceivedAt)
            .Select(e => e.Id)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        foreach (var id in stale)
        {
            await processor.ProcessAsync(id, cancellationToken);
        }

        if (stale.Count > 0)
        {
            LogSwept(logger, stale.Count);
        }

        return stale.Count;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Processed {Count} webhook notices whose job had not run")]
    private static partial void LogSwept(ILogger logger, int count);
}

/// <summary>
/// Registers the module's recurring jobs once the database is reachable. It runs in the background and retries, so
/// the app still starts (and reports "unhealthy" on readiness) while PostgreSQL is down.
/// </summary>
internal sealed partial class MediaRecurringJobs(IRecurringJobManager jobs, ILogger<MediaRecurringJobs> logger) : BackgroundService
{
    internal static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                jobs.AddOrUpdate<WebhookSweep>(WebhookSweep.JobId, s => s.RunAsync(CancellationToken.None), "*/10 * * * *");
                return;
            }
#pragma warning disable CA1031 // any failure here (usually no database yet) is retried, never fatal
            catch (Exception e)
#pragma warning restore CA1031
            {
                LogRetry(logger, e);
            }

            await Task.Delay(RetryDelay, stoppingToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not register the media recurring jobs yet; retrying")]
    private static partial void LogRetry(ILogger logger, Exception exception);
}
