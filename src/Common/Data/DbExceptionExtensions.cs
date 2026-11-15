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

    private static bool IsViolation(this Exception exception, string sqlState, string? constraint)
    {
        var postgres = exception as PostgresException
                       ?? (exception as DbUpdateException)?.InnerException as PostgresException
                       ?? exception.InnerException as PostgresException;

        return postgres is not null
               && postgres.SqlState == sqlState
               && (constraint is null || postgres.ConstraintName == constraint);
    }
}
