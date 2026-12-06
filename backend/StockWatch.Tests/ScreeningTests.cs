using StockWatch.Api.Domain;
using StockWatch.Api.MarketData;
using StockWatch.Api.Screening;

namespace StockWatch.Tests;

public sealed class ScreeningTests
{
    [Fact]
    public void MovingAverage_UsesMostRecentPeriod()
    {
        var bars = CreateBars(25);

        Assert.Equal(123m, TechnicalIndicators.SimpleMovingAverage(bars, 3));
        Assert.Null(TechnicalIndicators.SimpleMovingAverage(bars, 26));
    }

    [Fact]
    public void Rsi_ReturnsOneHundredForConsistentGains()
    {
        var bars = CreateBars(16);

        Assert.Equal(100m, TechnicalIndicators.RelativeStrengthIndex(bars));
    }

    [Fact]
    public void RelativeVolume_ComparesLatestVolumeToPreviousSessions()
    {
        var bars = CreateBars(21);
        bars[^1].Volume = 200;

        Assert.Equal(2m, TechnicalIndicators.RelativeVolume(bars));
    }

    [Fact]
    public void Indicators_ReturnNullWhenHistoryIsInsufficient()
    {
        var bars = CreateBars(10);

        Assert.Null(TechnicalIndicators.RelativeStrengthIndex(bars));
        Assert.Null(TechnicalIndicators.Macd(bars));
        Assert.Null(TechnicalIndicators.AverageTrueRange(bars));
        Assert.Null(TechnicalIndicators.RelativeVolume(bars));
    }

    [Fact]
    public async Task Screener_LabelsDemoDataAndDoesNotInventNewsSentiment()
    {
        var stock = (await new DemoMarketDataProvider().LoadAsync(CancellationToken.None))[0];
        var result = new ScreeningEngine().Evaluate(stock);

        Assert.Equal("DEMO", result.DataMode);
        Assert.Null(result.NewsSentiment);
        Assert.InRange(result.ResearchScore, 0, 100);
        Assert.Contains("RSI", result.Reason);
    }

    [Theory]
    [InlineData(true, false, "DEMO")]
    [InlineData(false, false, "HISTORICAL_CSV")]
    [InlineData(false, true, "DELAYED_EOD")]
    public void Screener_PreservesCatalogDataMode(bool demo, bool delayed, string expected)
    {
        var stock = new Stock { IsDemoData = demo, IsDelayedEod = delayed, Bars = CreateBars(50) };

        Assert.Equal(expected, new ScreeningEngine().Evaluate(stock).DataMode);
    }

    [Fact]
    public async Task CsvProvider_ValidatesAndImportsHistoricalBars()
    {
        const string csv = "Symbol,CompanyName,Sector,Date,Open,High,Low,Close,Volume\n" +
                           "TEST,Test Ltd,Technology,2026-01-02,10,12,9,11,1000";
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(csv));
        var provider = new CsvMarketDataProvider();

        var imported = await provider.ParseAsync(stream, CancellationToken.None);

        var stock = Assert.Single(imported);
        Assert.Equal("TEST", stock.Symbol);
        Assert.False(stock.IsDemoData);
        Assert.Equal(11m, stock.Bars[0].Close);
    }

    [Fact]
    public async Task CsvProvider_RejectsInvalidOhlcv()
    {
        const string csv = "Symbol,Date,Open,High,Low,Close,Volume\nTEST,2026-01-02,10,9,8,11,100";
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(csv));
        var provider = new CsvMarketDataProvider();

        await Assert.ThrowsAsync<InvalidDataException>(() => provider.ParseAsync(stream, CancellationToken.None));
    }

    private static List<DailyBar> CreateBars(int count) =>
        Enumerable.Range(0, count).Select(index => new DailyBar
        {
            Date = DateOnly.FromDateTime(DateTime.UtcNow.Date).AddDays(index),
            Open = 100 + index,
            High = 102 + index,
            Low = 98 + index,
            Close = 100 + index,
            Volume = 100
        }).ToList();
}
