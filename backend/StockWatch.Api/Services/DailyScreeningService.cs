using StockWatch.Api.MarketData;
using StockWatch.Api.Screening;

namespace StockWatch.Api.Services;

public sealed class DailyScreeningService(
    IServiceScopeFactory scopeFactory,
    IndianMarketCalendar calendar,
    ScreeningSettings settings,
    ScreeningSnapshotStore store,
    TimeProvider clock,
    ILogger<DailyScreeningService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.Enabled)
            return;

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(settings.RetryMinutes), clock);
        do
        {
            var now = clock.GetUtcNow();
            var expected = calendar.ExpectedSession(now, settings.PublishAfter);
            if (store.Latest is { } latest && latest.SessionDate >= expected && latest.CurrentSymbolCount == latest.UniverseSize)
                continue;

            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var provider = scope.ServiceProvider.GetRequiredService<IMarketDataProvider>();
                var builder = scope.ServiceProvider.GetRequiredService<SnapshotBuilder>();
                var history = await provider.LoadAsync(stoppingToken);
                var snapshot = builder.Build(history, settings.Universe, expected, clock.GetUtcNow(),
                    settings.DataMode, settings.MinimumScore, settings.MinimumHistory);
                if (ShouldPublish(store.Latest, snapshot))
                {
                    if (settings.Provider is "csv" or "httpcsv")
                    {
                        var catalog = scope.ServiceProvider.GetRequiredService<FeedStockCatalog>();
                        await catalog.SaveAsync(history, settings.Universe, snapshot!.SessionDate,
                            isDelayedEod: settings.Provider == "httpcsv", stoppingToken);
                    }

                    store.Publish(snapshot!);
                    logger.LogInformation("Published {Count} ranked candidates for {SessionDate} ({DataMode}).",
                        snapshot!.Candidates.Count, snapshot.SessionDate, snapshot.DataMode);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogWarning("Screening refresh failed ({ErrorType}). Keeping the last successful snapshot.",
                    exception.GetType().Name);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public static bool ShouldPublish(ScreeningSnapshot? previous, ScreeningSnapshot? next) =>
        next is not null && (previous is null || next.SessionDate > previous.SessionDate ||
            (next.SessionDate == previous.SessionDate &&
                (next.CurrentSymbolCount > previous.CurrentSymbolCount ||
                    next.ExcludedSymbols.Count < previous.ExcludedSymbols.Count)));
}
