using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using StockWatch.Api.Data;
using StockWatch.Api.Domain;
using StockWatch.Api.MarketData;
using StockWatch.Api.Screening;
using StockWatch.Api.Services;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("StockWatch")
    ?? "Host=localhost;Port=5432;Database=stockwatch";
var databaseStartupSeconds = builder.Configuration.GetValue("Database:StartupTimeoutSeconds", 20);
if (databaseStartupSeconds <= 0)
    throw new InvalidOperationException("Database:StartupTimeoutSeconds must be positive.");
var screeningSettings = new ScreeningSettings(builder.Configuration);
var dataProvider = screeningSettings.Provider;
builder.Services.AddSingleton(screeningSettings);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ScreeningSnapshotStore>();
builder.Services.AddScoped<SnapshotBuilder>();
builder.Services.AddScoped<FeedStockCatalog>();

builder.Services.AddDbContext<StockWatchDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddScoped<ScreeningEngine>();
builder.Services.AddScoped<CsvMarketDataProvider>();
builder.Services.AddSingleton<DemoMarketDataProvider>();
builder.Services.AddHttpClient<HttpCsvMarketDataProvider>()
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<IMarketDataProvider>(services => dataProvider switch
{
    "demo" => services.GetRequiredService<DemoMarketDataProvider>(),
    "csv" => services.GetRequiredService<CsvMarketDataProvider>(),
    "httpcsv" => services.GetRequiredService<HttpCsvMarketDataProvider>(),
    _ => throw new InvalidOperationException($"Unsupported market data provider: {dataProvider}.")
});
builder.Services.AddSingleton<IndianMarketCalendar>();
builder.Services.AddHostedService<DailyScreeningService>();
builder.Services.AddHttpClient("Groww", client =>
{
    client.BaseAddress = new Uri("https://api.groww.in/");
    client.Timeout = TimeSpan.FromSeconds(5);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<GrowwQuotes>();
builder.Services.AddHostedService(services => services.GetRequiredService<GrowwQuotes>());
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.WithOrigins(builder.Configuration["Frontend:Origin"] ?? "http://localhost:5173")
        .WithExposedHeaders("ETag", "Retry-After")
        .AllowAnyHeader()
        .AllowAnyMethod()));
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await context.Response.WriteAsJsonAsync(new { error = "An unexpected server error occurred." });
}));
app.UseCors();

var frontendPath = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "..", "..", "frontend", "dist"));
if (app.Environment.IsDevelopment() && File.Exists(Path.Combine(frontendPath, "index.html")))
{
    var frontendFiles = new PhysicalFileProvider(frontendPath);
    app.Lifetime.ApplicationStopped.Register(frontendFiles.Dispose);
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = frontendFiles });
    app.UseStaticFiles(new StaticFileOptions { FileProvider = frontendFiles });
}
else if (app.Environment.IsDevelopment())
{
    app.MapGet("/", () => Results.Redirect("/api/health"));
}

if (!await DatabaseStartup.WaitAsync(connectionString, TimeSpan.FromSeconds(databaseStartupSeconds), app.Logger))
{
    await app.DisposeAsync();
    Environment.ExitCode = 1;
    return;
}

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<StockWatchDbContext>();
    await db.Database.MigrateAsync();

    if (await db.Stocks.CountAsync() == 0 && dataProvider == "demo" &&
        builder.Configuration.GetValue("MarketData:UseDemoData", true))
    {
        var provider = scope.ServiceProvider.GetRequiredService<IMarketDataProvider>();
        db.Stocks.AddRange(await provider.LoadAsync(CancellationToken.None));
        await db.SaveChangesAsync();
    }

    if (dataProvider == "csv" && !screeningSettings.Enabled && await db.Stocks.CountAsync() == 0)
    {
        var provider = scope.ServiceProvider.GetRequiredService<IMarketDataProvider>();
        try
        {
            db.Stocks.AddRange(await provider.LoadAsync(CancellationToken.None));
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException)
        {
            app.Logger.LogWarning("CSV catalog seeding failed ({ErrorType}). Screening will retry independently.",
                exception.GetType().Name);
        }
        await db.SaveChangesAsync();
    }
}

app.MapGet("/api/screening/latest", ScreeningEndpoints.GetLatest);
app.MapGet("/api/quotes/groww", (GrowwQuotes quotes, HttpResponse response) =>
{
    response.Headers.CacheControl = "no-store";
    return Results.Ok(quotes.Latest);
});

app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));

app.MapGet("/api/market/overview", async (StockWatchDbContext db, ScreeningEngine screener, CancellationToken cancellationToken) =>
{
    var stocks = await db.Stocks.Include(stock => stock.Bars).ToListAsync(cancellationToken);
    var screened = stocks.Select(screener.Evaluate).ToArray();
    var modes = screened.Select(stock => stock.DataMode).Distinct().ToArray();
    var mode = modes.Length > 1 ? "MIXED" :
        modes.SingleOrDefault() switch { "DELAYED_EOD" => "DELAYED_EOD", "HISTORICAL_CSV" => "HISTORICAL", _ => "DEMO" };
    return Results.Ok(new MarketOverview(
        screened.Length,
        screened.Count(stock => stock.DailyChangePercent > 0),
        screened.Count(stock => stock.DailyChangePercent < 0),
        screened.Count(stock => stock.DailyChangePercent == 0),
        screened.AverageOrDefault(stock => stock.DailyChangePercent),
        mode,
        DateTimeOffset.UtcNow));
});

