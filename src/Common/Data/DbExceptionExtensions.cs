using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Common.Data;

/// <summary>Recognises PostgreSQL constraint violations so handlers can turn them into domain errors.</summary>
public static class DbExceptionExtensions
{
    public const string UniqueViolation = "23505";
    public const string CheckViolation = "23514";
    public const string ExclusionViolation = "23P01";

    public static bool IsExclusionViolation(this Exception exception, string? constraint = null) =>
        exception.IsViolation(ExclusionViolation, constraint);

    public static bool IsUniqueViolation(this Exception exception, string? constraint = null) =>
        exception.IsViolation(UniqueViolation, constraint);

    public static bool IsCheckViolation(this Exception exception, string? constraint = null) =>
        exception.IsViolation(CheckViolation, constraint);

    // EF may wrap the database error more than once (e.g. InvalidOperationException -> DbUpdateException -> PostgresException).
    private static bool IsViolation(this Exception exception, string sqlState, string? constraint)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres)
            {
                return postgres.SqlState == sqlState && (constraint is null || postgres.ConstraintName == constraint);
            }
        }

        return false;
    }
}
