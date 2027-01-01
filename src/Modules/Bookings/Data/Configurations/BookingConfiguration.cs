using Bookings.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bookings.Data.Configurations;

internal sealed class BookingConfiguration : IEntityTypeConfiguration<Booking>
{
    public void Configure(EntityTypeBuilder<Booking> builder)
    {
        builder.ToTable("bookings", table =>
        {
            table.HasCheckConstraint("ck_kind", "kind IN ('Match', 'Own', 'Championship')");
            table.HasCheckConstraint("ck_status",
                "status IN ('Held', 'Confirmed', 'Completed', 'Expired', 'Cancelled')");
            table.HasCheckConstraint("ck_cancel_reason_value",
                "cancel_reason IN ('ByCaptain', 'NotGathered', 'ByOwner', 'ByAdmin')");
            table.HasCheckConstraint("ck_price", "price_minor >= 0");
            table.HasCheckConstraint("ck_version", "version >= 1");
            table.HasCheckConstraint("ck_period_shape",
                "NOT isempty(period) AND lower_inc(period) AND NOT upper_inc(period)");
            table.HasCheckConstraint("ck_cancel_reason", "(status = 'Cancelled') = (cancel_reason IS NOT NULL)");
            table.HasCheckConstraint("ck_match_fields",
                "kind <> 'Match' OR num_nonnulls(held_by, hold_expires_at) = 2");
        });

        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.Property(b => b.Number).UseIdentityAlwaysColumn().HasIdentityOptions(startValue: 80_001);
        builder.Property(b => b.Kind).HasConversion<string>().IsRequired();
        builder.Property(b => b.Status).HasConversion<string>().IsRequired();
        builder.Property(b => b.CancelReason).HasConversion<string>();
        builder.Property(b => b.Period).HasColumnType("tstzrange");
        builder.Property(b => b.Version).HasDefaultValue(1L);

        // Optimistic concurrency on rows with a status (CLAUDE.md).
        builder.Property<uint>("xmin").IsRowVersion();

        // At most one hold per player.
        builder.HasIndex(b => b.HeldBy, "ux_bookings_one_hold_per_player")
            .HasDatabaseName("ux_bookings_one_hold_per_player")
            .IsUnique()
            .HasFilter("status = 'Held'");

        // HoldExpired timer, lazy expiry in HoldSlot, "stuck bookings" metric.
        builder.HasIndex(b => b.HoldExpiresAt, "ix_bookings_hold_expiry")
            .HasDatabaseName("ix_bookings_hold_expiry")
            .HasFilter("status = 'Held'");

        // ex_bookings_no_overlap (EXCLUDE USING gist) is added by raw SQL in the migration.
    }
}

internal sealed class GameSlotConfiguration : IEntityTypeConfiguration<GameSlot>
{
    public void Configure(EntityTypeBuilder<GameSlot> builder)
    {
        builder.ToTable("game_slots", table => table.HasCheckConstraint("ck_request_no", "request_no >= 0"));
        builder.HasKey(s => s.GameId);
        builder.Property(s => s.GameId).ValueGeneratedNever();
        builder.HasOne<Booking>().WithMany().HasForeignKey(s => s.BookingId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => s.BookingId).IsUnique();
    }
}
