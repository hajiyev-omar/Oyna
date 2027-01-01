using Fields.Domain;
using Microsoft.EntityFrameworkCore;

namespace Fields.Data;

internal sealed class FieldsDbContext(DbContextOptions<FieldsDbContext> options) : DbContext(options)
{
    public DbSet<FieldApplication> Applications => Set<FieldApplication>();

    public DbSet<ApplicationFile> ApplicationFiles => Set<ApplicationFile>();

    public DbSet<Complex> Complexes => Set<Complex>();

    public DbSet<Field> Fields => Set<Field>();

    public DbSet<OpeningHours> OpeningHours => Set<OpeningHours>();

    public DbSet<HourPrice> HourPrices => Set<HourPrice>();

    public DbSet<PriceChange> PriceChanges => Set<PriceChange>();

    public DbSet<ComplexPhoto> ComplexPhotos => Set<ComplexPhoto>();

    public DbSet<ComplexChange> ComplexChanges => Set<ComplexChange>();

    public DbSet<PhotoUpload> PhotoUploads => Set<PhotoUpload>();

    public DbSet<OwnerAction> OwnerActions => Set<OwnerAction>();

    public DbSet<AdminAction> AdminActions => Set<AdminAction>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(FieldsModule.Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(FieldsDbContext).Assembly);
    }
}
