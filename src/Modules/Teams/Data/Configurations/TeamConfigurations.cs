using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Teams.Domain;

namespace Teams.Data.Configurations;

internal sealed class TeamConfiguration : IEntityTypeConfiguration<Team>
{
    public const string UniqueName = "ux_teams_name";

    public void Configure(EntityTypeBuilder<Team> builder)
    {
        builder.ToTable("teams", table =>
        {
            table.HasCheckConstraint("ck_format", "format IN ('5x5', '6x6', '7x7')");
            table.HasCheckConstraint("ck_join_policy", "join_policy IN ('ByInvitation', 'ByRequest', 'Everyone')");
            table.HasCheckConstraint("ck_rated_matches", "rated_matches >= 0");
            table.HasCheckConstraint("ck_logo", "num_nulls(logo_key, logo_type, logo_updated_at) IN (0, 3)");
        });

        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Name).HasMaxLength(TeamName.MaxLength);
        builder.Property(t => t.JoinPolicy).HasConversion<string>();
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasIndex(t => t.NameKey).IsUnique().HasDatabaseName(UniqueName);
        builder.HasIndex(t => new { t.CreatedBy, t.RequestId }).IsUnique();

        // The rating list of M-35, all of Baku and one district.
        builder.HasIndex(t => new { t.Rating, t.Id }).IsDescending(true, false);
        builder.HasIndex(t => new { t.District, t.Rating, t.Id }).IsDescending(false, true, false);
    }
}

internal sealed class MemberConfiguration : IEntityTypeConfiguration<Member>
{
    public void Configure(EntityTypeBuilder<Member> builder)
    {
        builder.ToTable("members", table =>
        {
            table.HasCheckConstraint("ck_role", "role IN ('Captain', 'Deputy', 'Player')");
            table.HasCheckConstraint("ck_place", $"place BETWEEN 1 AND {Roster.MaxMembers}");
        });

        builder.HasKey(m => new { m.TeamId, m.PlayerId });
        builder.Property(m => m.Role).HasConversion<string>();
        builder.HasOne<Team>().WithMany().HasForeignKey(m => m.TeamId).OnDelete(DeleteBehavior.Restrict);

        // With ck_place: never more than 16 members.
        builder.HasIndex(m => new { m.TeamId, m.Place }).IsUnique();
        builder.HasIndex(m => m.TeamId, "ux_members_one_captain")
            .HasDatabaseName("ux_members_one_captain").IsUnique().HasFilter("role = 'Captain'");
        builder.HasIndex(m => m.PlayerId);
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
        });

        builder.HasKey(j => new { j.TeamId, j.PlayerId });
        builder.Property(j => j.Kind).HasConversion<string>();
        builder.HasOne<Team>().WithMany().HasForeignKey(j => j.TeamId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(j => j.PlayerId).HasFilter("kind = 'Invitation'");
    }
}

internal sealed class RatingChangeConfiguration : IEntityTypeConfiguration<RatingChange>
{
    public void Configure(EntityTypeBuilder<RatingChange> builder)
    {
        builder.ToTable("rating_changes", table =>
        {
            table.HasCheckConstraint("ck_kind", "kind IN ('Start', 'Match', 'Correction')");
            table.HasCheckConstraint("ck_result", "result IN ('Win', 'Draw', 'Loss')");
            table.HasCheckConstraint("ck_shape", """
                CASE kind WHEN 'Start' THEN num_nonnulls(match_id, result, k_factor) = 0 AND delta = 0
                WHEN 'Match' THEN num_nulls(match_id, result, k_factor) = 0 AND abs(delta) <= k_factor
                ELSE match_id IS NOT NULL AND num_nulls(result, k_factor) IN (0, 2) END
                """);
            table.HasCheckConstraint("ck_snapshot",
                "num_nulls(rating_before, opponent_id, opponent_rating) IN (0, 3) AND (rating_before IS NULL OR k_factor IS NOT NULL)");
        });

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).UseIdentityAlwaysColumn();
        builder.Property(c => c.Kind).HasConversion<string>();
        builder.Property(c => c.Result).HasConversion<string>();
        builder.HasOne<Team>().WithMany().HasForeignKey(c => c.TeamId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(c => c.ResultNo).HasDefaultValue(0);
        builder.Ignore(c => c.Snapshot);

        // The business key of the event (rule 6): a match counts once, then come its corrections. And one start per team.
        builder.HasIndex(c => new { c.TeamId, c.MatchId, c.ResultNo }).IsUnique();
        builder.HasIndex(c => new { c.TeamId, c.MatchId }, "ux_rating_changes_one_match")
            .HasDatabaseName("ux_rating_changes_one_match").IsUnique().HasFilter("kind = 'Match'");
        builder.HasIndex(c => c.TeamId, "ux_rating_changes_one_start")
            .HasDatabaseName("ux_rating_changes_one_start").IsUnique().HasFilter("kind = 'Start'");
        builder.HasIndex(c => new { c.TeamId, c.At });

        // tr_rating_changes_append_only is added by raw SQL in the migration.
    }
}
