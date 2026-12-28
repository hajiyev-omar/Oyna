using Common.Text;
using SharedKernel;
using static Championships.Domain.ChampionshipForm;

namespace Championships.Domain;

/// <summary>In the order of A-11.</summary>
internal enum ChampionshipStatus
{
    Registration,
    Closed,
    Running,
    Draft,
    Finished,
    Cancelled,
}

/// <summary>Ids of teams.</summary>
internal sealed record Places(Guid Winner, Guid Second, Guid Third);

/// <summary>
/// The states and the rules of docs/api/championships.yaml. Changed only through <c>ChampionshipStore.ChangeAsync</c>, under the lock
/// of its row. Days are Baku days.
/// </summary>
internal sealed class Championship
{
    /// <summary>Timers run this much later than the moment people see.</summary>
    public static readonly TimeSpan TimerDelay = TimeSpan.FromSeconds(60);

    private Championship()
    {
    }

    public Guid Id { get; private set; }

    public ChampionshipStatus Status { get; private set; }

    /// <summary>Changes with the form and the status: what the admin saw last.</summary>
    public int Version { get; private set; }

    public string? NameAz { get; private set; }

    public string? NameRu { get; private set; }

    public string? NameEn { get; private set; }

    public string? Format { get; private set; }

    public PlaySystem? PlaySystem { get; private set; }

    public int? Places { get; private set; }

    public DateOnly? StartsOn { get; private set; }

    public DateOnly? EndsOn { get; private set; }

    /// <summary>The last day of the registration, the whole of it.</summary>
    public DateOnly? RegistrationUntil { get; private set; }

    public int? SquadSize { get; private set; }

    public List<Guid> ComplexIds { get; private set; } = [];

    public bool CorporateOnly { get; private set; }

    public int? MinTeamRating { get; private set; }

    public long? EntryFeeMinor { get; private set; }

    public long? FirstPrizeMinor { get; private set; }

    public long? SecondPrizeMinor { get; private set; }

