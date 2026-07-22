using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderService.Domain.Entities;

namespace OrderService.Infrastructure.Persistence.Configurations;

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public static readonly Guid LaptopId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    public static readonly Guid KeyboardId = Guid.Parse("10000000-0000-0000-0000-000000000002");
    public static readonly Guid MouseId = Guid.Parse("10000000-0000-0000-0000-000000000003");

    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("Products");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Name)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(p => p.Description)
            .HasMaxLength(2000);

        builder.Property(p => p.Price)
            .IsRequired()
            .HasPrecision(18, 2);

        builder.Property(p => p.StockQuantity)
            .IsRequired();

        // Maps to Postgres's xmin system column, used as the optimistic-concurrency
        // token so stock updates fail fast under contention instead of overselling.
        builder.Property(p => p.RowVersion)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .IsRowVersion();

        builder.HasData(
            new { Id = LaptopId, Name = "Developer Laptop", Description = "A portable workstation for software development.", Price = 1499.00m, StockQuantity = 10 },
            new { Id = KeyboardId, Name = "Mechanical Keyboard", Description = "A compact mechanical keyboard.", Price = 129.00m, StockQuantity = 25 },
            new { Id = MouseId, Name = "Wireless Mouse", Description = "An ergonomic wireless mouse.", Price = 59.00m, StockQuantity = 40 });
    }
}
