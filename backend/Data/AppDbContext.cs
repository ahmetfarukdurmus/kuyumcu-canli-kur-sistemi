using KuyumcuKur.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace KuyumcuKur.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<MarketItem> MarketItems => Set<MarketItem>();
    public DbSet<DataSource> DataSources => Set<DataSource>();
    public DbSet<MarginRule> MarginRules => Set<MarginRule>();
    public DbSet<CurrentRate> CurrentRates => Set<CurrentRate>();
    public DbSet<PriceHistory> PriceHistories => Set<PriceHistory>();
    public DbSet<BilsoftStockRecord> BilsoftStocks => Set<BilsoftStockRecord>();
    public DbSet<BilsoftInvoiceRecord> BilsoftInvoices => Set<BilsoftInvoiceRecord>();
    public DbSet<PosSettingProfile> PosSettingProfiles => Set<PosSettingProfile>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<MarketItem>(entity =>
        {
            entity.HasIndex(e => e.Code).IsUnique();
            entity.HasIndex(e => new { e.Category, e.SortOrder });
        });

        modelBuilder.Entity<DataSource>(entity =>
        {
            entity.HasIndex(e => e.Priority);
        });

        modelBuilder.Entity<MarginRule>(entity =>
        {
            entity.HasIndex(e => e.ItemId).IsUnique();
            entity.HasOne(e => e.MarketItem)
                .WithOne(m => m.MarginRule)
                .HasForeignKey<MarginRule>(e => e.ItemId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CurrentRate>(entity =>
        {
            entity.HasKey(e => e.ItemId);
            entity.HasOne(e => e.MarketItem)
                .WithOne(m => m.CurrentRate)
                .HasForeignKey<CurrentRate>(e => e.ItemId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.DataSource)
                .WithMany()
                .HasForeignKey(e => e.SourceId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PriceHistory>(entity =>
        {
            entity.HasIndex(e => new { e.ItemId, e.RecordedAt });
            entity.HasOne(e => e.MarketItem)
                .WithMany(m => m.PriceHistories)
                .HasForeignKey(e => e.ItemId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BilsoftStockRecord>(entity =>
        {
            entity.HasIndex(e => e.Kod).IsUnique();
        });

        modelBuilder.Entity<BilsoftInvoiceRecord>(entity =>
        {
            entity.HasIndex(e => e.EvrakNo).IsUnique();
            entity.HasIndex(e => e.FatTarih);
        });

        modelBuilder.Entity<PosSettingProfile>(entity =>
        {
            entity.HasIndex(e => e.IsDefault);
        });
    }
}
