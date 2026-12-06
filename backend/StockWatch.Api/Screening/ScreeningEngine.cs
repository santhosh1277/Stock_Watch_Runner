using StockWatch.Api.Domain;

namespace StockWatch.Api.Screening;

public enum RiskLevel
{
    Low,
    Medium,
    High
}

public sealed record StockScreeningResult(
    string Symbol,
    string CompanyName,
    string Sector,
    decimal Price,
    decimal DailyChangePercent,
    decimal? MarketCapCrores,
    decimal? Rsi,
    decimal? RelativeVolume,
    decimal? Atr,
    decimal? FundamentalScore,
    decimal? NewsSentiment,
    decimal ResearchScore,
    RiskLevel Risk,
    string Reason,
    string DataMode,
    DateTimeOffset UpdatedAtUtc)
{
    public decimal? Sma20 { get; init; }
    public decimal? Sma50 { get; init; }
    public decimal? Sma200 { get; init; }
    public decimal? Macd { get; init; }
    public DateOnly? PriceSession { get; init; }
}

public sealed record StockDetail(StockScreeningResult Summary, IReadOnlyList<DailyBar> History);
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);
public sealed record MarketOverview(
    int StockCount,
    int Advances,
    int Declines,
    int Unchanged,
    decimal AverageDailyChangePercent,
    string DataMode,
    DateTimeOffset UpdatedAtUtc);

public sealed class ScreeningEngine
{
    private const int MinimumHistoryForFullScore = 200;

    public StockScreeningResult Evaluate(Stock stock) =>
        Evaluate(stock, stock.Bars.OrderBy(bar => bar.Date).ToArray());

    internal StockScreeningResult Evaluate(Stock stock, IReadOnlyList<DailyBar> bars)
    {
        var latest = bars.LastOrDefault();
        var previous = bars.Count > 1 ? bars[^2] : null;
        var change = latest is null || previous is null || previous.Close == 0
            ? 0
            : (latest.Close - previous.Close) / previous.Close * 100;
        var rsi = TechnicalIndicators.RelativeStrengthIndex(bars);
        var sma20 = TechnicalIndicators.SimpleMovingAverage(bars, 20);
        var sma50 = TechnicalIndicators.SimpleMovingAverage(bars, 50);
        var macd = TechnicalIndicators.Macd(bars);
        var atr = TechnicalIndicators.AverageTrueRange(bars);
        var relativeVolume = TechnicalIndicators.RelativeVolume(bars);

        decimal?[] technicalComponents =
        {
            latest is not null && sma20.HasValue ? latest.Close > sma20 ? 30m : 0m : null,
            sma20.HasValue && sma50.HasValue ? sma20 > sma50 ? 25m : 0m : null,
            macd.HasValue ? macd > 0 ? 25m : 0m : null,
            rsi.HasValue ? rsi is >= 45 and <= 70 ? 20m : 0m : null
        };
        var technical = technicalComponents.Where(value => value.HasValue).Select(value => value!.Value).ToArray();
        var technicalScore = technical.Length == 0 ? (decimal?)null : technical.Sum();

        decimal?[] fundamentalComponents =
        {
            stock.ReturnOnEquity.HasValue ? Math.Clamp(stock.ReturnOnEquity.Value * 2, 0, 100) : null,
            stock.DebtToEquity.HasValue ? Math.Clamp(100 - stock.DebtToEquity.Value * 30, 0, 100) : null,
            stock.PeRatio is > 0 ? Math.Clamp(100 - Math.Max(0, stock.PeRatio.Value - 15) * 2, 0, 100) : null,
            stock.PbRatio is > 0 ? Math.Clamp(100 - Math.Max(0, stock.PbRatio.Value - 2) * 15, 0, 100) : null
        };
        var fundamentals = fundamentalComponents.Where(value => value.HasValue).Select(value => value!.Value).ToArray();
        var fundamentalScore = fundamentals.Length < 3 ? (decimal?)null : fundamentals.Average();

        var components = new List<(decimal Weight, decimal Score)>();
        if (technicalScore.HasValue) components.Add((0.30m, technicalScore.Value));
        if (fundamentalScore.HasValue) components.Add((0.25m, fundamentalScore.Value));
        if (relativeVolume.HasValue) components.Add((0.20m, Math.Clamp(relativeVolume.Value * 50, 0, 100)));

        var availableWeight = components.Sum(component => component.Weight);
        var score = availableWeight == 0
            ? 0
            : components.Sum(component => component.Weight * component.Score) / availableWeight;
        var penalties = 0m;
        if (bars.Count < MinimumHistoryForFullScore) penalties += 15;
        if (!fundamentalScore.HasValue) penalties += 10;
        if (relativeVolume.HasValue && latest is not null && latest.Volume < 100_000) penalties += 10;
        if (atr.HasValue && latest is not null && latest.Close > 0 && atr.Value / latest.Close > 0.05m) penalties += 10;
        if (stock.DebtToEquity > 2) penalties += 10;
        score = Math.Clamp(score - penalties, 0, 100);

        var risk = bars.Count < 50 || (stock.DebtToEquity > 2) ||
                   (atr.HasValue && latest is not null && latest.Close > 0 && atr.Value / latest.Close > 0.05m)
            ? RiskLevel.High
            : !fundamentalScore.HasValue || bars.Count < MinimumHistoryForFullScore
                ? RiskLevel.Medium
                : RiskLevel.Low;

        var reason = string.Join(" ", new[]
        {
            rsi.HasValue ? $"RSI {rsi.Value:F0}" : "RSI unavailable",
            sma20.HasValue && latest is not null
                ? latest.Close > sma20 ? "price above 20-day average" : "price below 20-day average"
                : "moving-average history insufficient",
            relativeVolume.HasValue ? $"relative volume {relativeVolume.Value:F1}x" : "volume history insufficient",
            !fundamentalScore.HasValue ? "fundamentals unavailable" : "fundamental data available",
            bars.Count < MinimumHistoryForFullScore ? "less than 200 sessions of history" : ""
        }.Where(part => !string.IsNullOrWhiteSpace(part)));

        return new StockScreeningResult(
            stock.Symbol,
            stock.CompanyName,
            stock.Sector,
            latest?.Close ?? 0,
            change,
            stock.MarketCapCrores,
            rsi,
            relativeVolume,
            atr,
            fundamentalScore,
            null,
            score,
            risk,
            reason,
            stock.IsDemoData ? "DEMO" : stock.IsDelayedEod ? "DELAYED_EOD" : "HISTORICAL_CSV",
            stock.UpdatedAtUtc)
        {
            PriceSession = latest?.Date,
            Sma20 = sma20,
            Sma50 = sma50,
            Sma200 = TechnicalIndicators.SimpleMovingAverage(bars, 200),
            Macd = macd
        };
    }
}
