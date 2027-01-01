using System.Text.Json;
using Fields.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fields.Data.Configurations;

internal sealed class ComplexChangeConfiguration : IEntityTypeConfiguration<ComplexChange>
{
    public void Configure(EntityTypeBuilder<ComplexChange> builder)
    {
        builder.ToTable("complex_changes", table =>
        {
            table.HasCheckConstraint("ck_status", $"status IN ({string.Join(", ", Enum.GetNames<ChangeStatus>().Select(s => $"'{s}'"))})");
            table.HasCheckConstraint("ck_closed", "(status = 'Waiting') = (closed_at IS NULL)");
            table.HasCheckConstraint("ck_decided", "(status IN ('Approved', 'Rejected')) = (decided_by IS NOT NULL)");
            table.HasCheckConstraint("ck_reason", "(status = 'Rejected') = (reason IS NOT NULL)");
        });

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Number).UseIdentityAlwaysColumn();
        builder.Property(c => c.Status).HasConversion<string>().IsRequired();
        builder.Ignore(c => c.Changed);
        IsLook(builder.Property(c => c.Old));
        IsLook(builder.Property(c => c.New));
        builder.Property<uint>("xmin").IsRowVersion();
        builder.HasOne<Complex>().WithMany().HasForeignKey(c => c.ComplexId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => c.ComplexId, "ux_complex_changes_one_waiting")
            .HasDatabaseName("ux_complex_changes_one_waiting")
            .IsUnique()
            .HasFilter("status = 'Waiting'");
        builder.HasIndex(c => new { c.ComplexId, c.Number }, "ix_complex_changes_complex").HasDatabaseName("ix_complex_changes_complex");
        builder.HasIndex(c => new { c.Status, c.SentAt }, "ix_complex_changes_status").HasDatabaseName("ix_complex_changes_status");
    }

    private static void IsLook(PropertyBuilder<ComplexLook> property) => property
        .HasColumnType("jsonb")
        .HasConversion(
            look => JsonSerializer.Serialize(look, JsonSerializerOptions.Web),
            json => JsonSerializer.Deserialize<ComplexLook>(json, JsonSerializerOptions.Web)!,
            // Never changed.
            new ValueComparer<ComplexLook>((a, b) => ReferenceEquals(a, b), look => look.GetHashCode(), look => look))
        .IsRequired();
}

internal sealed class PhotoUploadConfiguration : IEntityTypeConfiguration<PhotoUpload>
{
    public void Configure(EntityTypeBuilder<PhotoUpload> builder)
    {
        builder.ToTable("photo_uploads", table =>
            table.HasCheckConstraint("ck_type", "content_type IN ('image/jpeg', 'image/png')"));
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.StorageKey).IsRequired();
        builder.Property(p => p.ContentType).IsRequired();
        builder.HasOne<Complex>().WithMany().HasForeignKey(p => p.ComplexId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class OwnerActionConfiguration : IEntityTypeConfiguration<OwnerAction>
{
    public void Configure(EntityTypeBuilder<OwnerAction> builder)
    {
        // Append-only by tr_owner_actions_append_only, see the migration.
        builder.ToTable("owner_actions", table =>
        {
            table.HasCheckConstraint("ck_action", $"action IN ({string.Join(", ", Enum.GetNames<OwnerActionType>().Select(a => $"'{a}'"))})");
            table.HasCheckConstraint("ck_target",
                "(action LIKE 'Field%') = (field_id IS NOT NULL) AND (action LIKE 'Change%') = (change_id IS NOT NULL)");
            table.HasCheckConstraint("ck_values",
                "action NOT IN ('HoursChanged', 'AmenitiesChanged', 'FieldChanged') OR num_nulls(before, after) = 0");
        });

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Number).UseIdentityAlwaysColumn();
        builder.Property(a => a.Action).HasConversion<string>().IsRequired();
        builder.Property(a => a.Before).HasColumnType("jsonb");
        builder.Property(a => a.After).HasColumnType("jsonb");
        builder.HasOne<Complex>().WithMany().HasForeignKey(a => a.ComplexId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Field>().WithMany().HasForeignKey(a => a.FieldId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ComplexChange>().WithMany().HasForeignKey(a => a.ChangeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => new { a.ComplexId, a.At }, "ix_owner_actions_complex").HasDatabaseName("ix_owner_actions_complex");
    }
}
