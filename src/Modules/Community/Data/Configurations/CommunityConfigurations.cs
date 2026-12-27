using Community.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Community.Data.Configurations;

internal static class Names
{
    /// <summary>'A', 'B' for a CHECK.</summary>
    public static string Of<T>()
        where T : struct, Enum => string.Join(", ", Enum.GetNames<T>().Select(n => $"'{n}'"));
}

internal sealed class TopicConfiguration : IEntityTypeConfiguration<Topic>
{
    public void Configure(EntityTypeBuilder<Topic> builder)
    {
        builder.ToTable("topics", table =>
        {
            table.HasCheckConstraint("ck_section", $"section IN ({Names.Of<ForumSection>()})");
            table.HasCheckConstraint("ck_title", $"char_length(title) BETWEEN {ForumRules.MinTitle} AND {ForumRules.MaxTitle}");
            table.HasCheckConstraint("ck_author", "is_official = (author_id IS NULL)");
            table.HasCheckConstraint("ck_complex",
                "(section = 'Reviews' AND NOT is_official) = (complex_id IS NOT NULL) AND (complex_id IS NULL) = (complex_name IS NULL)");
        });

        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Section).HasConversion<string>().IsRequired();
        builder.HasIndex(t => new { t.Section, t.CreatedAt });
        builder.HasIndex(t => new { t.AuthorId, t.CreatedAt });
    }
}

internal sealed class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> builder)
    {
        builder.ToTable("messages", table =>
        {
            table.HasCheckConstraint("ck_text", $"char_length(text) BETWEEN 1 AND {ForumRules.MaxText}");
            table.HasCheckConstraint("ck_reply_author", "id = topic_id OR author_id IS NOT NULL");
            table.HasCheckConstraint("ck_quote", "quoted_id IS NULL OR (id <> topic_id AND quoted_id <> id)");
        });

        builder.HasKey(m => m.Id);
        builder.HasAlternateKey(m => new { m.Id, m.TopicId });
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Ignore(m => m.IsHidden);
        builder.Ignore(m => m.IsFirst);
        builder.HasOne<Topic>().WithMany().HasForeignKey(m => m.TopicId).OnDelete(DeleteBehavior.Restrict);
        // Only a message of the same topic can be quoted.
        builder.HasOne<Message>().WithMany()
            .HasForeignKey(m => new { m.QuotedId, m.TopicId })
            .HasPrincipalKey(m => new { m.Id, m.TopicId })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(m => new { m.TopicId, m.CreatedAt });
        builder.HasIndex(m => new { m.AuthorId, m.CreatedAt });
        builder.HasIndex(m => m.HiddenAt).HasFilter("hidden_at IS NOT NULL");
    }
}

internal sealed class LikeConfiguration : IEntityTypeConfiguration<Like>
{
    public void Configure(EntityTypeBuilder<Like> builder)
    {
        builder.ToTable("likes");
        builder.HasKey(l => new { l.MessageId, l.PlayerId });
        builder.HasOne<Message>().WithMany().HasForeignKey(l => l.MessageId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ComplaintConfiguration : IEntityTypeConfiguration<Complaint>
{
    public void Configure(EntityTypeBuilder<Complaint> builder)
    {
        builder.ToTable("complaints", table =>
        {
            table.HasCheckConstraint("ck_reason", $"reason IN ({Names.Of<ComplaintReason>()})");
            table.HasCheckConstraint("ck_comment", "reason <> 'Other' OR comment IS NOT NULL");
            table.HasCheckConstraint("ck_decision", $"decision IN ({Names.Of<ComplaintDecision>()})");
            table.HasCheckConstraint("ck_decided", "(decision IS NULL) = (decided_at IS NULL)");
        });

        builder.HasKey(c => new { c.MessageId, c.PlayerId });
        builder.Property(c => c.Reason).HasConversion<string>().IsRequired();
        builder.Property(c => c.Decision).HasConversion<string>();
        builder.HasOne<Message>().WithMany().HasForeignKey(c => c.MessageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => new { c.PlayerId, c.At });
        builder.HasIndex(c => c.MessageId, "ix_complaints_open").HasDatabaseName("ix_complaints_open").HasFilter("decision IS NULL");
    }
}

internal sealed class WritingBanConfiguration : IEntityTypeConfiguration<WritingBan>
{
    public void Configure(EntityTypeBuilder<WritingBan> builder)
    {
        builder.ToTable("writing_bans");
        builder.HasKey(b => b.PlayerId);
        builder.Property(b => b.PlayerId).ValueGeneratedNever();
    }
}

internal sealed class AdminActionConfiguration : IEntityTypeConfiguration<AdminAction>
{
    public void Configure(EntityTypeBuilder<AdminAction> builder)
    {
        builder.ToTable("admin_actions", table =>
        {
            table.HasCheckConstraint("ck_action", $"action IN ({Names.Of<AdminActionType>()})");
            table.HasCheckConstraint("ck_reason", "(action IN ('MessageShown', 'WritingBanLifted')) = (reason IS NOT NULL)");
            table.HasCheckConstraint("ck_message", "(action = 'WritingBanLifted') = (message_id IS NULL)");
        });

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Action).HasConversion<string>().IsRequired();
        builder.HasOne<Message>().WithMany().HasForeignKey(a => a.MessageId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => new { a.PlayerId, a.At });
    }
}
