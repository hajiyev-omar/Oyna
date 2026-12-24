using Companies.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Companies.Data.Configurations;

internal sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public const string OneVoen = "ux_companies_voen";
    public const string OneDomain = "ux_companies_email_domain";

    public void Configure(EntityTypeBuilder<Company> builder)
    {
        builder.ToTable("companies", table =>
        {
            table.HasCheckConstraint("ck_voen", "voen ~ '^[0-9]{10}$'");
            table.HasCheckConstraint("ck_email_domain", "email_domain = lower(email_domain)");
        });

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Name).IsRequired();
        builder.Property(c => c.Voen).IsRequired();
        builder.Property(c => c.EmailDomain).IsRequired();
        builder.HasOne<CompanyApplication>().WithOne().HasForeignKey<Company>(c => c.ApplicationId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => c.Voen, OneVoen).HasDatabaseName(OneVoen).IsUnique();
        builder.HasIndex(c => c.EmailDomain, OneDomain).HasDatabaseName(OneDomain).IsUnique();
    }
}

internal sealed class CompanyHrConfiguration : IEntityTypeConfiguration<CompanyHr>
{
    public void Configure(EntityTypeBuilder<CompanyHr> builder)
    {
        builder.ToTable("company_hr");
        builder.HasKey(h => h.UserId);
        builder.Property(h => h.UserId).ValueGeneratedNever();
        builder.HasOne<Company>().WithMany().HasForeignKey(h => h.CompanyId).OnDelete(DeleteBehavior.Restrict);
    }
}
