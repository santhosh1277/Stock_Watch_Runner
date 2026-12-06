using Microsoft.EntityFrameworkCore;
using StockWatch.Api.Data;
using StockWatch.Api.Screening;

namespace StockWatch.Api.Services;

public sealed class DailyScreeningService(
    IServiceScopeFactory scopeFactory,
    IndianMarketCalendar calendar,
    ILogger<DailyScreeningService> logger) : BackgroundService
{
    private static readonly TimeZoneInfo IndiaTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
    private DateOnly? _lastRunDate;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            var indiaNow = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, IndiaTimeZone);
            var today = DateOnly.FromDateTime(indiaNow.DateTime);
            if (calendar.IsTradingDay(today) && indiaNow.TimeOfDay >= new TimeSpan(15, 30, 0) && _lastRunDate != today)
            {
                await RunScreenAsync(today, stoppingToken);
                _lastRunDate = today;
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunScreenAsync(DateOnly date, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<StockWatchDbContext>();
        var screener = scope.ServiceProvider.GetRequiredService<ScreeningEngine>();
        var stocks = await db.Stocks.Include(stock => stock.Bars).ToListAsync(cancellationToken);
        var candidates = stocks.Select(screener.Evaluate).Count(stock => stock.ResearchScore >= 60);
        logger.LogInformation("End-of-day screening completed for {Date}; {Candidates} research candidates from {Stocks} stocks.",
            date, candidates, stocks.Count);
    }
}
