using Bookings.Domain;
using Common.Text;
using Fields.Contracts;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using Settings.Contracts;
using Wolverine;
using Wolverine.EntityFrameworkCore;

namespace Bookings.Data;

/// <summary>
/// Slots of the seeded matches. The coming ones are added again when all of the last time are over, so a demo never shows
/// only the past; the past ones are added once, and those that wait for something (a score, a decision) again after some days. A slot that is busy is skipped. One more match is open for entry now, at any hour.
/// </summary>
internal static class DevelopmentSeed
{
    private const string IdPrefix = "5eed0000-0000-4000-c000-";

    /// <summary>The match that is open for entry now, on the first of these fields that is free.</summary>
    private const int Now = 50;

    private const long NowPriceMinor = 6000;

    private static readonly string[] NowFields =
    [
        "5eed0000-0000-4000-8000-000000000102", "5eed0000-0000-4000-8000-000000000103", "5eed0000-0000-4000-8000-000000000101",
    ];

    /// <summary>Past matches that are over in every sense. Those from 60 on still wait for something.</summary>
    private const int FirstPast = 100;

    /// <param name="Index">The matches of the seed are known by it.</param>
    /// <param name="Captain">Index of the seeded player.</param>
    /// <param name="Hour">Start in Baku, one hour long.</param>
    private sealed record Spec(int Index, string FieldId, int Captain, int Days, int Hour, BookingStatus Status)
    {
        /// <summary>For a past match whose state ends by itself: added again so many days later. Null: once.</summary>
        public int? AgainAfterDays { get; init; }
    }

    private static readonly Spec[] Specs =
    [
        new(0, "5eed0000-0000-4000-8000-000000000101", 0, 3, 21, BookingStatus.Confirmed),
        new(1, "5eed0000-0000-4000-8000-000000000202", 6, 2, 19, BookingStatus.Confirmed),
        new(2, "5eed0000-0000-4000-8000-000000000103", 5, 5, 20, BookingStatus.Confirmed),
        new(3, "5eed0000-0000-4000-8000-000000000301", 1, 4, 20, BookingStatus.Confirmed),
        new(60, "5eed0000-0000-4000-8000-000000000202", 0, -1, 12, BookingStatus.Completed) { AgainAfterDays = 2 },
        new(61, "5eed0000-0000-4000-8000-000000000202", 5, -1, 14, BookingStatus.Completed) { AgainAfterDays = 1 },
        new(62, "5eed0000-0000-4000-8000-000000000202", 0, -2, 18, BookingStatus.Completed) { AgainAfterDays = 6 },
        new(63, "5eed0000-0000-4000-8000-000000000202", 6, -1, 16, BookingStatus.Completed) { AgainAfterDays = 1 },
        new(64, "5eed0000-0000-4000-8000-000000000202", 1, -2, 16, BookingStatus.Completed) { AgainAfterDays = 6 },
        new(FirstPast, "5eed0000-0000-4000-8000-000000000101", 0, -7, 21, BookingStatus.Completed),
        new(FirstPast + 1, "5eed0000-0000-4000-8000-000000000202", 0, -4, 20, BookingStatus.Cancelled),
        new(FirstPast + 2, "5eed0000-0000-4000-8000-000000000202", 0, -9, 18, BookingStatus.Completed),
    ];

    /// <summary>Hours that <see cref="ScheduleSeed"/> leaves to the matches on every day: they come again on later days.</summary>
    public static bool IsHourOfMatch(Guid fieldId, int hour) => Specs.Any(s => s.Hour == hour && Guid.Parse(s.FieldId) == fieldId);

    /// <summary>All seeded bookings by the index of their match, also those of an earlier run.</summary>
    public static async Task<IReadOnlyList<(int Index, Guid BookingId)>> RunAsync(
        BookingsDbContext db,
        IDbContextOutbox<BookingsDbContext> outbox,
        IFieldsQueries fields,
        PlatformSettings platform,
        Guid ownerId,
        IReadOnlyList<Guid> playerIds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var utcNow = now.UtcDateTime;
        var present = await db.Bookings.FromSql($"SELECT *, xmin FROM bookings.bookings WHERE id::text LIKE {IdPrefix + "%"}")
            .Select(b => new { b.Id, IsOver = b.Period.UpperBound <= utcNow })
            .ToListAsync(cancellationToken);
        var hasComing = present.Any(b => !b.IsOver && IndexOf(b.Id) < Now);
        var today = DateOnly.FromDateTime(BakuTime.Local(now).DateTime);

        var seeded = present.Select(b => (IndexOf(b.Id), b.Id)).ToList();
        foreach (var spec in Specs.Where(s => s.Days > 0
                     ? !hasComing
                     : !present.Any(b => IndexOf(b.Id) == s.Index
                         && (s.AgainAfterDays is not { } days || DayOf(b.Id) > today.AddDays(s.Days - days)))))
        {
            if (await AddAsync(db, outbox, fields, platform, spec, playerIds[spec.Captain], now, cancellationToken) is { } id)
            {
                seeded.Add((spec.Index, id));
            }
        }

        if (!present.Any(b => !b.IsOver && IndexOf(b.Id) == Now)
            && await AddNowAsync(db, outbox, platform, ownerId, playerIds[0], now, cancellationToken) is { } open)
        {
            seeded.Add((Now, open));
        }

        await transaction.CommitAsync(cancellationToken);
        return seeded;
    }