app.MapGet("/api/stocks", async (
    StockWatchDbContext db,
    ScreeningEngine screener,
    string? search,
    string? sector,
    string? risk,
    decimal? minScore,
    string? sort,
    int? page,
    int? pageSize,
    CancellationToken cancellationToken) =>
{
    var entities = await db.Stocks.Include(stock => stock.Bars).ToListAsync(cancellationToken);
    var stocks = entities.Select(screener.Evaluate);
    if (!string.IsNullOrWhiteSpace(search))
        stocks = stocks.Where(stock => stock.Symbol.Contains(search, StringComparison.OrdinalIgnoreCase) ||
            stock.CompanyName.Contains(search, StringComparison.OrdinalIgnoreCase));
    if (!string.IsNullOrWhiteSpace(sector))
        stocks = stocks.Where(stock => stock.Sector.Equals(sector, StringComparison.OrdinalIgnoreCase));
    if (!string.IsNullOrWhiteSpace(risk) && Enum.TryParse<RiskLevel>(risk, true, out var riskLevel))
        stocks = stocks.Where(stock => stock.Risk == riskLevel);
    if (minScore.HasValue)
        stocks = stocks.Where(stock => stock.ResearchScore >= minScore.Value);

    stocks = sort?.ToLowerInvariant() switch
    {
        "symbol" => stocks.OrderBy(stock => stock.Symbol),
        "change" => stocks.OrderByDescending(stock => stock.DailyChangePercent),
        _ => stocks.OrderByDescending(stock => stock.ResearchScore)
    };

    var safePage = Math.Max(page ?? 1, 1);
    var safePageSize = Math.Clamp(pageSize is null or 0 ? 50 : pageSize.Value, 1, 100);
    var offset = (int)Math.Min(int.MaxValue, (long)(safePage - 1) * safePageSize);
    var all = stocks.ToArray();
    return Results.Ok(new PagedResult<StockScreeningResult>(
        all.Skip(offset).Take(safePageSize).ToArray(),
        all.Length,
        safePage,
        safePageSize));
});

app.MapGet("/api/stocks/{symbol}", async (
    string symbol,
    StockWatchDbContext db,
    ScreeningEngine screener,
    CancellationToken cancellationToken) =>
{
    var stock = await db.Stocks.Include(item => item.Bars)
        .FirstOrDefaultAsync(item => item.Symbol == symbol.ToUpperInvariant(), cancellationToken);
    return stock is null
        ? Results.NotFound(new { error = "Stock not found." })
        : Results.Ok(new StockDetail(screener.Evaluate(stock), stock.Bars.OrderBy(bar => bar.Date).ToArray()));
});

app.MapGet("/api/watchlist", async (StockWatchDbContext db, CancellationToken cancellationToken) =>
    Results.Ok(await db.Watchlist.AsNoTracking().OrderBy(item => item.AddedAtUtc).ToArrayAsync(cancellationToken)));

app.MapPost("/api/watchlist/{symbol}", async (
    string symbol,
    StockWatchDbContext db,
    CancellationToken cancellationToken) =>
{
    var normalizedSymbol = symbol.Trim().ToUpperInvariant();
    if (!await db.Stocks.AnyAsync(stock => stock.Symbol == normalizedSymbol, cancellationToken))
        return Results.NotFound(new { error = "Stock not found." });

    if (!await db.Watchlist.AnyAsync(item => item.Symbol == normalizedSymbol, cancellationToken))
    {
        db.Watchlist.Add(new WatchlistItem { Symbol = normalizedSymbol, AddedAtUtc = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(cancellationToken);
    }

    return Results.Ok(new { symbol = normalizedSymbol });
});

app.MapDelete("/api/watchlist/{symbol}", async (
    string symbol,
    StockWatchDbContext db,
    CancellationToken cancellationToken) =>
{
    var item = await db.Watchlist.FirstOrDefaultAsync(entry => entry.Symbol == symbol.ToUpperInvariant(), cancellationToken);
    if (item is not null)
    {
        db.Watchlist.Remove(item);
        await db.SaveChangesAsync(cancellationToken);
    }
    return Results.NoContent();
});

app.MapPost("/api/import/csv", async (
    IFormFile file,
    CsvMarketDataProvider provider,
    StockWatchDbContext db,
    CancellationToken cancellationToken) =>
{
    if (file.Length == 0 || file.Length > 10 * 1024 * 1024)
        return Results.BadRequest(new { error = "Upload a non-empty CSV file smaller than 10 MB." });

    await using var stream = file.OpenReadStream();
    var stocks = await provider.ParseAsync(stream, cancellationToken);
    if (stocks.Count == 0)
        return Results.BadRequest(new { error = "No valid historical rows were found." });

    foreach (var stock in stocks)
    {
        var existing = await db.Stocks.Include(item => item.Bars)
            .FirstOrDefaultAsync(item => item.Symbol == stock.Symbol, cancellationToken);
        if (existing is null)
        {
            db.Stocks.Add(stock);
            continue;
        }

        if (existing.IsDelayedEod)
            return Results.Conflict(new { error = "This symbol is managed by the delayed market data feed." });

        existing.CompanyName = stock.CompanyName;
        existing.Sector = stock.Sector;
        existing.IsDemoData = false;
        existing.UpdatedAtUtc = DateTimeOffset.UtcNow;
        foreach (var bar in stock.Bars)
        {
            if (existing.Bars.All(item => item.Date != bar.Date))
                existing.Bars.Add(bar);
        }
    }
    await db.SaveChangesAsync(cancellationToken);
    return Results.Ok(new { importedStocks = stocks.Count, dataMode = "HISTORICAL_CSV" });
}).DisableAntiforgery();

app.Run();

public partial class Program;

internal static class EnumerableExtensions
{
    public static decimal AverageOrDefault<T>(this IEnumerable<T> items, Func<T, decimal> selector)
    {
        var values = items.Select(selector).ToArray();
        return values.Length == 0 ? 0 : values.Average();
    }
}
