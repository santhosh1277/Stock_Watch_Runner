using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using StockWatch.Api.Domain;
using StockWatch.Api.MarketData;
using StockWatch.Api.Screening;
using StockWatch.Api.Services;

namespace StockWatch.Tests;

public sealed class SnapshotTests
{
    private static readonly DateOnly Friday = new(2026, 12, 4);
    private static readonly DateTimeOffset MondayBeforeCutoff = new(2026, 12, 7, 10, 59, 0, TimeSpan.Zero);

    [Fact]
    public void ExpectedSessionUsesIstAndConfiguredClosures()
    {
        var calendar = new IndianMarketCalendar(Config(("MarketCalendar:Holidays", "2026-12-07"),
            ("MarketCalendar:SpecialSessions", "2026-12-05")));
        var cutoff = new TimeOnly(16, 30);

        Assert.Equal(new DateOnly(2026, 12, 5), calendar.ExpectedSession(MondayBeforeCutoff.AddMinutes(1), cutoff));
        Assert.Equal(Friday, new IndianMarketCalendar(Config()).ExpectedSession(MondayBeforeCutoff, cutoff));
        Assert.Equal(new DateOnly(2026, 12, 7),
            new IndianMarketCalendar(Config()).ExpectedSession(MondayBeforeCutoff.AddMinutes(1), cutoff));
    }

    [Fact]
    public void SnapshotRanksOnlyCurrentEligibleUniverseMembersAndIgnoresFutureBars()
    {
        var builder = new SnapshotBuilder(new ScreeningEngine(), new IndianMarketCalendar(Config()));
        var futureDate = Friday.AddDays(3);
        var first = StockWithBars("TCS", Friday);
        first.Bars.Add(new DailyBar { Date = futureDate, Close = 9999m });
        var snapshot = builder.Build(
            [first, StockWithBars("INFY", Friday), StockWithBars("SBIN", Friday.AddDays(-1)),
                StockWithBars("OTHER", Friday), StockWithBars("SHORT", Friday, 10)],
            new HashSet<string> { "TCS", "INFY", "SBIN", "MISSING", "SHORT" },
            Friday, MondayBeforeCutoff, "DELAYED_EOD", 0, 50);

        Assert.NotNull(snapshot);
        Assert.Equal(Friday, snapshot.SessionDate);
        Assert.Equal(5, snapshot.UniverseSize);
        Assert.Equal(3, snapshot.CurrentSymbolCount);
        Assert.Equal(new[] { "MISSING", "SBIN", "SHORT" }, snapshot.ExcludedSymbols);
        Assert.Equal(new[] { "INFY", "TCS" }, snapshot.Candidates.Select(candidate => candidate.Stock.Symbol));
        Assert.Equal(new[] { 1, 2 }, snapshot.Candidates.Select(candidate => candidate.Rank));
        Assert.All(snapshot.Candidates, candidate =>
        {
            Assert.Equal(Friday, candidate.Stock.PriceSession);
            Assert.Equal("DELAYED_EOD", candidate.Stock.DataMode);
            Assert.NotNull(candidate.Stock.Macd);
        });
    }

    [Fact]
    public void RefreshKeepsLastSnapshotForMissingOrOlderDataAndAcceptsBetterCoverage()
    {
        var previous = Snapshot(Friday);
        Assert.False(DailyScreeningService.ShouldPublish(previous, null));
        Assert.False(DailyScreeningService.ShouldPublish(previous, Snapshot(Friday.AddDays(-1))));
        Assert.False(DailyScreeningService.ShouldPublish(previous, Snapshot(Friday)));
        Assert.True(DailyScreeningService.ShouldPublish(previous, previous with { CurrentSymbolCount = 2 }));
        Assert.True(DailyScreeningService.ShouldPublish(previous, Snapshot(Friday.AddDays(3))));
    }

    [Fact]
    public void LatestSupportsConditionalPollingAndRevalidatesWhenFreshnessChanges()
    {
        var store = new ScreeningSnapshotStore();
        var calendar = new IndianMarketCalendar(Config());
        var settings = new ScreeningSettings(Config());
        var clock = new FixedClock(MondayBeforeCutoff);
        var context = new DefaultHttpContext();

        Assert.Equal(503, Status(ScreeningEndpoints.GetLatest(context, store, calendar, settings, clock)));
        Assert.Equal("300", context.Response.Headers.RetryAfter.ToString());

        store.Publish(Snapshot(Friday));
        context = new DefaultHttpContext();
        Assert.Equal(200, Status(ScreeningEndpoints.GetLatest(context, store, calendar, settings, clock)));
        var etag = context.Response.Headers.ETag.ToString();

        context = new DefaultHttpContext();
        context.Request.Headers.IfNoneMatch = etag;
        Assert.Equal(304, Status(ScreeningEndpoints.GetLatest(context, store, calendar, settings, clock)));

        context = new DefaultHttpContext();
        context.Request.Headers.IfNoneMatch = etag;
        var stale = ScreeningEndpoints.GetLatest(context, store, calendar, settings,
            new FixedClock(MondayBeforeCutoff.AddMinutes(1)));
        Assert.Equal(200, Status(stale));
        Assert.Contains("\"isStale\":true",
            System.Text.Json.JsonSerializer.Serialize(Assert.IsAssignableFrom<IValueHttpResult>(stale).Value));
    }

    [Fact]
    public async Task HttpProviderReadsNormalizedHistoryAndSendsBearerToken()
    {
        using var handler = new FeedHandler();
        using var client = new HttpClient(handler);
        var provider = new HttpCsvMarketDataProvider(client,
            Config(("MarketData:FeedUrl", "https://feed.example.test/eod.csv"),
                ("MarketData:FeedToken", "test-token")), new CsvMarketDataProvider());

        var stock = Assert.Single(await provider.LoadAsync(CancellationToken.None));
        Assert.Equal("M&M", stock.Symbol);
        Assert.Equal(21m, stock.PeRatio);
        Assert.Equal(11m, Assert.Single(stock.Bars).Close);
        Assert.Equal("Bearer test-token", handler.Authorization);
    }

    private static int? Status(IResult result) => Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode;

    private static IConfiguration Config(params (string Name, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(
            value => new KeyValuePair<string, string?>(value.Name, value.Value))).Build();

    private static ScreeningSnapshot Snapshot(DateOnly date) =>
        new(Guid.NewGuid(), MondayBeforeCutoff, date, "DEMO", 2, 1, ["TCS"], []);

    private static Stock StockWithBars(string symbol, DateOnly last, int count = 60) => new()
    {
        Symbol = symbol,
        Bars = Enumerable.Range(0, count * 2)
            .Select(daysAgo => last.AddDays(-daysAgo))
            .Where(date => date.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday)
            .Take(count).Reverse().Select((date, index) => new DailyBar
            {
                Date = date, Open = 100 + index, High = 101 + index,
                Low = 99 + index, Close = 100 + index, Volume = 200_000
            }).ToList()
    };

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FeedHandler : HttpMessageHandler
    {
        public string? Authorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Authorization = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "Symbol,Date,Open,High,Low,Close,Volume,PeRatio\nM&M,2026-12-04,10,12,9,11,1000,21")
            });
        }
    }
}
