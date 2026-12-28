using Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Data.Configurations;

internal sealed class AdminActionConfiguration : IEntityTypeConfiguration<AdminAction>
{
    public void Configure(EntityTypeBuilder<AdminAction> builder)
    {
        builder.ToTable("admin_actions", table =>
        {
            table.HasCheckConstraint("ck_action",
                $"action IN ({string.Join(", ", Enum.GetNames<AdminActionType>().Select(n => $"'{n}'"))})");
            table.HasCheckConstraint("ck_role", "(action IN ('RoleGranted', 'RoleRevoked')) = (role IS NOT NULL)");
            table.HasCheckConstraint("ck_admin", "admin_id IS NOT NULL OR action = 'Blocked'");
        });

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Action).HasConversion<string>().IsRequired();
        builder.Property(a => a.Reason).IsRequired();
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.AdminId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => new { a.UserId, a.At }, "ix_admin_actions_user_at").HasDatabaseName("ix_admin_actions_user_at");
    }
}

internal sealed class PhoneChangeConfiguration : IEntityTypeConfiguration<PhoneChange>
{
    public void Configure(EntityTypeBuilder<PhoneChange> builder)
    {
        builder.ToTable("phone_changes");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.OldPhone).IsRequired();
        builder.Property(c => c.NewPhone).IsRequired();
        builder.HasOne<User>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(c => new { c.UserId, c.ChangedAt }, "ix_phone_changes_user_at").HasDatabaseName("ix_phone_changes_user_at");
    }
}
