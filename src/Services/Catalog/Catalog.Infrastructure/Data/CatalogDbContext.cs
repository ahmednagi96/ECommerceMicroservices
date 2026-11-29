using Microsoft.EntityFrameworkCore;
using Catalog.Domain.Catalog;


namespace Catalog.Infrastructure.Data;

public class CatalogDbContext : DbContext
{
    public CatalogDbContext(DbContextOptions<CatalogDbContext> options) : base(options)
    {
    }
    public DbSet<Product> Products { get; set; } = null!;

    public DbSet<StockReservation> StockReservations { get; set; } = null!;
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Product>()
            .Property(p => p.PriceVersion)
            .IsConcurrencyToken();

        modelBuilder.Entity<Product>()
            .Property(p => p.ImageUrl)
            .IsRequired(false);

        // 1) RowVersion: SQL Server updates it on every change (optimistic concurrency)
        modelBuilder.Entity<Product>()
            .Property(p => p.RowVersion)
            .IsRowVersion();


          modelBuilder.Entity<StockReservation>(b =>
        {
            b.ToTable("StockReservations");
            b.HasKey(r => r.Id);

            // 2) One reservation per order (idempotency safety net)
            b.HasIndex(r => r.OrderId).IsUnique();

            b.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(r => r.RejectionReason).HasMaxLength(500);

            // 3) Items ← StockReservationItems table owned by the reservation
            b.OwnsMany(r => r.Items, items =>
            {
                items.ToTable("StockReservationItems");
                items.WithOwner().HasForeignKey("ReservationId");
                items.Property<int>("Id");
                items.HasKey("Id");
            });

            // 4) Let EF write to _items, not Items
            b.Navigation(r => r.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
        });    
    
    }
}