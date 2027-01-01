using Matches.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Matches.Data.Configurations;

internal sealed class MatchConfiguration : IEntityTypeConfiguration<Match>
{
    public const string OneMatchPerBooking = "ux_matches_booking";

    public void Configure(EntityTypeBuilder<Match> builder)
    {
        builder.ToTable("matches", table =>
        {
            table.HasCheckConstraint("ck_capacity", "capacity BETWEEN 2 AND 30");
            table.HasCheckConstraint("ck_access", "access IN ('Closed', 'Open', 'OpenByRequest')");
            table.HasCheckConstraint("ck_needed_position", "needed_position IN ('Goalkeeper', 'Defender', 'Midfielder', 'Forward')");
            table.HasCheckConstraint("ck_rating_range", "num_nonnulls(rating_min, rating_max) <> 1 AND rating_min <= rating_max");
            table.HasCheckConstraint("ck_closed", "access <> 'Closed' OR num_nonnulls(rating_min, needed_position) = 0");
            table.HasCheckConstraint("ck_status", "status IN ('Active', 'Finished', 'Cancelled')");
            table.HasCheckConstraint("ck_cancel_reason_value",
                "cancel_reason IN ('ByCaptain', 'NotGathered', 'ByOwner', 'ByAdmin', 'HoldExpired')");
            table.HasCheckConstraint("ck_cancel_reason", "(status = 'Cancelled') = (cancel_reason IS NOT NULL)");
            table.HasCheckConstraint("ck_cancel_note", "status = 'Cancelled' OR num_nonnulls(cancel_note, closing_reason) = 0");
            table.HasCheckConstraint("ck_closing_reason",
                "closing_reason IN ('Repair', 'OwnUse', 'Other') AND (closing_reason IS NULL OR cancel_reason = 'ByOwner')");
            table.HasCheckConstraint("ck_period", "starts_at < ends_at");
            table.HasCheckConstraint("ck_gather_deadline", "gather_deadline < starts_at");
            table.HasCheckConstraint("ck_price", "price_minor >= 0");
        });

        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Access).HasConversion<string>();
        builder.Property(m => m.NeededPosition).HasConversion<string>();
        builder.Property(m => m.Status).HasConversion<string>();
        builder.Property(m => m.CancelReason).HasConversion<string>();
        builder.Property(m => m.Location).HasColumnType("geography (point, 4326)");
        builder.Ignore(m => m.Conditions);
        builder.Property<uint>("xmin").IsRowVersion();

        // A booking has at most one match, also when two requests create it together.
        builder.HasIndex(m => m.BookingId).IsUnique().HasDatabaseName(OneMatchPerBooking);
        builder.HasIndex(m => m.InviteCode).IsUnique();

        // The list of open matches, soonest first.
        builder.HasIndex(m => new { m.StartsAt, m.Id }).HasFilter("status = 'Active' AND access <> 'Closed'");
    }
}

internal sealed class SeatConfiguration : IEntityTypeConfiguration<Seat>
{
    public void Configure(EntityTypeBuilder<Seat> builder)
    {
        builder.ToTable("seats", table =>
        {
            table.HasCheckConstraint("ck_seat_no", "seat_no BETWEEN 1 AND match_capacity");
            table.HasCheckConstraint("ck_status", "status IN ('Taken', 'Left', 'Removed', 'Blocked', 'Released')");
            table.HasCheckConstraint("ck_source", "source IN ('Captain', 'Join', 'Request', 'Invite', 'WrittenIn')");
            table.HasCheckConstraint("ck_side", "side IN ('A', 'B')");
            table.HasCheckConstraint("ck_ended", "(status = 'Taken') = (ended_at IS NULL)");
            table.HasCheckConstraint("ck_late",
                "(NOT is_late OR status = 'Left') AND (replaced_by_seat_id IS NULL OR is_late)");
        });

        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Status).HasConversion<string>();
        builder.Property(s => s.Source).HasConversion<string>();
        builder.Property(s => s.Side).HasConversion<string>();
        builder.Property<uint>("xmin").IsRowVersion();

        // With ck_seat_no and ux_seats_taken: never more players than places.
        builder.HasOne<Match>().WithMany()
            .HasForeignKey(s => new { s.MatchId, s.MatchCapacity })
            .HasPrincipalKey(m => new { m.Id, m.Capacity })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Seat>().WithMany().HasForeignKey(s => s.ReplacedBySeatId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(s => new { s.MatchId, s.SeatNo }, "ux_seats_taken")
            .HasDatabaseName("ux_seats_taken").IsUnique().HasFilter("status = 'Taken'");
        builder.HasIndex(s => new { s.MatchId, s.PlayerId }, "ux_seats_player")
            .HasDatabaseName("ux_seats_player").IsUnique().HasFilter("status = 'Taken'");
        builder.HasIndex(s => s.PlayerId);
    }
}

internal sealed class OpenJoinConfiguration : IEntityTypeConfiguration<OpenJoin>
{
    public void Configure(EntityTypeBuilder<OpenJoin> builder)
    {
        builder.ToTable("open_joins", table =>
        {
            table.HasCheckConstraint("ck_kind", "kind IN ('Request', 'Invitation')");
            table.HasCheckConstraint("ck_created_by", "(kind = 'Request') = (created_by = player_id)");
            table.HasCheckConstraint("ck_closed", "NOT is_closed OR kind = 'Request'");
        });

        builder.HasKey(j => new { j.MatchId, j.PlayerId });
        builder.Property(j => j.Kind).HasConversion<string>();
        builder.HasOne<Match>().WithMany().HasForeignKey(j => j.MatchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(j => j.PlayerId);
    }
}
