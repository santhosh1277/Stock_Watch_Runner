using Microsoft.EntityFrameworkCore;
using StockWatch.Api.Domain;

namespace StockWatch.Api.Data;

public sealed class StockWatchDbContext(DbContextOptions<StockWatchDbContext> options) : DbContext(options)
{
    public DbSet<Stock> Stocks => Set<Stock>();
    public DbSet<DailyBar> DailyBars => Set<DailyBar>();
    public DbSet<WatchlistItem> Watchlist => Set<WatchlistItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Stock>(entity =>
        {
            entity.HasKey(stock => stock.Symbol);
            entity.Property(stock => stock.Symbol).HasMaxLength(20);
            entity.Property(stock => stock.CompanyName).HasMaxLength(160);
            entity.Property(stock => stock.Sector).HasMaxLength(100);
            entity.Property(stock => stock.MarketCapCrores).HasPrecision(18, 2);
            entity.Property(stock => stock.PeRatio).HasPrecision(10, 2);
            entity.Property(stock => stock.PbRatio).HasPrecision(10, 2);
            entity.Property(stock => stock.ReturnOnEquity).HasPrecision(8, 2);
            entity.Property(stock => stock.DebtToEquity).HasPrecision(10, 2);
            entity.HasMany(stock => stock.Bars)
                .WithOne()
                .HasForeignKey(bar => bar.StockSymbol)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DailyBar>(entity =>
        {
            entity.HasIndex(bar => new { bar.StockSymbol, bar.Date }).IsUnique();
            entity.Property(bar => bar.Open).HasPrecision(18, 4);
            entity.Property(bar => bar.High).HasPrecision(18, 4);
            entity.Property(bar => bar.Low).HasPrecision(18, 4);
            entity.Property(bar => bar.Close).HasPrecision(18, 4);
        });

        modelBuilder.Entity<WatchlistItem>(entity =>
        {
            entity.HasIndex(item => item.Symbol).IsUnique();
            entity.Property(item => item.Symbol).HasMaxLength(20);
        });
    }
}
