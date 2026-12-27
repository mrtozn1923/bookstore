using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.Data.SqlTypes;
using Microsoft.EntityFrameworkCore;

namespace Bookstore.Ef11Lab;

public class BookSummary
{
    public int Id { get; set; }
    public string Title { get; set; } = null!;

    [Column(TypeName = "vector(3)")]
    public SqlVector<float> Embedding { get; set; }
}

public abstract class Payment
{
    public int Id { get; set; }
    public decimal Amount { get; set; }
    public required Payer Payer { get; set; }
}

public class CardPayment : Payment
{
    public string LastFourDigits { get; set; } = null!;
}

public class BankTransferPayment : Payment
{
    public string Reference { get; set; } = null!;
}

[ComplexType]
public class Payer
{
    public string Name { get; set; } = null!;
    public string City { get; set; } = null!;
}

public class LabContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<BookSummary> BookSummaries => Set<BookSummary>();
    public DbSet<Payment> Payments => Set<Payment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Payment>(b =>
        {
            b.UseTptMappingStrategy();
            b.Property(p => p.Amount).HasPrecision(18, 2);
            b.ComplexProperty(p => p.Payer, c => c.ToJson().HasColumnType("json"));
            b.HasIndex("Payer.City");
        });
        modelBuilder.Entity<CardPayment>();
        modelBuilder.Entity<BankTransferPayment>();
    }
}

// Same model plus a vector index. On SQL Server 2025 the index is a preview feature and makes the table read-only.
public class IndexedLabContext(DbContextOptions<IndexedLabContext> options) : LabContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<BookSummary>()
            .HasVectorIndex(b => b.Embedding)
            .HasMetric("cosine");
    }
}
