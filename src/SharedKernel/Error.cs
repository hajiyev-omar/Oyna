namespace SharedKernel;

/// <summary>An expected failure. <see cref="Code"/> is stable, clients localise by it: <c>{Module}.{Reason}</c>.</summary>
public sealed record Error(string Code, string Description, ErrorType Type)
{
    public static readonly Error None = new(string.Empty, string.Empty, ErrorType.Failure);

    /// <summary>Extra values for the client, e.g. <c>attemptsLeft</c>. Copied into the problem response as extensions.</summary>
    public IReadOnlyDictionary<string, object?>? Details { get; init; }

    /// <summary>For <see cref="ErrorType.TooManyRequests"/>: becomes the <c>Retry-After</c> header.</summary>
    public TimeSpan? RetryAfter { get; init; }

    public static Error Failure(string code, string description) => new(code, description, ErrorType.Failure);

    public static Error Validation(string code, string description) => new(code, description, ErrorType.Validation);

    public static Error Problem(string code, string description) => new(code, description, ErrorType.Problem);

    public static Error NotFound(string code, string description) => new(code, description, ErrorType.NotFound);

    public static Error Conflict(string code, string description) => new(code, description, ErrorType.Conflict);

    public static Error Forbidden(string code, string description) => new(code, description, ErrorType.Forbidden);

    public static Error Unauthorized(string code, string description) => new(code, description, ErrorType.Unauthorized);

    public static Error TooManyRequests(string code, string description) => new(code, description, ErrorType.TooManyRequests);

    public Error WithDetail(string key, object? value) =>
        this with { Details = new Dictionary<string, object?>(Details ?? new Dictionary<string, object?>()) { [key] = value } };

    public Error WithRetryAfter(TimeSpan retryAfter) => this with { RetryAfter = retryAfter };
}
