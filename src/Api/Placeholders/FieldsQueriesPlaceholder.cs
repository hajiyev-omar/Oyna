using Fields.Contracts;

namespace Api.Placeholders;

/// <summary>
/// Stands in for the Fields module until it exists, so the container validates in Development and
/// <c>--migrate</c> runs. Every field is unknown, so HoldSlot answers <c>Bookings.FieldNotFound</c>.
/// Registered with TryAdd: the real Fields registration wins. Delete this file when Fields lands.
/// </summary>
internal sealed class FieldsQueriesPlaceholder(ILogger<FieldsQueriesPlaceholder> logger) : IFieldsQueries
{
    private int _warned;

    public Task<FieldSlotQuote> GetSlotQuoteAsync(
        Guid fieldId, DateTimeOffset startsAt, DateTimeOffset endsAt, CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _warned, 1) == 0)
        {
            logger.LogWarning("The Fields module does not exist yet: every field is reported as not found.");
        }

        return Task.FromResult(new FieldSlotQuote(SlotQuoteStatus.FieldNotFound, Guid.Empty, 0));
    }
}
