using Championships.Data;
using Championships.Domain;
using Common.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Players.Contracts;
using Teams.Contracts;

namespace Championships.Features;

internal sealed record NameView(string? Az, string? Ru, string? En);

internal sealed record PrizesView(long? First, long? Second, long? Third);

internal sealed record TeamName(Guid Id, string Name);

internal record PlayerView(Guid Id, string Name, string Position, int? Rating, bool IsNew)
{
    public static PlayerView Of(Guid id, PlayerSummary player) => new(id, player.Name, player.Position, player.Rating, player.IsNew);
}

/// <param name="Rating">The one the groups were formed with.</param>
internal sealed record DrawnTeamView(Guid Id, string Name, int? Rating, bool IsNew, int Order);

internal sealed record GroupView(string? Name, IReadOnlyList<DrawnTeamView> Teams);

internal sealed record DrawView(DateTimeOffset FormedAt, IReadOnlyList<GroupView> Groups);

/// <summary>The application as the captain sees it.</summary>
internal sealed record MyApplicationView(
    Guid Id, Guid TeamId, string Status, IReadOnlyList<Guid> PlayerIds, DateTimeOffset AppliedAt, string? RejectReason)
{
    public static MyApplicationView Of(Application application) => new(
        application.Id,
        application.TeamId,
        application.Status.ToString(),
        [.. application.Squad.Select(p => p.PlayerId).Order()],
        application.AppliedAt,
        application.RejectReason);
}

/// <summary>A published championship in the list of M-42.</summary>
internal record ChampionshipCard(
    Guid Id,
    NameView Name,
    string Status,
    string Format,
    string System,
    DateOnly StartsOn,
    DateOnly EndsOn,
    DateOnly RegistrationUntil,
    bool IsOpen,
    bool IsFull,
    bool CorporateOnly,
    int Teams,
    int Places,
    PrizesView PrizesMinor,
    TeamName? Winner,
    TeamName? Second,
    TeamName? Third)
{
    /// <param name="places">Names of the teams of <see cref="PlacesAsync"/>.</param>
    public static ChampionshipCard Of(
        Championship c, int approved, IReadOnlyDictionary<Guid, TeamName> places, DateTimeOffset now) => new(
        c.Id,
        new NameView(c.NameAz, c.NameRu, c.NameEn),
        c.Status.ToString(),
        c.Format!,
        c.PlaySystem.ToString()!,
        c.StartsOn!.Value,
        c.EndsOn!.Value,
        c.RegistrationUntil!.Value,
        c.IsRegistrationOpen(now) && approved < c.Places,
        approved >= c.Places,
        c.CorporateOnly,
        approved,
        c.Places!.Value,
        new PrizesView(c.FirstPrizeMinor, c.SecondPrizeMinor, c.ThirdPrizeMinor),
        NameOf(c.WinnerTeamId, places),
        NameOf(c.SecondTeamId, places),
        NameOf(c.ThirdTeamId, places));

    /// <summary>The first three teams of these championships by id.</summary>
    public static async Task<IReadOnlyDictionary<Guid, TeamName>> PlacesAsync(
        ITeamsQueries teams, IEnumerable<Championship> championships, CancellationToken cancellationToken)
    {
        var ids = championships.SelectMany(c => new[] { c.WinnerTeamId, c.SecondTeamId, c.ThirdTeamId }).OfType<Guid>().Distinct().ToList();
        return ids.Count == 0
            ? new Dictionary<Guid, TeamName>()
            : (await teams.GetCardsAsync(ids, cancellationToken)).ToDictionary(t => t.Key, t => new TeamName(t.Key, t.Value.Name));
    }

    private static TeamName? NameOf(Guid? teamId, IReadOnlyDictionary<Guid, TeamName> names) => teamId is { } id ? names[id] : null;
}

/// <summary>What the admin sees after every change (A-12, A-13).</summary>
internal sealed record AdminChampionship(
    Guid Id,
    string Status,
    int Version,
    FormView Form,
    int Teams,
    int Waiting,
    string? CancelReason,
    DrawView? Draw,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PublishedAt);

