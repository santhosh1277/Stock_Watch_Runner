using System.Net.Http.Headers;
using StockWatch.Api.Domain;

namespace StockWatch.Api.MarketData;

public sealed class HttpCsvMarketDataProvider(
    HttpClient client, IConfiguration configuration, CsvMarketDataProvider csv) : IMarketDataProvider
{
    private const int MaxBytes = 10 * 1024 * 1024;

    public async Task<IReadOnlyList<Stock>> LoadAsync(CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(configuration["MarketData:FeedUrl"], UriKind.Absolute, out var url) ||
            url.Scheme != Uri.UriSchemeHttps || url.UserInfo.Length != 0)
            throw new InvalidOperationException("Set MarketData:FeedUrl to an HTTPS CSV endpoint.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        cancellationToken = timeout.Token;
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        var token = configuration["MarketData:FeedToken"];
        if (!string.IsNullOrWhiteSpace(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > MaxBytes)
            throw new InvalidDataException("Market data response exceeds 10 MB.");

        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var payload = new MemoryStream();
        var buffer = new byte[8192];
        int count;
        while ((count = await source.ReadAsync(buffer, cancellationToken)) != 0)
        {
            if (payload.Length + count > MaxBytes)
                throw new InvalidDataException("Market data response exceeds 10 MB.");
            payload.Write(buffer, 0, count);
        }
        payload.Position = 0;
        return await csv.ParseAsync(payload, cancellationToken);
    }
}
