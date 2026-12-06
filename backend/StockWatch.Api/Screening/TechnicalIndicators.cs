using StockWatch.Api.Domain;

namespace StockWatch.Api.Screening;

public static class TechnicalIndicators
{
    public static decimal? SimpleMovingAverage(IReadOnlyList<DailyBar> bars, int period)
    {
        if (period <= 0 || bars.Count < period)
            return null;
        return bars.Skip(bars.Count - period).Average(bar => bar.Close);
    }

    public static decimal? RelativeStrengthIndex(IReadOnlyList<DailyBar> bars, int period = 14)
    {
        if (period <= 0 || bars.Count <= period)
            return null;

        var changes = bars.Skip(bars.Count - period - 1).Select(bar => bar.Close).ToArray();
        var gains = 0m;
        var losses = 0m;
        for (var index = 1; index < changes.Length; index++)
        {
            var change = changes[index] - changes[index - 1];
            if (change > 0) gains += change;
            else losses -= change;
        }

        if (losses == 0)
            return gains == 0 ? 50 : 100;
        var averageGain = gains / period;
        var averageLoss = losses / period;
        return 100 - 100 / (1 + averageGain / averageLoss);
    }

    public static decimal? Macd(IReadOnlyList<DailyBar> bars, int fastPeriod = 12, int slowPeriod = 26)
    {
        if (fastPeriod <= 0 || slowPeriod <= fastPeriod || bars.Count < slowPeriod)
            return null;

        var closes = bars.Select(bar => bar.Close).ToArray();
        return ExponentialMovingAverage(closes, fastPeriod) - ExponentialMovingAverage(closes, slowPeriod);
    }

    public static decimal? AverageTrueRange(IReadOnlyList<DailyBar> bars, int period = 14)
    {
        if (period <= 0 || bars.Count <= period)
            return null;

        var ranges = new List<decimal>(period);
        for (var index = bars.Count - period; index < bars.Count; index++)
        {
            var previousClose = bars[index - 1].Close;
            ranges.Add(Math.Max(
                bars[index].High - bars[index].Low,
                Math.Max(Math.Abs(bars[index].High - previousClose), Math.Abs(bars[index].Low - previousClose))));
        }
        return ranges.Average();
    }

    public static decimal? RelativeVolume(IReadOnlyList<DailyBar> bars, int period = 20)
    {
        if (period <= 0 || bars.Count <= period)
            return null;
        var previousAverage = bars.Skip(bars.Count - period - 1).Take(period).Average(bar => (decimal)bar.Volume);
        return previousAverage == 0 ? null : bars[^1].Volume / previousAverage;
    }

    private static decimal ExponentialMovingAverage(IReadOnlyList<decimal> values, int period)
    {
        var multiplier = 2m / (period + 1);
        var ema = values.Take(period).Average();
        foreach (var value in values.Skip(period))
            ema = (value - ema) * multiplier + ema;
        return ema;
    }
}
