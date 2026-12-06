using StockWatch.Api.Domain;

namespace StockWatch.Api.MarketData;

public interface IMarketDataProvider
{
    Task<IReadOnlyList<Stock>> LoadAsync(CancellationToken cancellationToken);
}
