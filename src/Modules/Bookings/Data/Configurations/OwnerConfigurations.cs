using Bookings.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bookings.Data.Configurations;

internal sealed class OwnBookingConfiguration : IEntityTypeConfiguration<OwnBooking>
{
    public void Configure(EntityTypeBuilder<OwnBooking> builder)
    {
        builder.ToTable("own_bookings");
        builder.HasKey(o => o.BookingId);
        builder.Property(o => o.BookingId).ValueGeneratedNever();
        builder.HasOne<Booking>().WithOne().HasForeignKey<OwnBooking>(o => o.BookingId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(o => o.SeriesId);
    }
}

internal sealed class ClosingConfiguration : IEntityTypeConfiguration<Closing>
{
    /// <summary>EXCLUDE constraint, added by raw SQL in the migration.</summary>
    public const string NoOverlap = "ex_closings_no_overlap";

    public void Configure(EntityTypeBuilder<Closing> builder)
    {
        builder.ToTable("closings", table =>
        {
            table.HasCheckConstraint("ck_reason", "reason IN ('Repair', 'OwnUse', 'Other')");
            table.HasCheckConstraint("ck_period_shape", "NOT isempty(period) AND lower_inc(period) AND NOT upper_inc(period)");
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Period).HasColumnType("tstzrange");
        builder.Property(c => c.Reason).HasConversion<string>();
        builder.Ignore(c => c.Time);
    }
}

internal sealed class OwnerActionConfiguration : IEntityTypeConfiguration<OwnerAction>
{
    public void Configure(EntityTypeBuilder<OwnerAction> builder)
    {
        builder.ToTable("actions", table =>
        {
            table.HasCheckConstraint("ck_action", "action IN ('OwnBookingCreated', 'BookingCancelled', 'TimeClosed', 'ClosingUndone')");
            table.HasCheckConstraint("ck_role", "role IN ('Owner', 'Manager', 'Admin')");
            table.HasCheckConstraint("ck_target_value", "target IN ('Match', 'Hold', 'Own')");
            table.HasCheckConstraint("ck_target", "(action = 'BookingCancelled') = (target IS NOT NULL)");
            table.HasCheckConstraint("ck_booking", "(action IN ('OwnBookingCreated', 'BookingCancelled')) = (booking_id IS NOT NULL)");
            table.HasCheckConstraint("ck_closing", "action NOT IN ('TimeClosed', 'ClosingUndone') OR closing_id IS NOT NULL");
        });
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Action).HasConversion<string>();
        builder.Property(a => a.Role).HasConversion<string>();
        builder.Property(a => a.Target).HasConversion<string>();
        builder.HasOne<Booking>().WithMany().HasForeignKey(a => a.BookingId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Closing>().WithMany().HasForeignKey(a => a.ClosingId).OnDelete(DeleteBehavior.Restrict);
    }
}
