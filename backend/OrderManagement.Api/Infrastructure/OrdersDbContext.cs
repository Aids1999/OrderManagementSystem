using Microsoft.EntityFrameworkCore;
using OrderManagement.Api.Domain;

namespace OrderManagement.Api.Infrastructure;

public sealed class OrdersDbContext(DbContextOptions<OrdersDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var order = modelBuilder.Entity<Order>();
        order.ToTable("orders");
        order.Property(x => x.Id).HasColumnName("id").UseIdentityAlwaysColumn();
        order.Property(x => x.CustomerId).HasColumnName("customer_id");
        order.Property(x => x.ExecutorId).HasColumnName("executor_id");
        order.Property(x => x.Title).HasColumnName("title");
        order.Property(x => x.Description).HasColumnName("description");
        order.Property(x => x.Deadline).HasColumnName("deadline");
        order.Property(x => x.Price).HasColumnName("price").HasPrecision(12, 2);
        order.Property(x => x.Status).HasColumnName("status").HasConversion<string>();

        // PostgreSQL меняет xmin при обновлении строки. EF проверяет его при записи.
        order.Property<uint>("xmin").IsRowVersion();
    }
}
