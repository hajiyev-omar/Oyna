using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Settings.Domain;

namespace Settings.Data.Configurations;

internal sealed class SettingsVersionConfiguration : IEntityTypeConfiguration<SettingsVersion>
{
    public const string PrimaryKey = "pk_versions";

    public void Configure(EntityTypeBuilder<SettingsVersion> builder)
    {
        builder.ToTable("versions", table =>
        {
            foreach (var rule in SettingRules.All)
            {
                var column = JsonNamingPolicy.SnakeCaseLower.ConvertName(rule.Name);
                table.HasCheckConstraint($"ck_{column}", $"{column} BETWEEN {rule.Min} AND {rule.Max}");
            }

            table.HasCheckConstraint("ck_changed_by", "(version = 1) = (changed_by IS NULL)");
        });

        builder.HasKey(v => v.Version).HasName(PrimaryKey);
        builder.Property(v => v.Version).ValueGeneratedNever();
        builder.HasData(SettingsVersion.Defaults);
    }
}