    private static int IndexOf(Guid id) =>
        int.Parse(id.ToString().AsSpan(IdPrefix.Length, 4), System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Not for the match that is open now.</summary>
    private static DateOnly DayOf(Guid id) =>
        DateOnly.ParseExact(id.ToString().AsSpan(IdPrefix.Length + 4), "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<Guid?> AddAsync(
        BookingsDbContext db,
        IDbContextOutbox<BookingsDbContext> outbox,
        IFieldsQueries fields,
        PlatformSettings platform,
        Spec spec,
        Guid captainId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var fieldId = Guid.Parse(spec.FieldId);
        var day = DateOnly.FromDateTime(BakuTime.Local(now).DateTime).AddDays(spec.Days);
        var startsAt = BakuTime.DayStart(day).AddHours(spec.Hour);
        var endsAt = startsAt.AddHours(1);
        var quote = await fields.GetSlotQuoteAsync(fieldId, startsAt, endsAt, cancellationToken);
        if (quote.Status != SlotQuoteStatus.Available || await IsBusyAsync(db, fieldId, startsAt, endsAt, cancellationToken))
        {
            return null;
        }

        var id = Guid.Parse($"{IdPrefix}{spec.Index:D4}{day:yyyyMMdd}");
        var heldAt = spec.Days < 0 ? startsAt.AddDays(-5) : now.AddHours(-1);
        var booking = Booking.Hold(id, fieldId, quote.OwnerId, captainId, startsAt, endsAt, quote.PriceMinor, heldAt, platform).Value;
        await SaveAsync(db, outbox, booking, spec.Status, endsAt, cancellationToken);
        return id;
    }

    /// <summary>
    /// Starts at the next half hour when its entry is open by now, otherwise at the last one. Opening hours are not asked: a demo
    /// may be at night.
    /// </summary>
    private static async Task<Guid?> AddNowAsync(
        BookingsDbContext db,
        IDbContextOutbox<BookingsDbContext> outbox,
        PlatformSettings platform,
        Guid ownerId,
        Guid captainId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var last = now.AddTicks(-(now.Ticks % TimeSpan.FromMinutes(30).Ticks));
        var next = last.AddMinutes(30);
        var startsAt = next.AddMinutes(-platform.EntryOpensMinutes) <= now ? next : last;
        var endsAt = startsAt.AddHours(1);
        foreach (var fieldId in NowFields.Select(Guid.Parse))
        {
            if (!await IsBusyAsync(db, fieldId, startsAt, endsAt, cancellationToken))
            {
                var id = Guid.Parse($"{IdPrefix}{Now:D4}{startsAt.UtcDateTime:MMddHHmm}");
                var booking = Booking.Hold(
                    id, fieldId, ownerId, captainId, startsAt, endsAt, NowPriceMinor, startsAt.AddDays(-2), platform).Value;
                await SaveAsync(db, outbox, booking, BookingStatus.Confirmed, endsAt, cancellationToken);
                return id;
            }
        }

        return null;
    }

    private static Task<bool> IsBusyAsync(
        BookingsDbContext db, Guid fieldId, DateTimeOffset startsAt, DateTimeOffset endsAt, CancellationToken cancellationToken)
    {
        var period = new NpgsqlRange<DateTime>(startsAt.UtcDateTime, true, endsAt.UtcDateTime, false);
        return db.Bookings.AnyAsync(
            b => b.FieldId == fieldId && b.Period.Overlaps(period)
                && b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.Expired,
            cancellationToken);
    }

    private static async Task SaveAsync(
        BookingsDbContext db, IDbContextOutbox<BookingsDbContext> outbox, Booking booking, BookingStatus status, DateTimeOffset endsAt,
        CancellationToken cancellationToken)
    {
        var entry = db.Bookings.Add(booking);
        entry.Property(b => b.Status).CurrentValue = status;
        entry.Property(b => b.CancelReason).CurrentValue = status == BookingStatus.Cancelled ? CancelReason.NotGathered : null;
        entry.Property(b => b.Version).CurrentValue = status == BookingStatus.Confirmed ? 2 : 3;
        await db.SaveChangesAsync(cancellationToken);
        if (status == BookingStatus.Confirmed)
        {
            await outbox.ScheduleAsync(new BookingsModule.BookingEnded(booking.Id), endsAt + Booking.TimerDelay);
        }
    }
}
