using StockWatch.Api.MarketData;

namespace StockWatch.Tests;

public sealed class GrowwTests
{
    [Fact]
    public async Task QuoteUsesAuthenticatedNseCashEndpointAndExchangeTimestamp()
    {
        using var client = new HttpClient(new Stub()) { BaseAddress = new Uri("https://api.groww.in/") };
        var trade = await GrowwQuotes.ReadAsync(client, "fixture", "M&M", CancellationToken.None);
        Assert.Equal(149.5m, trade.Price);
        Assert.Equal(1633072800000, trade.TradedAtUtc.ToUnixTimeMilliseconds());
    }

    private sealed class Stub : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal("Bearer fixture", request.Headers.Authorization?.ToString());
            Assert.Equal("1.0", request.Headers.GetValues("X-API-VERSION").Single());
            Assert.Equal("/v1/live-data/quote?exchange=NSE&segment=CASH&trading_symbol=M%26M", request.RequestUri!.PathAndQuery);
            return Task.FromResult(new HttpResponseMessage
            {
                Content = new StringContent("""{"status":"SUCCESS","payload":{"last_price":149.5,"last_trade_time":1633072800000}}""")
            });
        }
    }
}
