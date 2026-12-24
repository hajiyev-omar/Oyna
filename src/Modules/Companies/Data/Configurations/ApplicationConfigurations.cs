using System.Text.Json;
using Companies.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Companies.Data.Configurations;

internal sealed class CompanyApplicationConfiguration : IEntityTypeConfiguration<CompanyApplication>
{
    public void Configure(EntityTypeBuilder<CompanyApplication> builder)
    {
        builder.ToTable("applications", table =>
        {
            table.HasCheckConstraint("ck_status", "status IN ('Draft', 'Submitted', 'Approved', 'Rejected')");
            table.HasCheckConstraint("ck_submitted", "status = 'Draft' OR submitted_at IS NOT NULL");
            table.HasCheckConstraint("ck_decided",
                "status NOT IN ('Approved', 'Rejected') OR (decided_at IS NOT NULL AND decided_by IS NOT NULL)");
            table.HasCheckConstraint("ck_approved", "(status = 'Approved') = (company_id IS NOT NULL)");
            table.HasCheckConstraint("ck_rejected",
                "status <> 'Rejected' OR (reject_reason IS NOT NULL AND reject_message IS NOT NULL)");
        });

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Number).UseIdentityAlwaysColumn().HasIdentityOptions(startValue: 30_001);
        builder.Property(a => a.Status).HasConversion<string>().IsRequired();
        builder.Property(a => a.RejectReason).HasConversion<string>();
        builder.Property(a => a.Form)
            .HasColumnType("jsonb")
            .HasConversion(
                form => JsonSerializer.Serialize(form, JsonSerializerOptions.Web),
                json => JsonSerializer.Deserialize<CompanyForm>(json, JsonSerializerOptions.Web)!,
                // Immutable and always replaced as a whole.
                new ValueComparer<CompanyForm>((a, b) => ReferenceEquals(a, b), form => form.GetHashCode(), form => form))
            .IsRequired();
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasIndex(a => a.Number, "ux_applications_number").HasDatabaseName("ux_applications_number").IsUnique();
        builder.HasIndex(a => a.ApplicantId, "ux_applications_applicant").HasDatabaseName("ux_applications_applicant").IsUnique();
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
            table.HasCheckConstraint("ck_kind", "kind = 'Registration'");
            table.HasCheckConstraint("ck_type", $"content_type = '{ApplicationFile.Pdf}'");
            table.HasCheckConstraint("ck_size", $"size_bytes BETWEEN 1 AND {ApplicationFile.MaxBytes}");
        });

        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.Kind).HasConversion<string>().IsRequired();
        builder.Property(f => f.Name).HasMaxLength(200).IsRequired();
        builder.Property(f => f.ContentType).IsRequired();
        builder.Property(f => f.StorageKey).IsRequired();
        builder.HasOne<CompanyApplication>().WithMany().HasForeignKey(f => f.ApplicationId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(f => new { f.ApplicationId, f.Kind }, "ux_application_files_one_document")
            .HasDatabaseName("ux_application_files_one_document")
            .IsUnique();
    }
}

internal sealed class AdminActionConfiguration : IEntityTypeConfiguration<AdminAction>
{
    public void Configure(EntityTypeBuilder<AdminAction> builder)
    {
        builder.ToTable("admin_actions", table =>
        {
            table.HasCheckConstraint("ck_action", "action IN ('ApplicationApproved', 'ApplicationRejected')");
            table.HasCheckConstraint("ck_company", "(action = 'ApplicationApproved') = (company_id IS NOT NULL)");
            table.HasCheckConstraint("ck_reason", "(action = 'ApplicationRejected') = (reason IS NOT NULL)");
        });

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Action).HasConversion<string>().IsRequired();
        builder.HasOne<CompanyApplication>().WithMany().HasForeignKey(a => a.ApplicationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Company>().WithMany().HasForeignKey(a => a.CompanyId).OnDelete(DeleteBehavior.Restrict);
    }
}
