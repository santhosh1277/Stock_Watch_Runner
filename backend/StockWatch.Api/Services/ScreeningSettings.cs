using System.Globalization;
using System.Text.RegularExpressions;

namespace StockWatch.Api.Services;

public sealed class ScreeningSettings
{
    public ScreeningSettings(IConfiguration configuration)
    {
        Provider = configuration["MarketData:Provider"]?.Trim().ToLowerInvariant() ?? "demo";
        DataMode = Provider switch
        {
            "demo" => "DEMO",
            "csv" => "HISTORICAL_CSV",
            "httpcsv" => "DELAYED_EOD",
            _ => throw new InvalidOperationException("Unsupported MarketData:Provider.")
        };
        Universe = (configuration["Screening:Symbols"] ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(symbol => symbol.ToUpperInvariant()).ToHashSet(StringComparer.Ordinal);
        if (Universe.Any(symbol => !Regex.IsMatch(symbol, "^[A-Z0-9&-]{1,20}$")))
            throw new InvalidOperationException("Screening:Symbols contains an invalid equity symbol.");

        MinimumScore = configuration.GetValue("Screening:MinimumScore", 60m);
        MinimumHistory = configuration.GetValue("Screening:MinimumHistory", 50);
        RetryMinutes = configuration.GetValue("Screening:RetryMinutes", 5);
        if (!TimeOnly.TryParseExact(configuration["Screening:PublishAfterIst"] ?? "16:30", "HH:mm",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var publishAfter) ||
            publishAfter < new TimeOnly(15, 30) || MinimumScore is < 0 or > 100 ||
            MinimumHistory is < 50 or > 1000 || RetryMinutes is < 1 or > 60)
            throw new InvalidOperationException("Invalid screening time, minimum score, history, or retry interval.");
        PublishAfter = publishAfter;
        Enabled = configuration.GetValue("Screening:Enabled", true) &&
            (Provider != "demo" || configuration.GetValue("MarketData:UseDemoData", true));
    }

    public string Provider { get; }
    public string DataMode { get; }
    public IReadOnlySet<string> Universe { get; }
    public decimal MinimumScore { get; }
    public int MinimumHistory { get; }
    public int RetryMinutes { get; }
    public TimeOnly PublishAfter { get; }
    public bool Enabled { get; }
}
