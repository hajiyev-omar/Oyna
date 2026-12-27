using Championships.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Championships.Data.Configurations;

internal sealed class GameConfiguration : IEntityTypeConfiguration<Game>
{
    public void Configure(EntityTypeBuilder<Game> builder)
    {
        builder.ToTable("games", table =>
        {
            table.HasCheckConstraint("ck_stage", $"stage IN ({string.Join(", ", Enum.GetNames<Stage>().Select(s => $"'{s}'"))})");
            table.HasCheckConstraint("ck_group", "num_nonnulls(group_no, round) = CASE stage WHEN 'Group' THEN 2 ELSE 0 END");
            table.HasCheckConstraint("ck_teams",
                "application_a <> application_b AND (stage <> 'Group' OR num_nonnulls(application_a, application_b) = 2)");
            table.HasCheckConstraint("ck_slot",
                "num_nulls(slot_field_id, slot_field_name, slot_complex_name, slot_starts_at, slot_ends_at) IN (0, 5) AND slot_starts_at < slot_ends_at");
            table.HasCheckConstraint("ck_pending", """
                num_nulls(pending_field_id, pending_field_name, pending_complex_name, pending_starts_at, pending_ends_at, pending_by) IN (0, 6)
                AND pending_starts_at < pending_ends_at
                """);
            table.HasCheckConstraint("ck_slot_problem",
                $"slot_problem IN ({string.Join(", ", Enum.GetNames<SlotProblem>().Select(s => $"'{s}'"))})");
            table.HasCheckConstraint("ck_result", """
                CASE WHEN result_kind IS NULL THEN num_nonnulls(result_score_a, result_score_b, result_penalties_a, result_penalties_b) = 0
                     WHEN num_nulls(application_a, application_b, result_score_a, result_score_b) > 0 OR pending_by IS NOT NULL THEN false
                     WHEN result_kind = 'Technical' THEN result_score_a + result_score_b = 3 AND result_score_a * result_score_b = 0
                          AND num_nonnulls(result_penalties_a, result_penalties_b) = 0
                     WHEN result_kind = 'Played' THEN result_score_a BETWEEN 0 AND 99 AND result_score_b BETWEEN 0 AND 99
                     ELSE false END
                """);
            table.HasCheckConstraint("ck_penalties", """
                CASE WHEN stage <> 'Group' AND result_score_a = result_score_b
                     THEN num_nulls(result_penalties_a, result_penalties_b) = 0 AND result_penalties_a <> result_penalties_b
                     ELSE num_nonnulls(result_penalties_a, result_penalties_b) = 0 END
                """);
            table.HasCheckConstraint("ck_numbers", "number > 0 AND request_no >= 0 AND result_no >= 0");
        });

        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).ValueGeneratedNever();
        builder.Property(g => g.Stage).HasConversion<string>();
        builder.Property(g => g.SlotProblem).HasConversion<string>();
        builder.ComplexProperty(g => g.Slot);
        builder.ComplexProperty(g => g.Pending);
        builder.Property(g => g.ResultKind).HasConversion<string>();
        builder.Ignore(g => g.Result);
        builder.Ignore(g => g.Times);
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasOne<Championship>().WithMany().HasForeignKey(g => g.ChampionshipId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Application>().WithMany()
            .HasForeignKey(g => new { g.ApplicationA, g.ChampionshipId }).HasPrincipalKey(a => new { a.Id, a.ChampionshipId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Application>().WithMany()
            .HasForeignKey(g => new { g.ApplicationB, g.ChampionshipId }).HasPrincipalKey(a => new { a.Id, a.ChampionshipId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(g => new { g.ChampionshipId, g.Number }).IsUnique();
    }
}

internal sealed class GoalConfiguration : IEntityTypeConfiguration<Goal>
{
    public void Configure(EntityTypeBuilder<Goal> builder)
    {
        builder.ToTable("goals", table => table.HasCheckConstraint("ck_count", "count BETWEEN 1 AND 99"));
        builder.HasKey(g => new { g.GameId, g.PlayerId });
        builder.HasOne<Game>().WithMany(g => g.Goals).HasForeignKey(g => g.GameId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SquadPlayer>().WithMany().HasForeignKey(g => new { g.ApplicationId, g.PlayerId }).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>
/// <c>ex_team_times_no_overlap</c> is in the migration: one team is in one game at a time, also in two championships.
/// </summary>
internal sealed class TeamTimeConfiguration : IEntityTypeConfiguration<TeamTime>
{
    public const string NoOverlap = "ex_team_times_no_overlap";

    public void Configure(EntityTypeBuilder<TeamTime> builder)
    {
        builder.ToTable("team_times");
        builder.HasKey(t => new { t.GameId, t.TeamId, t.IsPending });
        builder.Property(t => t.Period).HasColumnType("tstzrange");
        builder.HasOne<Game>().WithMany().HasForeignKey(t => t.GameId).OnDelete(DeleteBehavior.Restrict);
    }
}
