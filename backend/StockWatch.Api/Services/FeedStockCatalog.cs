using Microsoft.EntityFrameworkCore;
using StockWatch.Api.Data;
using StockWatch.Api.Domain;

namespace StockWatch.Api.Services;

public sealed class FeedStockCatalog(StockWatchDbContext db, IndianMarketCalendar calendar)
{
    public async Task SaveAsync(
        IReadOnlyList<Stock> history, IReadOnlySet<string> universe, DateOnly session, bool isDelayedEod,
        CancellationToken cancellationToken)
    {
        var current = history.Where(stock =>
                (universe.Count == 0 || universe.Contains(stock.Symbol)) &&
                stock.Bars.Any(bar => bar.Date == session))
            .ToArray();
        var symbols = current.Select(stock => stock.Symbol).ToArray();
        var existing = await db.Stocks.Where(stock => symbols.Contains(stock.Symbol)).Include(stock => stock.Bars)
            .ToDictionaryAsync(stock => stock.Symbol, cancellationToken);

        foreach (var incoming in current)
        {
            if (!existing.TryGetValue(incoming.Symbol, out var stock))
            {
                stock = new Stock { Symbol = incoming.Symbol };
                db.Stocks.Add(stock);
            }
            else if (!stock.IsDemoData && stock.IsDelayedEod == isDelayedEod &&
                     stock.Bars.Any(bar => bar.Date > session))
            {
                // A restart can see an older feed before the latest file is available again.
                continue;
            }

            stock.CompanyName = incoming.CompanyName;
            stock.Sector = incoming.Sector;
            stock.MarketCapCrores = incoming.MarketCapCrores;
            stock.PeRatio = incoming.PeRatio;
            stock.PbRatio = incoming.PbRatio;
            stock.ReturnOnEquity = incoming.ReturnOnEquity;
            stock.DebtToEquity = incoming.DebtToEquity;
            stock.IsDemoData = false;
            stock.IsDelayedEod = isDelayedEod;
            stock.UpdatedAtUtc = incoming.UpdatedAtUtc;

            var bars = stock.Bars.ToDictionary(bar => bar.Date);
            foreach (var input in incoming.Bars.Where(bar => bar.Date <= session && calendar.IsTradingDay(bar.Date)))
            {
                if (!bars.Remove(input.Date, out var stored))
                {
                    stored = new DailyBar { Date = input.Date };
                    stock.Bars.Add(stored);
                }

                stored.Open = input.Open;
                stored.High = input.High;
                stored.Low = input.Low;
                stored.Close = input.Close;
                stored.Volume = input.Volume;
            }

            db.DailyBars.RemoveRange(bars.Values);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
