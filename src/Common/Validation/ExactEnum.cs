namespace Common.Validation;

public static class ExactEnum
{
    /// <summary>Exact names only: Enum.Parse would also take numbers.</summary>
    public static T? Parse<T>(string? name)
        where T : struct, Enum =>
        name is not null && Enum.GetNames<T>().Contains(name) ? Enum.Parse<T>(name) : null;
}
