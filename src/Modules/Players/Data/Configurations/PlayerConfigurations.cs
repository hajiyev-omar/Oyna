using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Players.Domain;

namespace Players.Data.Configurations;

internal sealed class PlayerConfiguration : IEntityTypeConfiguration<Player>
{
    public const string PrimaryKey = "pk_players";

    public void Configure(EntityTypeBuilder<Player> builder)
    {
        builder.ToTable("players", table =>
        {
            table.HasCheckConstraint("ck_position", "position IN ('Goalkeeper', 'Defender', 'Midfielder', 'Forward')");
            table.HasCheckConstraint("ck_experience", "experience IN ('Rare', 'Regular', 'Club')");
            table.HasCheckConstraint("ck_selfie_status", "selfie_status IN ('None', 'AutoChecked', 'ManualReview', 'Rejected')");
            table.HasCheckConstraint("ck_rated_matches", "rated_matches >= 0");
            table.HasCheckConstraint("ck_photo", "num_nulls(photo_key, photo_type, selfie_updated_at) IN (0, 3)");
            table.HasCheckConstraint("ck_selfie", "(selfie_status = 'None') = (photo_key IS NULL)");
        });

        builder.HasKey(p => p.Id).HasName(PrimaryKey);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Name).HasMaxLength(PlayerName.MaxLength);
        builder.Property(p => p.Position).HasConversion<string>();
        builder.Property(p => p.Experience).HasConversion<string>();
        builder.Property(p => p.SelfieStatus).HasConversion<string>();
        builder.Property<uint>("xmin").IsRowVersion();

        // The rating list of M-35, all of Baku and one district.
        builder.HasIndex(p => new { p.Rating, p.Id }).IsDescending(true, false);
        builder.HasIndex(p => new { p.District, p.Rating, p.Id }).IsDescending(false, true, false);
    }
}

internal sealed class RatingChangeConfiguration : IEntityTypeConfiguration<RatingChange>
{
    public void Configure(EntityTypeBuilder<RatingChange> builder)
    {
        builder.ToTable("rating_changes", table =>
        {
            table.HasCheckConstraint("ck_kind", "kind IN ('Start', 'Match', 'LateLeave', 'NoShow')");
            table.HasCheckConstraint("ck_shape", """
                CASE kind WHEN 'Start' THEN match_id IS NULL AND k_factor IS NULL AND delta = 0 AND was_new
                WHEN 'Match' THEN match_id IS NOT NULL AND k_factor IS NOT NULL AND abs(delta) <= k_factor
                ELSE match_id IS NOT NULL AND k_factor IS NULL AND delta < 0 END
                """);
        });

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).UseIdentityAlwaysColumn();
        builder.Property(c => c.Kind).HasConversion<string>();
        builder.HasOne<Player>().WithMany().HasForeignKey(c => c.PlayerId).OnDelete(DeleteBehavior.Restrict);

        // The business key of the match event (rule 6), and one start per player.
        builder.HasIndex(c => new { c.PlayerId, c.MatchId }).IsUnique();
        builder.HasIndex(c => c.PlayerId, "ux_rating_changes_one_start")
            .HasDatabaseName("ux_rating_changes_one_start").IsUnique().HasFilter("kind = 'Start'");
        builder.HasIndex(c => new { c.PlayerId, c.At });

        // tr_rating_changes_append_only is added by raw SQL in the migration.
    }
}

internal sealed class FriendshipConfiguration : IEntityTypeConfiguration<Friendship>
{
    public void Configure(EntityTypeBuilder<Friendship> builder)
    {
        builder.ToTable("friendships", table =>
        {
            table.HasCheckConstraint("ck_order", "low_id < high_id");
            table.HasCheckConstraint("ck_requested_by", "requested_by IN (low_id, high_id)");
            table.HasCheckConstraint("ck_status", "status IN ('Pending', 'Friends')");
            table.HasCheckConstraint("ck_accepted_at", "(status = 'Friends') = (accepted_at IS NOT NULL)");
        });

        builder.HasKey(f => new { f.LowId, f.HighId });
        builder.Property(f => f.Status).HasConversion<string>();
        builder.Property<uint>("xmin").IsRowVersion();
        builder.HasOne<Player>().WithMany().HasForeignKey(f => f.LowId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Player>().WithMany().HasForeignKey(f => f.HighId).OnDelete(DeleteBehavior.Restrict);
    }
}
