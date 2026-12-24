using Common.Identity;
using Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Data.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", table =>
        {
            table.HasCheckConstraint("ck_status", "status IN ('Active', 'Blocked')");
            table.HasCheckConstraint("ck_block_date", "blocked_until IS NULL OR (blocked_at IS NOT NULL AND blocked_until > blocked_at)");
            table.HasCheckConstraint("ck_warning", "(warned_at IS NULL) = (warning_reason IS NULL)");
            table.HasCheckConstraint("ck_phone", $"phone ~ '{Phone.Pattern}'");
        });

        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.Phone).IsRequired();
        builder.Property(u => u.Status).HasConversion<string>().IsRequired();
        builder.Property<uint>("xmin").IsRowVersion();

        builder.Property(u => u.Number).UseIdentityAlwaysColumn().HasIdentityOptions(startValue: 100_001);
        builder.Property(u => u.SessionVersion).HasDefaultValue(1).ValueGeneratedNever();

        builder.HasIndex(u => u.Number, "ux_users_number").HasDatabaseName("ux_users_number").IsUnique();
        builder.HasIndex(u => u.Phone, "ux_users_phone").HasDatabaseName("ux_users_phone").IsUnique();
    }
}

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("roles");
        builder.HasKey(r => r.Name);
        builder.HasData(Roles.All.Select(name => new Role { Name = name }));
    }
}

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("user_roles");
        builder.HasKey(r => new { r.UserId, r.Role });
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Role>().WithMany().HasForeignKey(r => r.Role).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class OtpCodeConfiguration : IEntityTypeConfiguration<OtpCode>
{
    public void Configure(EntityTypeBuilder<OtpCode> builder)
    {
        builder.ToTable("otp_codes", table =>
        {
            table.HasCheckConstraint("ck_attempts", "attempts >= 0");
            table.HasCheckConstraint("ck_expiry", "expires_at > created_at");
            table.HasCheckConstraint("ck_verified_closed", "verified_at IS NULL OR closed_at = verified_at");
            table.HasCheckConstraint("ck_code_hash", "octet_length(code_hash) = 32");
        });

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Phone).IsRequired();
        builder.Property(c => c.CodeHash).IsRequired();

        // One open code per number: a new request closes the previous one in the same transaction.
        builder.HasIndex(c => c.Phone, "ux_otp_codes_one_open")
            .HasDatabaseName("ux_otp_codes_one_open")
            .IsUnique()
            .HasFilter("closed_at IS NULL");

        // Limits per number over the last hour.
        builder.HasIndex(c => new { c.Phone, c.CreatedAt }, "ix_otp_codes_phone_created")
            .HasDatabaseName("ix_otp_codes_phone_created");
    }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("refresh_tokens", table =>
        {
            table.HasCheckConstraint("ck_expiry", "expires_at > created_at");
            table.HasCheckConstraint("ck_token_hash", "octet_length(token_hash) = 32");
        });

        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.TokenHash).IsRequired();
        builder.HasOne<User>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(t => t.TokenHash, "ux_refresh_tokens_hash").HasDatabaseName("ux_refresh_tokens_hash").IsUnique();
        builder.HasIndex(t => t.FamilyId, "ix_refresh_tokens_family").HasDatabaseName("ix_refresh_tokens_family");
    }
}
