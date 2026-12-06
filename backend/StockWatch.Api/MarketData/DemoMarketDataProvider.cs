using StockWatch.Api.Domain;

namespace StockWatch.Api.MarketData;

public sealed class DemoMarketDataProvider : IMarketDataProvider
{
    private static readonly (string Symbol, string Name, string Sector, decimal StartPrice, decimal Trend)[] Samples =
    [
        ("DEMO01", "Demo Industrials Ltd.", "Industrials", 420m, 0.0014m),
        ("DEMO02", "Demo Consumer Ltd.", "Consumer", 285m, 0.0007m),
        ("DEMO03", "Demo Technology Ltd.", "Technology", 860m, 0.0018m),
        ("DEMO04", "Demo Healthcare Ltd.", "Healthcare", 610m, -0.0002m),
        ("DEMO05", "Demo Energy Ltd.", "Energy", 340m, 0.0011m),
        ("DEMO06", "Demo Finance Ltd.", "Financials", 525m, -0.0007m)
    ];

    public Task<IReadOnlyList<Stock>> LoadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var stocks = Samples.Select((sample, stockIndex) =>
        {
            var bars = new List<DailyBar>();
            var date = DateOnly.FromDateTime(DateTime.UtcNow);
            var day = 0;
            while (bars.Count < 240)
            {
                if (date.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday)
                {
                    var wave = (decimal)Math.Sin(day / 9d) * 0.012m;
                    var close = sample.StartPrice * (1 + sample.Trend * day + wave);
                    var priorClose = bars.Count == 0 ? close * 0.99m : bars[^1].Close;
                    var volume = 400_000L + (long)(Math.Abs(Math.Sin(day * 1.7 + stockIndex)) * 300_000);
                    if (day % 31 == 0) volume *= 2;
                    bars.Add(new DailyBar
                    {
                        Date = date,
                        Open = priorClose,
                        High = Math.Max(priorClose, close) * 1.01m,
                        Low = Math.Min(priorClose, close) * 0.99m,
                        Close = close,
                        Volume = volume
                    });
                    day++;
                }
                date = date.AddDays(-1);
            }

            return new Stock
            {
                Symbol = sample.Symbol,
                CompanyName = sample.Name,
                Sector = sample.Sector,
                MarketCapCrores = 12_500m + stockIndex * 7_000m,
                PeRatio = 18m + stockIndex * 3m,
                PbRatio = 2m + stockIndex * 0.4m,
                ReturnOnEquity = 9m + stockIndex * 4m,
                DebtToEquity = 0.2m + stockIndex * 0.25m,
                IsDemoData = true,
                UpdatedAtUtc = DateTimeOffset.UtcNow,
                Bars = bars.OrderBy(bar => bar.Date).ToList()
            };
        }).ToArray();

        return Task.FromResult<IReadOnlyList<Stock>>(stocks);
    }
}
