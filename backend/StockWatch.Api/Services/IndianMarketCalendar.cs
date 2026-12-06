using System.Globalization;

namespace StockWatch.Api.Services;

public sealed class IndianMarketCalendar(IConfiguration configuration)
{
    private static readonly TimeSpan IndiaUtcOffset = TimeSpan.FromMinutes(330);
    private readonly HashSet<DateOnly> _holidays = ReadDates(configuration["MarketCalendar:Holidays"]);
    private readonly HashSet<DateOnly> _specialSessions = ReadDates(configuration["MarketCalendar:SpecialSessions"]);

    public bool IsTradingDay(DateOnly date) =>
        _specialSessions.Contains(date) ||
        (date.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday && !_holidays.Contains(date));

    public DateOnly ExpectedSession(DateTimeOffset now, TimeOnly publishAfter)
    {
        var local = now.ToOffset(IndiaUtcOffset);
        var date = DateOnly.FromDateTime(local.DateTime);
        if (TimeOnly.FromDateTime(local.DateTime) < publishAfter)
            date = date.AddDays(-1);
        while (!IsTradingDay(date))
            date = date.AddDays(-1);
        return date;
    }

    private static HashSet<DateOnly> ReadDates(string? dates) =>
        (dates ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture)).ToHashSet();
}
