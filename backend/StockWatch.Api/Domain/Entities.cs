namespace StockWatch.Api.Domain;

public sealed class Stock
{
    public string Symbol { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public string Sector { get; set; } = "";
    public decimal? MarketCapCrores { get; set; }
    public decimal? PeRatio { get; set; }
    public decimal? PbRatio { get; set; }
    public decimal? ReturnOnEquity { get; set; }
    public decimal? DebtToEquity { get; set; }
    public bool IsDemoData { get; set; }
    public bool IsDelayedEod { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public List<DailyBar> Bars { get; set; } = [];
}

public sealed class DailyBar
{
    public int Id { get; set; }
    public string StockSymbol { get; set; } = "";
    public DateOnly Date { get; set; }
    public decimal Open { get; set; }
    public decimal High { get; set; }
    public decimal Low { get; set; }
    public decimal Close { get; set; }
    public long Volume { get; set; }
}

public sealed class WatchlistItem
{
    public int Id { get; set; }
    public string Symbol { get; set; } = "";
    public DateTimeOffset AddedAtUtc { get; set; }
}
