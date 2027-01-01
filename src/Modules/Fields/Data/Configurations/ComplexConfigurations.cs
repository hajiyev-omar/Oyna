using Fields.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fields.Data.Configurations;

internal sealed class ComplexConfiguration : IEntityTypeConfiguration<Complex>
{
    public void Configure(EntityTypeBuilder<Complex> builder)
    {
        builder.ToTable("complexes", table =>
        {
            table.HasCheckConstraint("ck_hidden", "(hidden_at IS NULL) = (hide_reason IS NULL)");
            table.HasCheckConstraint("ck_hidden_until",
                "hidden_until IS NULL OR (hidden_at IS NOT NULL AND hidden_until > hidden_at)");
        });

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Name).IsRequired();
        builder.Property(c => c.CompanyName).IsRequired();
        builder.Property(c => c.Voen).IsRequired();
        builder.Property(c => c.Address).IsRequired();
        builder.Property(c => c.District).IsRequired();
        builder.Property(c => c.TimeZone).IsRequired();
        builder.Property(c => c.Location).HasColumnType("geography (point, 4326)").IsRequired();
        builder.Property<uint>("xmin").IsRowVersion();
        builder.HasOne<FieldApplication>().WithMany().HasForeignKey(c => c.ApplicationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(c => c.Fields).WithOne().HasForeignKey(f => f.ComplexId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(c => c.Hours).WithOne().HasForeignKey(h => h.ComplexId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(c => c.Photos).WithOne().HasForeignKey(p => p.ComplexId).OnDelete(DeleteBehavior.Cascade);

        // An application makes one complex, also when two approvals run together.
        builder.HasIndex(c => c.ApplicationId, "ux_complexes_application").HasDatabaseName("ux_complexes_application").IsUnique();
        builder.HasIndex(c => c.OwnerId, "ix_complexes_owner").HasDatabaseName("ix_complexes_owner");
    }
}

internal sealed class FieldConfiguration : IEntityTypeConfiguration<Field>
{
    public void Configure(EntityTypeBuilder<Field> builder)
    {
        builder.ToTable("fields", table =>
            table.HasCheckConstraint("ck_request", "(request_id IS NULL) = (request_hash IS NULL)"));
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.Name).IsRequired();
        builder.Property(f => f.Format).IsRequired();
        builder.Property(f => f.Surface).IsRequired();
        builder.Ignore(f => f.Look);
        builder.HasMany(f => f.Prices).WithOne().HasForeignKey(p => p.FieldId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(f => new { f.ComplexId, f.RequestId }, "ux_fields_request").HasDatabaseName("ux_fields_request").IsUnique();
    }
}

internal sealed class OpeningHoursConfiguration : IEntityTypeConfiguration<OpeningHours>
{
    public void Configure(EntityTypeBuilder<OpeningHours> builder)
    {
        builder.ToTable("opening_hours", table => table.HasCheckConstraint("ck_hours",
            "opens_at >= 0 AND opens_at < closes_at AND closes_at <= 1800 AND opens_at % 30 = 0 AND closes_at % 30 = 0"));
        builder.HasKey(h => new { h.ComplexId, h.Day });
        builder.Property(h => h.Day).HasConversion<string>();
    }
}

internal sealed class HourPriceConfiguration : IEntityTypeConfiguration<HourPrice>
{
    public void Configure(EntityTypeBuilder<HourPrice> builder)
    {
        // Overlapping cells are refused by ex_hour_prices_no_overlap, see the migration.
        builder.ToTable("hour_prices", table =>
        {
            table.HasCheckConstraint("ck_minutes",
                "from_minute >= 0 AND from_minute < to_minute AND to_minute <= 1800 "
                + "AND from_minute % 30 = 0 AND to_minute % 30 = 0");
            table.HasCheckConstraint("ck_price", "price_per_hour_minor > 0 AND price_per_hour_minor % 100 = 0");
        });
        builder.HasKey(p => new { p.FieldId, p.Day, p.FromMinute });
        builder.Property(p => p.Day).HasConversion<string>();
    }
}

internal sealed class PriceChangeConfiguration : IEntityTypeConfiguration<PriceChange>
{
    public void Configure(EntityTypeBuilder<PriceChange> builder)
    {
        // Append-only by tr_price_changes_append_only, see the migration.
        builder.ToTable("price_changes");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Number).UseIdentityAlwaysColumn();
        builder.Property(c => c.Before).HasColumnType("jsonb").IsRequired();
        builder.Property(c => c.After).HasColumnType("jsonb").IsRequired();
        builder.HasOne<Field>().WithMany().HasForeignKey(c => c.FieldId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ComplexPhotoConfiguration : IEntityTypeConfiguration<ComplexPhoto>
{
    public void Configure(EntityTypeBuilder<ComplexPhoto> builder)
    {
        builder.ToTable("complex_photos");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.StorageKey).IsRequired();
        builder.Property(p => p.ContentType).IsRequired();
    }
}
