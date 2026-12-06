using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace StockWatch.Api.MarketData;

public sealed record GrowwTrade(string Symbol, decimal Price, DateTimeOffset TradedAtUtc);
public sealed record GrowwSnapshot(string Status, IReadOnlyList<GrowwTrade> Trades);

public sealed class GrowwQuotes(IHttpClientFactory clients, IConfiguration configuration) : BackgroundService
{
    private volatile GrowwSnapshot latest = new("disabled", []);
    public GrowwSnapshot Latest => latest;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var token = configuration["Groww:AccessToken"]?.Trim();
        if (string.IsNullOrEmpty(token)) return;
        var symbols = (configuration["Groww:Symbols"] ?? "RELIANCE,TCS,INFY")
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(symbol => symbol.ToUpperInvariant()).Distinct().ToArray();
        if (symbols.Length is < 1 or > 5 || symbols.Any(s => !Regex.IsMatch(s, "^[A-Z0-9&-]{1,20}$")))
        {
            latest = new("invalid_symbols", []);
            return;
        }

        latest = new("loading", []);
        while (!stoppingToken.IsCancellationRequested)
        {
            using var client = clients.CreateClient("Groww");
            var trades = new List<GrowwTrade>();
            var delay = TimeSpan.FromSeconds(15);
            foreach (var symbol in symbols)
            {
                try
                {
                    trades.Add(await ReadAsync(client, token, symbol, stoppingToken));
                }
                catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    latest = new("authorization_required", []);
                    return;
                }
                catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException
                    or TaskCanceledException or ArgumentOutOfRangeException or FormatException)
                {
                    stoppingToken.ThrowIfCancellationRequested();
                    delay = TimeSpan.FromMinutes(1);
                    if (ex is HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests }) break;
                }
            }
            latest = new(trades.Count == symbols.Length ? "ok" : "incomplete", trades.ToArray());
            await Task.Delay(delay, stoppingToken);
        }
    }

    public static async Task<GrowwTrade> ReadAsync(HttpClient client, string token, string symbol, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"v1/live-data/quote?exchange=NSE&segment=CASH&trading_symbol={Uri.EscapeDataString(symbol)}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("X-API-VERSION", "1.0");
        request.Headers.Accept.ParseAdd("application/json");
        using var response = await client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String || !status.ValueEquals("SUCCESS") ||
            !root.TryGetProperty("payload", out var payload) || payload.ValueKind != JsonValueKind.Object ||
            !payload.TryGetProperty("last_price", out var price) || price.ValueKind != JsonValueKind.Number ||
            !price.TryGetDecimal(out var value) || value <= 0 ||
            !payload.TryGetProperty("last_trade_time", out var time) || time.ValueKind != JsonValueKind.Number ||
            !time.TryGetInt64(out var epoch) || epoch <= 0)
            throw new InvalidDataException("Missing Groww trade data.");

        var tradedAt = epoch >= 1_000_000_000_000
            ? DateTimeOffset.FromUnixTimeMilliseconds(epoch) : DateTimeOffset.FromUnixTimeSeconds(epoch);
        return new GrowwTrade(symbol, value, tradedAt);
    }
}
