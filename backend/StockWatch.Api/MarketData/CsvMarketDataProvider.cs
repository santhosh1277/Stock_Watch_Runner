using System.Globalization;
using StockWatch.Api.Domain;

namespace StockWatch.Api.MarketData;

public sealed class CsvMarketDataProvider(IConfiguration configuration) : IMarketDataProvider
{
    public CsvMarketDataProvider() : this(new ConfigurationManager())
    {
    }

    public Task<IReadOnlyList<Stock>> LoadAsync(CancellationToken cancellationToken)
    {
        var path = configuration["MarketData:CsvPath"];
        if (string.IsNullOrWhiteSpace(path))
            throw new InvalidOperationException("MarketData:CsvPath must be set when using the CSV provider.");
        return LoadAsync(path, cancellationToken);
    }

    public async Task<IReadOnlyList<Stock>> LoadAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        return await ParseAsync(stream, cancellationToken);
    }

    public async Task<IReadOnlyList<Stock>> ParseAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(stream, leaveOpen: true);
        var headerLine = await reader.ReadLineAsync(cancellationToken);
        if (headerLine is null)
            throw new InvalidDataException("CSV file is empty.");

        var headers = ParseLine(headerLine).Select(header => header.Trim()).ToArray();
        var columns = headers.Select((header, index) => (header, index))
            .ToDictionary(item => item.header, item => item.index, StringComparer.OrdinalIgnoreCase);
        var required = new[] { "Symbol", "Date", "Open", "High", "Low", "Close", "Volume" };
        var missing = required.Where(column => !columns.ContainsKey(column)).ToArray();
        if (missing.Length > 0)
            throw new InvalidDataException($"Missing CSV columns: {string.Join(", ", missing)}.");

        var groups = new Dictionary<string, Stock>(StringComparer.OrdinalIgnoreCase);
        var sessions = new HashSet<(string Symbol, DateOnly Date)>();
        var lineNumber = 1;
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lineNumber++;
            if (string.IsNullOrWhiteSpace(line))
                continue;
            if (lineNumber > 100_001)
                throw new InvalidDataException("CSV file exceeds the 100,000 row limit.");

            var fields = ParseLine(line);
            string Value(string key) => fields[columns[key]].Trim();
            try
            {
                var symbol = Value("Symbol").ToUpperInvariant();
                if (symbol.Length is < 1 or > 20 || symbol.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '-' and not '&'))
                    throw new FormatException("Invalid stock symbol.");
                var date = DateOnly.Parse(Value("Date"), CultureInfo.InvariantCulture);
                var open = decimal.Parse(Value("Open"), CultureInfo.InvariantCulture);
                var high = decimal.Parse(Value("High"), CultureInfo.InvariantCulture);
                var low = decimal.Parse(Value("Low"), CultureInfo.InvariantCulture);
                var close = decimal.Parse(Value("Close"), CultureInfo.InvariantCulture);
                var volume = long.Parse(Value("Volume"), CultureInfo.InvariantCulture);
                if (open <= 0 || close <= 0 || low <= 0 || high < Math.Max(open, close) ||
                    low > Math.Min(open, close) || volume < 0)
                    throw new FormatException("OHLCV values are outside valid ranges.");

                if (!groups.TryGetValue(symbol, out var stock))
                {
                    stock = new Stock
                    {
                        Symbol = symbol,
                        CompanyName = OptionalValue(fields, columns, "CompanyName") is { Length: > 0 } name ? name : symbol,
                        Sector = OptionalValue(fields, columns, "Sector") is { Length: > 0 } sector ? sector : "Unclassified",
                        MarketCapCrores = OptionalDecimal(fields, columns, "MarketCapCrores"),
                        PeRatio = OptionalDecimal(fields, columns, "PeRatio"),
                        PbRatio = OptionalDecimal(fields, columns, "PbRatio"),
                        ReturnOnEquity = OptionalDecimal(fields, columns, "ReturnOnEquity"),
                        DebtToEquity = OptionalDecimal(fields, columns, "DebtToEquity"),
                        IsDemoData = false,
                        UpdatedAtUtc = DateTimeOffset.UtcNow
                    };
                    groups.Add(symbol, stock);
                }

                if (!sessions.Add((symbol, date)))
                    throw new FormatException("Duplicate symbol/date rows are not allowed.");
                stock.Bars.Add(new DailyBar { Date = date, Open = open, High = high, Low = low, Close = close, Volume = volume });
            }
            catch (Exception exception) when (exception is FormatException or IndexOutOfRangeException or OverflowException)
            {
                throw new InvalidDataException($"Invalid CSV data on line {lineNumber}: {exception.Message}", exception);
            }
        }

        return groups.Values.Select(stock =>
        {
            stock.Bars = stock.Bars.OrderBy(bar => bar.Date).ToList();
            return stock;
        }).ToArray();
    }

    private static decimal? OptionalDecimal(
        IReadOnlyList<string> fields, IReadOnlyDictionary<string, int> columns, string name) =>
        OptionalValue(fields, columns, name) is { Length: > 0 } value
            ? decimal.Parse(value, CultureInfo.InvariantCulture)
            : null;

    private static string OptionalValue(IReadOnlyList<string> fields, IReadOnlyDictionary<string, int> columns, string name) =>
        columns.TryGetValue(name, out var index) && index < fields.Count ? fields[index].Trim() : "";

    private static IReadOnlyList<string> ParseLine(string line)
    {
        var fields = new List<string>();
        var value = new System.Text.StringBuilder();
        var quoted = false;
        for (var index = 0; index < line.Length; index++)
        {
            var character = line[index];
            if (character == '"' && quoted && index + 1 < line.Length && line[index + 1] == '"')
            {
                value.Append('"');
                index++;
            }
            else if (character == '"')
                quoted = !quoted;
            else if (character == ',' && !quoted)
            {
                fields.Add(value.ToString());
                value.Clear();
            }
            else
                value.Append(character);
        }
        if (quoted)
            throw new InvalidDataException("CSV contains an unclosed quoted field.");
        fields.Add(value.ToString());
        return fields;
    }
}
