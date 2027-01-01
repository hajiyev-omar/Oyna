using System.Text.Json;
using Fields.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fields.Data.Configurations;

internal sealed class FieldApplicationConfiguration : IEntityTypeConfiguration<FieldApplication>
{
    public void Configure(EntityTypeBuilder<FieldApplication> builder)
    {
        builder.ToTable("applications", table =>
        {
            table.HasCheckConstraint("ck_status", "status IN ('Draft', 'Submitted', 'Approved', 'Rejected')");
            table.HasCheckConstraint("ck_submitted",
                "status = 'Draft' OR (submitted_at IS NOT NULL AND contract_accepted_at IS NOT NULL)");
            table.HasCheckConstraint("ck_decided",
                "status NOT IN ('Approved', 'Rejected') OR (decided_at IS NOT NULL AND decided_by IS NOT NULL)");
            table.HasCheckConstraint("ck_approved", "(status = 'Approved') = (complex_id IS NOT NULL)");
            table.HasCheckConstraint("ck_rejected",
                "status <> 'Rejected' OR (reject_reason IS NOT NULL AND reject_message IS NOT NULL)");
        });

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Number).UseIdentityAlwaysColumn().HasIdentityOptions(startValue: 20_001);
        builder.Property(a => a.Status).HasConversion<string>().IsRequired();
        builder.Property(a => a.RejectReason).HasConversion<string>();
        builder.Property(a => a.Form)
            .HasColumnType("jsonb")
            .HasConversion(
                form => JsonSerializer.Serialize(form, JsonSerializerOptions.Web),
                json => JsonSerializer.Deserialize<ApplicationForm>(json, JsonSerializerOptions.Web)!,
                // Immutable and always replaced as a whole.
                new ValueComparer<ApplicationForm>((a, b) => ReferenceEquals(a, b), form => form.GetHashCode(), form => form))
            .IsRequired();
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasIndex(a => a.Number, "ux_applications_number").HasDatabaseName("ux_applications_number").IsUnique();
        builder.HasIndex(a => a.ApplicantId, "ux_applications_one_open")
            .HasDatabaseName("ux_applications_one_open")
            .IsUnique()
            .HasFilter("status <> 'Approved'");
        builder.HasIndex(a => new { a.Status, a.SubmittedAt }, "ix_applications_status_submitted")
            .HasDatabaseName("ix_applications_status_submitted");
    }
}

internal sealed class ApplicationFileConfiguration : IEntityTypeConfiguration<ApplicationFile>
{
    public void Configure(EntityTypeBuilder<ApplicationFile> builder)
    {
        builder.ToTable("application_files", table =>
        {
            table.HasCheckConstraint("ck_kind", "kind IN ('Registration', 'DirectorId', 'Lease', 'Photo')");
            table.HasCheckConstraint("ck_type",
                "content_type IN ('image/jpeg', 'image/png') OR (content_type = 'application/pdf' AND kind <> 'Photo')");
            table.HasCheckConstraint("ck_size", $"size_bytes BETWEEN 1 AND {ApplicationFile.MaxBytes}");
        });

        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.Kind).HasConversion<string>().IsRequired();
        builder.Property(f => f.Name).HasMaxLength(200).IsRequired();
        builder.Property(f => f.ContentType).IsRequired();
        builder.Property(f => f.StorageKey).IsRequired();
        builder.HasOne<FieldApplication>().WithMany().HasForeignKey(f => f.ApplicationId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(f => new { f.ApplicationId, f.Kind }, "ux_application_files_one_document")
            .HasDatabaseName("ux_application_files_one_document")
            .IsUnique()
            .HasFilter("kind <> 'Photo'");
    }
}

internal sealed class AdminActionConfiguration : IEntityTypeConfiguration<AdminAction>
{
    public void Configure(EntityTypeBuilder<AdminAction> builder)
    {
        builder.ToTable("admin_actions", table =>
        {
            table.HasCheckConstraint("ck_action",
                $"action IN ({string.Join(", ", Enum.GetNames<AdminActionType>().Select(a => $"'{a}'"))})");
            table.HasCheckConstraint("ck_target",
                "(action IN ('ApplicationApproved', 'ApplicationRejected')) = (application_id IS NOT NULL) "
                + "AND (action <> 'ApplicationRejected') = (complex_id IS NOT NULL) "
                + "AND (action IN ('ChangeApproved', 'ChangeRejected')) = (change_id IS NOT NULL)");
            table.HasCheckConstraint("ck_reason", "action IN ('ApplicationApproved', 'ChangeApproved') OR reason IS NOT NULL");
        });

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Action).HasConversion<string>().IsRequired();
        builder.HasOne<FieldApplication>().WithMany().HasForeignKey(a => a.ApplicationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Complex>().WithMany().HasForeignKey(a => a.ComplexId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ComplexChange>().WithMany().HasForeignKey(a => a.ChangeId).OnDelete(DeleteBehavior.Restrict);
    }
}
