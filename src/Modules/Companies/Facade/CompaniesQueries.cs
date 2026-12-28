using Companies.Contracts;
using Companies.Data;
using Companies.Domain;
using Microsoft.EntityFrameworkCore;

namespace Companies.Facade;

internal sealed class CompaniesQueries(CompaniesDbContext db) : ICompaniesQueries
{
    public Task<int> CountWaitingApplicationsAsync(CancellationToken cancellationToken) =>
        db.Applications.CountAsync(a => a.Status == ApplicationStatus.Submitted, cancellationToken);
}
