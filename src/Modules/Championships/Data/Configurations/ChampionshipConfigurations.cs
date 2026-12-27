using Championships.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Championships.Data.Configurations;

/// <summary>
/// In the migration: the unique key (id, places) for the applications, because a key of EF cannot have an empty column, and
/// <c>ck_winner</c>, a finished championship has its three places. That one is NOT VALID: the rows of stage 12a have no winner until the
/// seed step repairs them.
/// </summary>
internal sealed class ChampionshipConfiguration : IEntityTypeConfiguration<Championship>
{
    public void Configure(EntityTypeBuilder<Championship> builder)
    {
        builder.ToTable("championships", table =>
        {
            table.HasCheckConstraint("ck_status", "status IN ('Draft', 'Registration', 'Closed', 'Running', 'Finished', 'Cancelled')");
            table.HasCheckConstraint("ck_format", "format IN ('5x5', '6x6', '7x7')");
            table.HasCheckConstraint("ck_play_system", "play_system IN ('GroupsPlayOff', 'PlayOff', 'League')");
            table.HasCheckConstraint("ck_places", "places BETWEEN 3 AND 32");
            table.HasCheckConstraint("ck_squad_size", $"squad_size BETWEEN 5 AND {ChampionshipForm.MaxSquad}");
            table.HasCheckConstraint("ck_money",
                "least(entry_fee_minor, first_prize_minor, second_prize_minor, third_prize_minor) >= 0");
            table.HasCheckConstraint("ck_complete", """
                status = 'Draft' OR (num_nulls(name_az, name_ru, name_en, format, play_system, places, starts_on, ends_on,
                    registration_until, squad_size, published_at) = 0 AND cardinality(complex_ids) > 0)
                """);
            table.HasCheckConstraint("ck_days", "status = 'Draft' OR (registration_until < starts_on AND starts_on <= ends_on)");
            table.HasCheckConstraint("ck_groups", """
                CASE WHEN status IN ('Draft', 'Registration') THEN groups_formed_at IS NULL
                     WHEN status IN ('Running', 'Finished') THEN groups_formed_at IS NOT NULL ELSE true END
                """);
            table.HasCheckConstraint("ck_cancelled", "(status = 'Cancelled') = (cancel_reason IS NOT NULL)");
        });

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Status).HasConversion<string>().IsRequired();
        builder.Property(c => c.PlaySystem).HasConversion<string>();
        builder.Ignore(c => c.Form);
        builder.Ignore(c => c.NextStepAt);
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasIndex(c => new { c.Status, c.StartsOn });
    }
}

internal sealed class ApplicationConfiguration : IEntityTypeConfiguration<Application>
{
    public void Configure(EntityTypeBuilder<Application> builder)
    {
        builder.ToTable("applications", table =>
        {
            table.HasCheckConstraint("ck_status", "status IN ('Waiting', 'Approved', 'Rejected', 'Withdrawn')");
            table.HasCheckConstraint("ck_approved", "(status = 'Approved') = (place IS NOT NULL)");
            table.HasCheckConstraint("ck_place", "place BETWEEN 1 AND championship_places");
            table.HasCheckConstraint("ck_decided",
                "status NOT IN ('Approved', 'Rejected') OR (decided_at IS NOT NULL AND decided_by IS NOT NULL)");
            table.HasCheckConstraint("ck_rejected", "(status = 'Rejected') = (reject_reason IS NOT NULL)");
            table.HasCheckConstraint("ck_draw",
                "(draw_order IS NULL OR status = 'Approved') AND (draw_order IS NOT NULL OR num_nonnulls(group_no, draw_rating) = 0)");
        });

        builder.HasKey(a => a.Id);
        builder.HasAlternateKey(a => new { a.Id, a.ChampionshipId });
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Status).HasConversion<string>().IsRequired();
        builder.Ignore(a => a.IsActive);
        builder.Property<uint>("xmin").IsRowVersion();
        builder.HasOne<Championship>().WithMany().HasForeignKey(a => a.ChampionshipId).OnDelete(DeleteBehavior.Restrict);

        // With ck_place and the foreign key on (id, places): never more teams than places.
        builder.HasIndex(a => new { a.ChampionshipId, a.Place }, "ux_applications_place")
            .HasDatabaseName("ux_applications_place").IsUnique();
        builder.HasIndex(a => new { a.ChampionshipId, a.TeamId }, "ux_applications_team")
            .HasDatabaseName("ux_applications_team").IsUnique().HasFilter("status IN ('Waiting', 'Approved')");
        builder.HasIndex(a => new { a.ChampionshipId, a.DrawOrder }, "ux_applications_draw_order")
            .HasDatabaseName("ux_applications_draw_order").IsUnique();
    }
}

internal sealed class SquadPlayerConfiguration : IEntityTypeConfiguration<SquadPlayer>
{
    public void Configure(EntityTypeBuilder<SquadPlayer> builder)
    {
        builder.ToTable("squad_players");
        builder.HasKey(p => new { p.ApplicationId, p.PlayerId });
        builder.HasOne<Application>().WithMany(a => a.Squad)
            .HasForeignKey(p => new { p.ApplicationId, p.ChampionshipId })
            .HasPrincipalKey(a => new { a.Id, a.ChampionshipId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => new { p.ChampionshipId, p.PlayerId }, "ux_squad_players_one_squad")
            .HasDatabaseName("ux_squad_players_one_squad").IsUnique().HasFilter("NOT is_released");
    }
}

internal sealed class AdminActionConfiguration : IEntityTypeConfiguration<AdminAction>
{
    public void Configure(EntityTypeBuilder<AdminAction> builder)
    {
        builder.ToTable("admin_actions", table =>
        {
            table.HasCheckConstraint("ck_action", $"action IN ({string.Join(", ", Enum.GetNames<AdminActionType>().Select(a => $"'{a}'"))})");
            table.HasCheckConstraint("ck_reason", "(action IN ('Cancelled', 'ApplicationRejected')) = (reason IS NOT NULL)");
            table.HasCheckConstraint("ck_application", "(action IN ('ApplicationApproved', 'ApplicationRejected')) = (application_id IS NOT NULL)");
            table.HasCheckConstraint("ck_game", "action = 'Finished' OR (action LIKE 'Slot%' OR action LIKE 'Result%') = (game_id IS NOT NULL)");
        });

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Action).HasConversion<string>().IsRequired();
        builder.HasOne<Application>().WithMany().HasForeignKey(a => a.ApplicationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Game>().WithMany().HasForeignKey(a => a.GameId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => new { a.ChampionshipId, a.At });
    }
}