internal sealed class ChampionshipViews(ChampionshipsDbContext db, ITeamsQueries teams)
{
    /// <summary>The championship exists.</summary>
    public async Task<AdminChampionship> AdminAsync(Guid id, CancellationToken cancellationToken)
    {
        var championship = await db.Championships.AsNoTracking().SingleAsync(c => c.Id == id, cancellationToken);
        var counts = await db.Applications.Where(a => a.ChampionshipId == id)
            .GroupBy(a => a.Status)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
        return new AdminChampionship(
            championship.Id,
            championship.Status.ToString(),
            championship.Version,
            FormView.Of(championship.Form),
            counts.GetValueOrDefault(ApplicationStatus.Approved),
            counts.GetValueOrDefault(ApplicationStatus.Waiting),
            championship.CancelReason,
            await DrawAsync(championship, cancellationToken),
            championship.CreatedAt,
            championship.PublishedAt);
    }

    /// <summary>Null until the groups are formed.</summary>
    public async Task<DrawView?> DrawAsync(Championship championship, CancellationToken cancellationToken)
    {
        if (championship.GroupsFormedAt is not { } formedAt)
        {
            return null;
        }

        var drawn = await db.Applications.AsNoTracking()
            .Where(a => a.ChampionshipId == championship.Id && a.DrawOrder != null)
            .OrderBy(a => a.DrawOrder)
            .Select(a => new { a.TeamId, a.GroupNo, a.DrawRating, Order = a.DrawOrder!.Value })
            .ToListAsync(cancellationToken);
        var cards = await teams.GetCardsAsync([.. drawn.Select(d => d.TeamId)], cancellationToken);
        return new DrawView(
            formedAt,
            [
                .. drawn.GroupBy(d => d.GroupNo).OrderBy(g => g.Key).Select(g => new GroupView(
                    g.Key is { } no ? GamePlan.GroupName(no) : null,
                    [.. g.Select(d => new DrawnTeamView(d.TeamId, cards[d.TeamId].Name, d.DrawRating, d.DrawRating is null, d.Order))])),
            ]);
    }
}

internal static class ChampionshipQueries
{
    /// <summary>Drafts are for admins only.</summary>
    public static Task<Championship?> PublishedAsync(this ChampionshipsDbContext db, Guid id, CancellationToken cancellationToken) =>
        db.Championships.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == id && c.Status != ChampionshipStatus.Draft, cancellationToken);

    /// <summary>With its squad, to look at before the lock. Null when this championship has no such application.</summary>
    public static Task<Application?> FindApplicationAsync(
        this ChampionshipsDbContext db, Guid championshipId, Guid id, CancellationToken cancellationToken) =>
        db.Applications.AsNoTracking().Include(a => a.Squad)
            .SingleOrDefaultAsync(a => a.Id == id && a.ChampionshipId == championshipId, cancellationToken);

    /// <summary>Approved teams by championship. Those without one are absent.</summary>
    public static Task<Dictionary<Guid, int>> ApprovedAsync(
        this ChampionshipsDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        db.Applications.Where(a => ids.Contains(a.ChampionshipId) && a.Status == ApplicationStatus.Approved)
            .GroupBy(a => a.ChampionshipId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
}

internal static class ChampionshipRoutes
{
    public const string Championships = "championships";
    public const string One = "championships/{id:guid}";
    public const string Admin = "admin/championships";
    public const string AdminOne = "admin/championships/{id:guid}";
    public const string AdminApplication = AdminOne + "/applications/{applicationId:guid}";

    public const string AdminGame = AdminOne + "/games/{gameId:guid}";

    public static RouteHandlerBuilder ForPlayers(this RouteHandlerBuilder route) =>
        route.WithTags("Championships").RequireAuthorization().Produces(StatusCodes.Status401Unauthorized);

    public static RouteHandlerBuilder ForAdmins(this RouteHandlerBuilder route) =>
        route.WithTags("Admin: championships")
            .RequireAuthorization(Policies.Admin)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden);

    /// <summary>For the actions on one championship: all of them answer with it.</summary>
    public static RouteHandlerBuilder ForAdminActions(this RouteHandlerBuilder route) =>
        route.ForAdmins()
            .Produces<AdminChampionship>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

    /// <summary>For the actions on one game: all of them answer with it.</summary>
    public static RouteHandlerBuilder ForGameActions(this RouteHandlerBuilder route) =>
        route.ForAdmins()
            .Produces<AdminGameView>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
}
