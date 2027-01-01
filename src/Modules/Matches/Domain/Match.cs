using System.Security.Cryptography;
using System.Text;
using NetTopologySuite.Geometries;
using Settings.Contracts;

namespace Matches.Domain;

/// <summary>Who can join, the switches of M-15.</summary>
internal enum MatchAccess
{
    /// <summary>By invitation or link.</summary>
    Closed,

    /// <summary>Everyone who fits, at once.</summary>
    Open,

    /// <summary>In the same list, but the captain accepts.</summary>
    OpenByRequest,
}

/// <summary>Named as in Players.</summary>
internal enum Position
{
    Goalkeeper,
    Defender,
    Midfielder,
    Forward,
}

internal enum MatchStatus
{
    Active,
    Finished,
    Cancelled,
}

internal enum CancelReason
{
    ByCaptain,
    NotGathered,
    ByOwner,
    ByAdmin,

    /// <summary>The slot was lost although the match was created. The shared locks make it impossible; this is the way out.</summary>
    HoldExpired,
}

/// <summary>What the captain sets on M-15 and changes on M-18c.</summary>
internal sealed record Conditions(MatchAccess Access, int? RatingMin, int? RatingMax, Position? NeededPosition)
{
    public const int MaxRating = 5000;

    /// <summary>Always true for a new player: a refusal would tell the hidden rating.</summary>
    public bool FitsRating(int? visibleRating) =>
        RatingMin is null || visibleRating is null || (visibleRating >= RatingMin && visibleRating <= RatingMax);

    public byte[] Hash(Guid bookingId) => SHA256.HashData(Encoding.UTF8.GetBytes(
        $"create|{bookingId:N}|{Access}|{RatingMin}|{RatingMax}|{NeededPosition}"));
}

