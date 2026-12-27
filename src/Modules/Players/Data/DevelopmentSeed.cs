using Common.Files;
using Common.Text;
using Microsoft.EntityFrameworkCore;
using Players.Domain;

namespace Players.Data;

/// <summary>
/// Twenty players for local work and 64 more for the teams of the championships. The rating logs point to made-up match ids. A player who
/// has a profile is left alone, and so are friendships between two players who were both there before.
/// </summary>
internal static class DevelopmentSeed
{
    /// <summary>Has no ticket until a photo comes.</summary>
    private const int WithoutPhoto = 18;

    private const int WithPhoto = 20;

    private static readonly string[] MoreNames =
    [
        "Rauf", "Emin", "Ramil", "Tərlan", "Zaur", "Elnur", "Fuad", "Kamran", "Mahir", "Natiq", "Pərviz", "Rövşən", "Seymur", "Toğrul",
        "Vahid", "Yusif", "Azər", "Bəxtiyar", "Coşqun", "Daşqın", "Eldar", "Famil", "Hikmət", "İlkin", "Kamal", "Lətif", "Məhəmməd", "Nurlan",
        "Oktay", "Pünhan", "Rüfət", "Sənan",
    ];

    private static readonly (string Name, Position Position, string District, Experience Experience, int Rating, int Matches)[] Specs =
    [
        ("Ömər", Position.Forward, "Yasamal", Experience.Regular, 1540, 48),
        ("Səbuhi", Position.Forward, "Nəsimi", Experience.Club, 1842, 60),
        ("Anar", Position.Goalkeeper, "Xətai", Experience.Club, 1810, 55),
        ("Vüsal", Position.Defender, "Yasamal", Experience.Club, 1795, 52),
        ("Cavid", Position.Forward, "Binəqədi", Experience.Club, 1776, 50),
        ("Elvin", Position.Defender, "Yasamal", Experience.Club, 1610, 40),
        ("Kənan", Position.Midfielder, "Nərimanov", Experience.Regular, 1505, 36),
        ("Nicat", Position.Goalkeeper, "Nizami", Experience.Regular, 1480, 33),
        ("Orxan", Position.Forward, "Səbail", Experience.Club, 1470, 30),
        ("Tural Həsənov", Position.Forward, "Xətai", Experience.Regular, 1390, 18),
        ("Rəşad M.", Position.Goalkeeper, "Yasamal", Experience.Regular, 1350, 31),
        ("Samir", Position.Midfielder, "Suraxanı", Experience.Regular, 1350, 22),
        ("Fərid", Position.Defender, "Sabunçu", Experience.Regular, 1235, 20),
        ("İlqar", Position.Midfielder, "Xəzər", Experience.Rare, 1160, 16),
        ("Ceyhun B.", Position.Defender, "Qaradağ", Experience.Rare, 1120, 12),
        ("Murad", Position.Midfielder, "Nəsimi", Experience.Rare, 1005, 14),
        ("Ruslan", Position.Forward, "Binəqədi", Experience.Club, 1330, 4),
        ("Şahin", Position.Defender, "Yasamal", Experience.Regular, 1185, 2),
        ("Əli", Position.Midfielder, "Pirallahı", Experience.Rare, 1100, 0),
        ("Günel", Position.Midfielder, "Nərimanov", Experience.Regular, 1200, 0),
        .. Enumerable.Range(0, 64).Select(More),
    ];

    /// <summary>Indexes in <see cref="Specs"/>; the first one asked.</summary>
    private static readonly (int From, int To, bool Accepted)[] Pairs =
    [
        (0, 5, true), (0, 6, true), (8, 0, true), (10, 0, true), (0, 11, true), (12, 0, true),
        (7, 0, false), (9, 0, false), (0, 1, false),
        (1, 2, true), (2, 3, true), (3, 4, true), (5, 10, true), (6, 19, true), (13, 14, true), (16, 1, false), (17, 5, false),
    ];

    public static async Task RunAsync(
        PlayersDbContext db,
        IFileStorage storage,
        IReadOnlyList<Guid> userIds,
        PlayersOptions options,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (userIds.Count != Specs.Length)
        {
            throw new ArgumentException($"The seed needs {Specs.Length} users.", nameof(userIds));
        }

        var present = await db.Players.Where(p => userIds.Contains(p.Id)).Select(p => p.Id).ToListAsync(cancellationToken);
        for (var i = 0; i < Specs.Length; i++)
        {
            if (!present.Contains(userIds[i]))
            {
                Add(db, i, userIds[i], options, now);
            }
        }

        foreach (var (from, to, accepted) in Pairs)
        {
            if (present.Contains(userIds[from]) && present.Contains(userIds[to]))
            {
                continue;
            }

            var (low, high) = Friendship.Pair(userIds[from], userIds[to]);
            db.Friendships.Add(new Friendship
            {
                LowId = low,
                HighId = high,
                RequestedBy = userIds[from],
                Status = accepted ? FriendshipStatus.Friends : FriendshipStatus.Pending,
                RequestedAt = now.AddDays(-2).AddMinutes(from),
                AcceptedAt = accepted ? now.AddDays(-1) : null,
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        for (var i = 0; i < Specs.Length; i++)
        {
            if (i is < WithPhoto and not WithoutPhoto)
            {
                await AddPhotoAsync(db, storage, i, userIds[i], now, cancellationToken);
            }
        }
    }

    /// <summary>Eight for each team: a goalkeeper, two defenders and so on. One of them is new. Below the first ten of the rating list.</summary>
    private static (string, Position, string, Experience, int, int) More(int index)
    {
        var (team, place) = (index / 8, index % 8);
        var position = place switch
        {
            1 => Position.Goalkeeper,
            2 or 3 => Position.Defender,
            4 or 5 => Position.Midfielder,
            _ => Position.Forward,
        };
        var (rating, matches) = place == 7 ? (1190 + (team * 5), 3) : (1320 - (index * 7 % 300), 10 + (index % 5));
        return ($"{MoreNames[index % 32]} {(index < 32 ? 'Q' : 'Ə')}.", position, Districts.All[team], Experience.Regular, rating, matches);
    }

    /// <summary>Only when there is none.</summary>
    private static async Task AddPhotoAsync(
        PlayersDbContext db, IFileStorage storage, int index, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var player = await db.Players.SingleAsync(p => p.Id == userId, cancellationToken);
        if (player.PhotoKey is null)
        {
            var key = $"players/{userId}/{Guid.NewGuid()}";
            await storage.SaveAsync(key, PlaceholderPhoto.Png(index), FileType.Png, cancellationToken);
            player.SetPhoto(key, FileType.Png, now);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>One match every three days up to yesterday, wins and losses that end exactly at the wanted rating.</summary>
    private static void Add(PlayersDbContext db, int index, Guid userId, PlayersOptions options, DateTimeOffset now)
    {
        var (name, position, district, experience, target, matches) = Specs[index];
        var lastMatch = now.AddDays(-1);
        var (player, start) = Player.Create(
            userId, name, position, district, experience, options, lastMatch.AddDays(-3 * matches));
        db.Players.Add(player);
        db.RatingChanges.Add(start);

        for (var left = matches; left > 0; left--)
        {
            var played = matches - left;
            var even = (target - player.Rating) / left;
            var swing = left == 1 ? 0 : played % 2 == 0 ? 7 : -7;
            db.RatingChanges.Add(player.ApplyMatch(
                Guid.Parse($"5eed0000-0000-4000-9000-{index:D4}{played:D8}"),
                even + swing,
                options,
                lastMatch.AddDays(-3 * (left - 1))));
        }
    }
}
