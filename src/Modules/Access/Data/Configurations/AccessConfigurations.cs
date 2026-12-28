using Access.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Access.Data.Configurations;

internal sealed class StaffMemberConfiguration : IEntityTypeConfiguration<StaffMember>
{
    public const string OnePerComplex = "ux_staff_active";

    public void Configure(EntityTypeBuilder<StaffMember> builder)
    {
        builder.ToTable("staff", table => table.HasCheckConstraint("ck_role", "role IN ('Scanner', 'Manager')"));
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Role).HasConversion<string>();

        builder.HasIndex(s => new { s.ComplexId, s.Phone }).IsUnique().HasFilter("removed_at IS NULL").HasDatabaseName(OnePerComplex);
        // Every request of the scanner asks who the caller works for.
        builder.HasIndex(s => s.UserId).HasFilter("removed_at IS NULL");
        builder.HasIndex(s => s.Phone).HasFilter("removed_at IS NULL");
    }
}

internal sealed class StaffActionConfiguration : IEntityTypeConfiguration<StaffAction>
{
    public void Configure(EntityTypeBuilder<StaffAction> builder)
    {
        builder.ToTable("staff_actions", table => table.HasCheckConstraint("ck_action", "action IN ('Added', 'Removed')"));
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Action).HasConversion<string>();
        builder.HasOne<StaffMember>().WithMany().HasForeignKey(a => a.StaffId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TicketConfiguration : IEntityTypeConfiguration<Ticket>
{
    public void Configure(EntityTypeBuilder<Ticket> builder)
    {
        builder.ToTable("tickets", table =>
        {
            table.HasCheckConstraint("ck_status", "status IN ('Pending', 'Issued', 'Revoked')");
            table.HasCheckConstraint("ck_validity", "valid_from < valid_until");
            table.HasCheckConstraint("ck_ticket_key",
                "CASE status WHEN 'Issued' THEN key_id IS NOT NULL WHEN 'Pending' THEN key_id IS NULL ELSE true END");
            table.HasCheckConstraint("ck_revoke_reason", "revoke_reason IN ('Left', 'Removed', 'Blocked', 'Cancelled')");
            table.HasCheckConstraint("ck_revoked",
                "(status = 'Revoked') = (revoked_at IS NOT NULL) AND (status = 'Revoked') = (revoke_reason IS NOT NULL)");
        });
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Status).HasConversion<string>();
        builder.Property(t => t.RevokeReason).HasConversion<string>();
        builder.Property<uint>("xmin").IsRowVersion();

        // The two events of a seat come in any order: whichever is first makes the ticket.
        builder.HasIndex(t => t.SeatId).IsUnique();
        builder.HasIndex(t => new { t.MatchId, t.PlayerId });
        builder.HasIndex(t => t.PlayerId).HasFilter("status = 'Pending'");
        // Typed digits are looked for among the tickets of the day.
        builder.HasIndex(t => new { t.ComplexId, t.StartsAt });
    }
}

internal sealed class CheckInConfiguration : IEntityTypeConfiguration<CheckIn>
{
    public const string OneEntry = "ux_check_ins_one_entry";

    public void Configure(EntityTypeBuilder<CheckIn> builder)
    {
        builder.ToTable("check_ins", table =>
        {
            table.HasCheckConstraint("ck_method", "method IN ('Qr', 'Manual')");
            table.HasCheckConstraint("ck_status", "status IN ('Scanned', 'Confirmed', 'Rejected')");
            table.HasCheckConstraint("ck_qr_has_ticket", "(method = 'Qr') = (ticket_id IS NOT NULL)");
            table.HasCheckConstraint("ck_manual_reason_value", "manual_reason IN ('PhoneOff', 'NoPhone', 'CodeNotRead', 'Other')");
            table.HasCheckConstraint("ck_manual_reason", "(method = 'Manual') = (manual_reason IS NOT NULL)");
            table.HasCheckConstraint("ck_comment",
                $"manual_reason IS DISTINCT FROM 'Other' OR (comment IS NOT NULL AND char_length(comment) >= {CheckIn.MinComment})");
            table.HasCheckConstraint("ck_decided", "(status = 'Scanned') = (decided_at IS NULL)");
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Method).HasConversion<string>();
        builder.Property(c => c.Status).HasConversion<string>();
        builder.Property(c => c.ManualReason).HasConversion<string>();
        builder.Property<uint>("xmin").IsRowVersion();
        builder.HasOne<Ticket>().WithMany().HasForeignKey(c => c.TicketId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StaffMember>().WithMany().HasForeignKey(c => c.StaffId).OnDelete(DeleteBehavior.Restrict);

        // A player enters once, whatever two scanners do at the same moment.
        builder.HasIndex(c => new { c.BookingId, c.PlayerId }).IsUnique()
            .HasFilter("status = 'Confirmed' AND NOT is_repeat").HasDatabaseName(OneEntry);
        builder.HasIndex(c => c.MatchId);
        builder.HasIndex(c => c.PlayerId).HasFilter("status = 'Confirmed'");
        builder.HasIndex(c => new { c.StaffId, c.DecidedAt });
    }
}

internal sealed class NoShowConfiguration : IEntityTypeConfiguration<NoShow>
{
    public void Configure(EntityTypeBuilder<NoShow> builder)
    {
        builder.ToTable("no_shows");
        builder.HasKey(n => new { n.MatchId, n.PlayerId });
        builder.HasIndex(n => new { n.PlayerId, n.StartsAt });
    }
}
