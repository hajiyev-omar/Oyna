using Microsoft.EntityFrameworkCore;

namespace Api.Database;

/// <summary>
/// Owns no tables. Its only migration installs the PostgreSQL extensions that module migrations rely on
/// (btree_gist for exclusion constraints, postgis for geo). It must run before every module migration.
/// </summary>
internal sealed class BootstrapDbContext(DbContextOptions<BootstrapDbContext> options) : DbContext(options);
