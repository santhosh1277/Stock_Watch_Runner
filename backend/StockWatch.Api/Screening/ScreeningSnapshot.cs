using StockWatch.Api.Domain;
using StockWatch.Api.Services;

namespace StockWatch.Api.Screening;

public sealed record RankedStock(int Rank, StockScreeningResult Stock);
public sealed record ScreeningSnapshot(
    Guid Id, DateTimeOffset PublishedAtUtc, DateOnly SessionDate, string DataMode,
    int UniverseSize, int CurrentSymbolCount, IReadOnlyList<string> ExcludedSymbols,
    IReadOnlyList<RankedStock> Candidates);

public sealed class ScreeningSnapshotStore
{
    private ScreeningSnapshot? _latest;

    public ScreeningSnapshot? Latest => Volatile.Read(ref _latest);
    public void Publish(ScreeningSnapshot snapshot) => Volatile.Write(ref _latest, snapshot);
}

public sealed class SnapshotBuilder(ScreeningEngine engine, IndianMarketCalendar calendar)
{
    public ScreeningSnapshot? Build(
        IReadOnlyList<Stock> history, IReadOnlySet<string> universe, DateOnly expectedSession,
        DateTimeOffset now, string dataMode, decimal minimumScore, int minimumHistory)
    {
        var stocks = history.Where(stock => universe.Count == 0 || universe.Contains(stock.Symbol))
            .Select(stock => (Stock: stock, Bars: stock.Bars.Where(bar => bar.Date <= expectedSession && calendar.IsTradingDay(bar.Date))
                .OrderBy(bar => bar.Date).ToList()))
            .Where(item => item.Bars.Count > 0).ToArray();
        if (stocks.Length == 0)
            return null;

        var session = stocks.Max(item => item.Bars[^1].Date);
        var current = stocks.Where(item => item.Bars[^1].Date == session).ToArray();
        var eligible = current.Where(item => item.Bars.Count >= minimumHistory).ToArray();
        var included = eligible.Select(item => item.Stock.Symbol).ToHashSet(StringComparer.Ordinal);
        IEnumerable<string> symbols = universe.Count == 0 ? history.Select(stock => stock.Symbol) : universe;
        var excluded = symbols.Distinct(StringComparer.Ordinal).Where(symbol => !included.Contains(symbol))
            .Order(StringComparer.Ordinal).ToArray();
        var ranked = eligible.Select(item => engine.Evaluate(item.Stock, item.Bars) with { DataMode = dataMode })
            .Where(stock => stock.ResearchScore >= minimumScore)
            .OrderByDescending(stock => stock.ResearchScore)
            .ThenBy(stock => stock.Risk)
            .ThenBy(stock => stock.Symbol, StringComparer.Ordinal)
            .Select((stock, index) => new RankedStock(index + 1, stock))
            .ToArray();

        return new ScreeningSnapshot(Guid.NewGuid(), now, session, dataMode, included.Count + excluded.Length,
            current.Length, excluded, ranked);
    }
}