    public long? ThirdPrizeMinor { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public DateTimeOffset? GroupsFormedAt { get; private set; }

    public string? CancelReason { get; private set; }

    /// <summary>The first three, only from the results of the games.</summary>
    public Guid? WinnerTeamId { get; private set; }

    public Guid? SecondTeamId { get; private set; }

    public Guid? ThirdTeamId { get; private set; }

    public ChampionshipForm Form => new(
        NameAz, NameRu, NameEn, Format, PlaySystem, Places, StartsOn, EndsOn, RegistrationUntil, SquadSize, ComplexIds, CorporateOnly,
        MinTeamRating, EntryFeeMinor, FirstPrizeMinor, SecondPrizeMinor, ThirdPrizeMinor);

    /// <summary>When a timer has something to do, by the dates of this moment. A timer for other dates finds nothing.</summary>
    public DateTimeOffset? NextStepAt => Status switch
    {
        ChampionshipStatus.Registration => RegistrationEndsAt,
        ChampionshipStatus.Closed when GroupsFormedAt is not null => BakuTime.DayStart(StartsOn!.Value),
        _ => null,
    };

    private DateTimeOffset RegistrationEndsAt => BakuTime.DayStart(RegistrationUntil!.Value.AddDays(1));

    public static Championship Create(Guid id, Guid adminId, ChampionshipForm form, DateTimeOffset now)
    {
        var championship = new Championship
        {
            Id = id, Status = ChampionshipStatus.Draft, Version = 1, CreatedBy = adminId, CreatedAt = now,
        };
        championship.Set(form);
        return championship;
    }

    /// <summary>By the clock: the timer closes the registration a minute later.</summary>
    public bool IsRegistrationOpen(DateTimeOffset now) => Status == ChampionshipStatus.Registration && now < RegistrationEndsAt;

    /// <summary>What happens by itself. Reads only the dates it has now, so it does not matter which timer asks, or when.</summary>
    public void Advance(DateTimeOffset now)
    {
        while (NextStepAt <= now)
        {
            Move(Status == ChampionshipStatus.Registration ? ChampionshipStatus.Closed : ChampionshipStatus.Running);
        }
    }

    /// <summary>The changes for the log; none when the form is the same.</summary>
    public Result<IReadOnlyList<(string Name, string? From, string? To)>> Save(ChampionshipForm form, int version, DateTimeOffset now)
    {
        if (version != Version)
        {
            return ChampionshipsErrors.VersionConflict;
        }

        var changes = Form.ChangesTo(form);
        if (changes.Count == 0)
        {
            return Result.Success(changes);
        }

        if (Status != ChampionshipStatus.Draft && CheckPublished(form, [.. changes.Select(c => c.Name)], now) is { } error)
        {
            return error;
        }

        Set(form);
        Version++;
        return Result.Success(changes);
    }

    public Result Publish(int version, DateTimeOffset now)
    {
        if (Status != ChampionshipStatus.Draft)
        {
            return WrongStatus();
        }

        if (version != Version)
        {
            return ChampionshipsErrors.VersionConflict;
        }

        if (Form.Missing() is { Count: > 0 } missing)
        {
            return ChampionshipsErrors.Incomplete(missing);
        }

        if (Misfits(Form, [Names.RegistrationUntil], now) is { Count: > 0 } wrong)
        {
            return ChampionshipsErrors.FormInvalid(wrong);
        }

        if (CorporateOnly)
        {
            return ChampionshipsErrors.CorporateNotAvailable;
        }

        PublishedAt = now;
        Move(ChampionshipStatus.Registration);
        return Result.Success();
    }

    public Result Close(DateTimeOffset now)
    {
        if (Status != ChampionshipStatus.Registration)
        {
            return WrongStatus();
        }

        // The date tells people when it closed, and the start can be moved nearer.
        var today = BakuTime.DateOf(now);
        RegistrationUntil = RegistrationUntil < today ? RegistrationUntil : today;
        Move(ChampionshipStatus.Closed);
        return Result.Success();
    }

    public Result Reopen(DateOnly until, DateTimeOffset now)
    {
        if (Status != ChampionshipStatus.Closed)
        {
            return WrongStatus();
        }

        if (GroupsFormedAt is not null)
        {
            return ChampionshipsErrors.GroupsFormed;
        }

        if (until < BakuTime.DateOf(now) || until >= StartsOn)
        {
            return ChampionshipsErrors.FormInvalid([Names.RegistrationUntil]);
        }

        RegistrationUntil = until;
        Move(ChampionshipStatus.Registration);
        return Result.Success();
    }

    /// <summary>After the last result, and again when one is corrected. True when this has finished it.</summary>
    public bool Finish(Places places)
    {
        (WinnerTeamId, SecondTeamId, ThirdTeamId) = (places.Winner, places.Second, places.Third);
        if (Status == ChampionshipStatus.Finished)
        {
            return false;
        }

        Move(ChampionshipStatus.Finished);
        return true;
    }

    /// <summary>
    /// Before there were games an admin could finish a championship without a winner. Only the seed step uses this, to repair such a row.
    /// </summary>
    public void ReturnToGames()
    {
        if (Status == ChampionshipStatus.Finished && WinnerTeamId is null)
        {
            Move(ChampionshipStatus.Running);
        }
    }

    public bool IsDayOfPlay(DateTimeOffset at) => BakuTime.DateOf(at) is var day && day >= StartsOn && day <= EndsOn;

    public Result Cancel(string reason)
    {
        if (Status is not (ChampionshipStatus.Registration or ChampionshipStatus.Closed or ChampionshipStatus.Running))
        {
            return WrongStatus();
        }

        CancelReason = reason;
        Move(ChampionshipStatus.Cancelled);
        return Result.Success();
    }

    public void SetGroupsFormed(DateTimeOffset now)
    {
        GroupsFormedAt = now;
        Version++;
    }

    /// <summary>Null while an admin may approve and reject.</summary>
    public Error? CheckDecidable() =>
        GroupsFormedAt is not null ? ChampionshipsErrors.GroupsFormed
        : Status is ChampionshipStatus.Registration or ChampionshipStatus.Closed ? null
        : WrongStatus();

    public Error WrongStatus() => ChampionshipsErrors.WrongStatus(Status);

    private Error? CheckPublished(ChampionshipForm form, IReadOnlyList<string> changed, DateTimeOffset now)
    {
        string[] editable = Status switch
        {
            ChampionshipStatus.Registration =>
                [Names.Az, Names.Ru, Names.En, Names.ComplexIds, Names.StartsOn, Names.EndsOn, Names.RegistrationUntil],
            ChampionshipStatus.Closed => [Names.Az, Names.Ru, Names.En, Names.ComplexIds, Names.StartsOn, Names.EndsOn],
            ChampionshipStatus.Running => [Names.Az, Names.Ru, Names.En, Names.ComplexIds, Names.EndsOn],
            _ => [],
        };
        return changed.Except(editable).ToList() is { Count: > 0 } locked ? ChampionshipsErrors.FieldsLocked(locked)
            : form.Missing() is { Count: > 0 } missing ? ChampionshipsErrors.Incomplete(missing)
            : Misfits(form, changed, now) is { Count: > 0 } wrong ? ChampionshipsErrors.FormInvalid(wrong)
            : null;
    }

    /// <summary>Only a day that is being set must not be over: a championship that has started still gets a new name.</summary>
    private static IReadOnlyList<string> Misfits(ChampionshipForm form, IReadOnlyList<string> changed, DateTimeOffset now)
    {
        var today = BakuTime.DateOf(now);
        (string Name, DateOnly? Day)[] days = [(Names.RegistrationUntil, form.RegistrationUntil), (Names.StartsOn, form.StartsOn)];
        return [.. form.Mismatches().Union(days.Where(d => changed.Contains(d.Name) && d.Day < today).Select(d => d.Name))];
    }

    private void Move(ChampionshipStatus status)
    {
        Status = status;
        Version++;
    }

    private void Set(ChampionshipForm form)
    {
        (NameAz, NameRu, NameEn) = (form.NameAz, form.NameRu, form.NameEn);
        (Format, PlaySystem, Places) = (form.Format, form.PlaySystem, form.Places);
        (StartsOn, EndsOn, RegistrationUntil) = (form.StartsOn, form.EndsOn, form.RegistrationUntil);
        (SquadSize, CorporateOnly, MinTeamRating) = (form.SquadSize, form.CorporateOnly, form.MinTeamRating);
        (EntryFeeMinor, ComplexIds) = (form.EntryFeeMinor, [.. form.ComplexIds]);
        (FirstPrizeMinor, SecondPrizeMinor, ThirdPrizeMinor) = (form.FirstPrizeMinor, form.SecondPrizeMinor, form.ThirdPrizeMinor);
    }
}
