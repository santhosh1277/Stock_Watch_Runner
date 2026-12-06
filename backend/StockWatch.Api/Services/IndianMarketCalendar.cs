namespace StockWatch.Api.Services;

public sealed class IndianMarketCalendar(IConfiguration configuration)
{
    private readonly HashSet<DateOnly> _holidays =
        (configuration["MarketCalendar:Holidays"] ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => DateOnly.TryParse(value, out var date) ? date : (DateOnly?)null)
            .Where(date => date.HasValue)
            .Select(date => date!.Value)
            .ToHashSet();

    public bool IsTradingDay(DateOnly date) =>
        date.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday && !_holidays.Contains(date);
}
