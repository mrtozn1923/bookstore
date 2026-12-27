using Bookstore.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bookstore.Data.Configurations;

public class SupplierPriceConfiguration : IEntityTypeConfiguration<SupplierPrice>
{
    public void Configure(EntityTypeBuilder<SupplierPrice> b)
    {
        b.ToTable("SupplierPrices", "catalog", t => t.IsTemporal(p =>
        {
            p.HasPeriodStart(x => x.ValidFrom);
            p.HasPeriodEnd(x => x.ValidTo);
        }));
        b.Property(x => x.Isbn).HasMaxLength(13).IsFixedLength().IsUnicode(false);
        b.Property(x => x.Cost).HasPrecision(10, 2);
        b.HasIndex(x => x.Isbn).IsUnique();
    }
}
