using Bookings;
using Bookings.Data;
using Bookings.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace IntegrationTests.Bookings;

[Collection(PostgresCollection.Name)]
public sealed class BookingsMigrationTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Extensions_come_from_the_bootstrap_migration()
    {
        await using var command = postgres.DataSource.CreateCommand(
            "SELECT extname FROM pg_extension WHERE extname IN ('btree_gist', 'postgis') ORDER BY 1");
        var names = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            names.Add(reader.GetString(0));
        }

        Assert.Equal(["btree_gist", "postgis"], names);
    }

    [Fact]
    public async Task Migrating_twice_is_a_no_op()
    {
        await postgres.Services.MigrateBookingsAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Migrations_match_the_ef_model()
    {
        await using var scope = postgres.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingsDbContext>();

        Assert.False(db.Database.HasPendingModelChanges(),
            "The EF model differs from the migrations: add a migration or fix the configuration.");
    }

    [Fact]
    public async Task Module_tables_live_only_in_its_own_schema()
    {
        await using var command = postgres.DataSource.CreateCommand(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = 'bookings' ORDER BY 1");
        var tables = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            tables.Add(reader.GetString(0));
        }

        Assert.Equal(["__EFMigrationsHistory", "actions", "bookings", "closings", "game_slots", "own_bookings", "requests"], tables);
    }

    [Fact]
    public async Task Ef_reads_rows_back_with_strings_enums_range_and_xmin()
    {
        var field = Guid.NewGuid();
        var player = Guid.NewGuid();
        var held = BookingRow.Match(field, player, startHour: 10);
        var cancelled = BookingRow.Match(field, Guid.NewGuid(), startHour: 12) with { Status = "Cancelled", CancelReason = "ByOwner" };
        await BookingSql.InsertAsync(postgres.DataSource, held);
        await BookingSql.InsertAsync(postgres.DataSource, cancelled);

        await using var scope = postgres.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingsDbContext>();
        var rows = await db.Bookings.AsNoTracking().Where(b => b.FieldId == field).OrderBy(b => b.Period.LowerBound).ToListAsync();

        Assert.Equal(2, rows.Count);
        Assert.Equal(BookingStatus.Held, rows[0].Status);
        Assert.Equal(BookingKind.Match, rows[0].Kind);
        Assert.Null(rows[0].CancelReason);
        Assert.Equal(player, rows[0].HeldBy);
        Assert.Equal(new DateTime(2030, 1, 1, 10, 0, 0, DateTimeKind.Utc), rows[0].Period.LowerBound);
        Assert.True(rows[0].Period.LowerBoundIsInclusive);
        Assert.False(rows[0].Period.UpperBoundIsInclusive);
        Assert.Equal(1, rows[0].Version);
        Assert.Equal(BookingStatus.Cancelled, rows[1].Status);
        Assert.Equal(CancelReason.ByOwner, rows[1].CancelReason);
    }
}