/// <summary>The field as it was at the creation: the lists and the distance never ask Fields.</summary>
internal sealed record MatchField(
    Guid Id, string Name, string ComplexName, string Address, string District, Point Location, string Format, bool Indoor)
{
    /// <summary>Two sides of the format: 5x5 is 10 places.</summary>
    public int Capacity => 2 * int.Parse(Format.AsSpan(0, Format.IndexOf('x')), System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// matches.matches (E2 of the core document). Everything that comes from the settings is stored at the creation. Seats are
/// changed only through <see cref="Lobby"/>.
/// </summary>
internal sealed class Match
{
    public const int GatherLeadHours = 3;
    public const int GatherMinMinutes = 30;

    /// <summary>A match that was full after <see cref="FreeLeaveUntil"/> survives the deadline with this many empty places.</summary>
    public const int MaxEmptyAfterFull = 2;

    /// <summary>Timers fire this long after the deadline the user sees (rule 8).</summary>
    public static readonly TimeSpan TimerDelay = TimeSpan.FromSeconds(60);

    private Match()
    {
    }

    public Guid Id { get; private set; }

    public Guid BookingId { get; private set; }

    public Guid CaptainId { get; set; }

    public int Capacity { get; private set; }

    public MatchAccess Access { get; private set; }

    public int? RatingMin { get; private set; }

    public int? RatingMax { get; private set; }

    public Position? NeededPosition { get; private set; }

    public MatchStatus Status { get; private set; }

    public CancelReason? CancelReason { get; private set; }

    /// <summary>What the owner of the field or an admin wrote for the players.</summary>
    public string? CancelNote { get; private set; }

    /// <summary>Repair, OwnUse or Other, when the owner has closed this time.</summary>
    public string? ClosingReason { get; private set; }

    public DateTimeOffset StartsAt { get; private set; }

    public DateTimeOffset EndsAt { get; private set; }

    /// <summary>In qəpik, for information: it is paid at the field.</summary>
    public long PriceMinor { get; private set; }

    public Guid FieldId { get; private set; }

    public string FieldName { get; private set; } = null!;

    public string ComplexName { get; private set; } = null!;

    public string Address { get; private set; } = null!;

    public string District { get; private set; } = null!;

    /// <summary>X is the longitude, Y the latitude.</summary>
    public Point Location { get; private set; } = null!;

    public string Format { get; private set; } = null!;

    public bool Indoor { get; private set; }

    /// <summary>max(start − 3 h, creation + 30 min), see A3 of the core document.</summary>
    public DateTimeOffset GatherDeadline { get; private set; }

    public DateTimeOffset FreeLeaveUntil { get; private set; }

    public DateTimeOffset EntryOpensAt { get; private set; }

    public int SecondCaptainHours { get; private set; }

    public int NoResultHours { get; private set; }

    /// <summary>The match was full at some moment after <see cref="FreeLeaveUntil"/>. Never goes back.</summary>
    public bool WasFullLate { get; set; }

    public string InviteCode { get; set; } = null!;

    public Guid? SideBCaptainId { get; set; }

    /// <summary>The captain has confirmed the sides.</summary>
    public DateTimeOffset? SplitAt { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Grows with every saved change; goes into integration events.</summary>
    public long Version { get; set; } = 1;

    public Conditions Conditions => new(Access, RatingMin, RatingMax, NeededPosition);

    public static Match Create(
        Guid id,
        Guid bookingId,
        Guid captainId,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        long priceMinor,
        MatchField field,
        Conditions conditions,
        string inviteCode,
        PlatformSettings settings,
        DateTimeOffset now)
    {
        var match = new Match
        {
            Id = id,
            BookingId = bookingId,
            CaptainId = captainId,
            Capacity = field.Capacity,
            Status = MatchStatus.Active,
            StartsAt = startsAt,
            EndsAt = endsAt,
            PriceMinor = priceMinor,
            FieldId = field.Id,
            FieldName = field.Name,
            ComplexName = field.ComplexName,
            Address = field.Address,
            District = field.District,
            Location = field.Location,
            Format = field.Format,
            Indoor = field.Indoor,
            GatherDeadline = Max(startsAt.AddHours(-GatherLeadHours), now.AddMinutes(GatherMinMinutes)),
            FreeLeaveUntil = startsAt.AddHours(-settings.FreeCancellationHours),
            EntryOpensAt = startsAt.AddMinutes(-settings.EntryOpensMinutes),
            SecondCaptainHours = settings.SecondCaptainHours,
            NoResultHours = settings.NoResultHours,
            InviteCode = inviteCode,
            CreatedAt = now,
        };
        match.Change(conditions);
        return match;
    }

    public void Change(Conditions conditions) =>
        (Access, RatingMin, RatingMax, NeededPosition) =
            (conditions.Access, conditions.RatingMin, conditions.RatingMax, conditions.NeededPosition);

    public void Cancel(CancelReason reason, string? note, string? closingReason)
    {
        Status = MatchStatus.Cancelled;
        (CancelReason, CancelNote, ClosingReason) = (reason, note, closingReason);
    }

    public void Finish() => Status = MatchStatus.Finished;

    /// <summary>The BookingEnded timer is a minute late; the clock is not.</summary>
    public MatchStatus StatusAt(DateTimeOffset now) =>
        Status == MatchStatus.Active && now >= EndsAt ? MatchStatus.Finished : Status;

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a >= b ? a : b;
}

/// <summary>The secret of the invitation link. Shown as <c>OYN-7K2Q9M</c>, stored without the prefix.</summary>
internal static class InviteCodes
{
    public const string Prefix = "OYN-";
    private const int Length = 6;

    /// <summary>Without 0, O, 1 and I: people read the code aloud.</summary>
    private const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    public static string New() => RandomNumberGenerator.GetString(Alphabet, Length);

    /// <summary>As stored, or null when it cannot be a code.</summary>
    public static string? Parse(string text)
    {
        var code = text.Trim().ToUpperInvariant();
        code = code.StartsWith(Prefix, StringComparison.Ordinal) ? code[Prefix.Length..] : code;
        return code.Length == Length && code.All(Alphabet.Contains) ? code : null;
    }
}
