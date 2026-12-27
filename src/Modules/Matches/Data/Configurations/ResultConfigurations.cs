using Matches.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Matches.Data.Configurations;

internal sealed class MatchResultConfiguration : IEntityTypeConfiguration<MatchResult>
{
    public void Configure(EntityTypeBuilder<MatchResult> builder)
    {
        builder.ToTable("results", table =>
        {
            table.HasCheckConstraint("ck_status", "status IN ('AwaitingScores', 'OneSubmitted', 'Disputed', 'Accepted', 'Final')");
            table.HasCheckConstraint("ck_source_value", "source IN ('Agreed', 'Timeout', 'Admin', 'NoResult')");
            table.HasCheckConstraint("ck_source", "(status IN ('Accepted', 'Final')) = (source IS NOT NULL)");
            table.HasCheckConstraint("ck_score",
                "num_nonnulls(score_a, score_b) = CASE WHEN source IS NULL OR source = 'NoResult' THEN 0 ELSE 2 END");
            table.HasCheckConstraint("ck_answer_until", "status <> 'OneSubmitted' OR answer_until IS NOT NULL");
            table.HasCheckConstraint("ck_rating_at", "(status IN ('Accepted', 'Final')) = (rating_at IS NOT NULL)");
            table.HasCheckConstraint("ck_final", "(status = 'Final') = (finalized_at IS NOT NULL)");
        });

        builder.HasKey(r => r.MatchId);
        builder.Property(r => r.MatchId).ValueGeneratedNever();
        builder.Property(r => r.Status).HasConversion<string>();
        builder.Property(r => r.Source).HasConversion<string>();
        builder.Ignore(r => r.Score);
        builder.Property<uint>("xmin").IsRowVersion();
        builder.HasOne<Match>().WithOne().HasForeignKey<MatchResult>(r => r.MatchId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ScoreReportConfiguration : IEntityTypeConfiguration<ScoreReport>
{
    public void Configure(EntityTypeBuilder<ScoreReport> builder)
    {
        builder.ToTable("score_reports", table =>
        {
            table.HasCheckConstraint("ck_side", "side IN ('A', 'B')");
            table.HasCheckConstraint("ck_score", "score_a BETWEEN 0 AND 99 AND score_b BETWEEN 0 AND 99");
        });

        builder.HasKey(r => new { r.MatchId, r.Side });
        builder.Property(r => r.Side).HasConversion<string>();
        builder.Ignore(r => r.Score);
        builder.HasOne<Match>().WithMany().HasForeignKey(r => r.MatchId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DisputeConfiguration : IEntityTypeConfiguration<Dispute>
{
    public void Configure(EntityTypeBuilder<Dispute> builder)
    {
        builder.ToTable("disputes", table =>
        {
            table.HasCheckConstraint("ck_kind", "kind IN ('Score', 'Person')");
            table.HasCheckConstraint("ck_scores",
                "num_nonnulls(first_score_a, first_score_b, second_score_a, second_score_b) = CASE kind WHEN 'Score' THEN 4 ELSE 0 END");
            table.HasCheckConstraint("ck_parties",
                "CASE kind WHEN 'Score' THEN num_nonnulls(first_player_id, second_player_id) > 0 AND opened_by IN (first_player_id, second_player_id) "
                + "ELSE first_player_id = opened_by AND second_player_id IS NOT NULL AND second_player_id <> opened_by END");
            table.HasCheckConstraint("ck_decision",
                "decision = 'NoResult' OR CASE kind WHEN 'Score' THEN decision IN ('ScoreA', 'ScoreB') ELSE decision = 'Rejected' END");
            table.HasCheckConstraint("ck_decided", "num_nonnulls(decision, decided_by, decided_at, reason) IN (0, 4)");
        });

        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.Number).UseIdentityAlwaysColumn();
        builder.Property(d => d.Kind).HasConversion<string>();
        builder.Property(d => d.Decision).HasConversion<string>();
        builder.Ignore(d => d.FirstScore);
        builder.Ignore(d => d.SecondScore);
        builder.Ignore(d => d.IsOpen);
        builder.Property<uint>("xmin").IsRowVersion();
        builder.HasOne<Match>().WithMany().HasForeignKey(d => d.MatchId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(d => d.Number).IsUnique();
        builder.HasIndex(d => d.MatchId, "ux_disputes_score")
            .HasDatabaseName("ux_disputes_score").IsUnique().HasFilter("kind = 'Score'");
        builder.HasIndex(d => new { d.MatchId, d.SecondPlayerId }, "ux_disputes_person")
            .HasDatabaseName("ux_disputes_person").IsUnique().HasFilter("kind = 'Person'");
        builder.HasIndex(d => new { d.OpenedAt, d.Id }).HasFilter("decision IS NULL");   // the queue of A-09
        builder.HasIndex(d => d.SecondPlayerId);
    }
}

internal sealed class DisputeFileConfiguration : IEntityTypeConfiguration<DisputeFile>
{
    public void Configure(EntityTypeBuilder<DisputeFile> builder)
    {
        builder.ToTable("dispute_files", table =>
        {
            table.HasCheckConstraint("ck_type", "content_type IN ('image/jpeg', 'image/png', 'video/mp4', 'video/quicktime')");
            table.HasCheckConstraint("ck_size", "size_bytes > 0");
        });

        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.HasOne<Dispute>().WithMany().HasForeignKey(f => f.DisputeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(f => f.StorageKey).IsUnique();
        builder.HasIndex(f => f.DisputeId);
    }
}

internal sealed class DisputeAnswerConfiguration : IEntityTypeConfiguration<DisputeAnswer>
{
    public void Configure(EntityTypeBuilder<DisputeAnswer> builder)
    {
        builder.ToTable("dispute_answers", table =>
            table.HasCheckConstraint("ck_answer", "answer IN ('ScoreA', 'ScoreB', 'SamePerson', 'OtherPerson', 'DontKnow')"));

        builder.HasKey(a => new { a.DisputeId, a.PlayerId });
        builder.Property(a => a.Answer).HasConversion<string>();
        builder.HasOne<Dispute>().WithMany().HasForeignKey(a => a.DisputeId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AdminActionConfiguration : IEntityTypeConfiguration<AdminAction>
{
    public void Configure(EntityTypeBuilder<AdminAction> builder)
    {
        builder.ToTable("admin_actions", table =>
        {
            table.HasCheckConstraint("ck_action", "action IN ('DisputeAsked', 'DisputeDecided')");
            table.HasCheckConstraint("ck_decision", "num_nonnulls(decision, reason) = CASE action WHEN 'DisputeDecided' THEN 2 ELSE 0 END");
        });

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Action).HasConversion<string>();
        builder.Property(a => a.Decision).HasConversion<string>();
        builder.HasOne<Dispute>().WithMany().HasForeignKey(a => a.DisputeId).OnDelete(DeleteBehavior.Restrict);

        // tr_admin_actions_append_only is added by raw SQL in the migration.
    }
}
