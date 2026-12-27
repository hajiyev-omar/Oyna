using Community.Contracts;
using Community.Data;
using Microsoft.EntityFrameworkCore;

namespace Community.Facade;

internal sealed class CommunityQueries(CommunityDbContext db) : ICommunityQueries
{
    public Task<int> CountOpenComplaintsAsync(CancellationToken cancellationToken) =>
        db.Complaints.CountAsync(c => c.Decision == null, cancellationToken);
}
