using System.Globalization;
using Community.Domain;
using Microsoft.EntityFrameworkCore;

namespace Community.Data;

/// <summary>
/// Topics in every section, a pinned one, hidden replies, a writing ban and the five complaints of A-14. Topics are added once. When all five
/// complaints are decided, the next run adds five new ones, so A-14 can be shown again. The topics about Yasamal Arena and Xətai Sport are
/// written past the rule for reviews: no seeded match was played there. There is no admin yet, so nothing is in the log.
/// </summary>
internal static class DevelopmentSeed
{
    private const string IdPrefix = "5eed0000-0000-4000-e000-";

    /// <summary>Messages with complaints from here on, a hundred for every round.</summary>
    private const int FirstRound = 1000;

    private const int Anar = 2;
    private const int Vusal = 3;
    private const int Elvin = 5;
    private const int Kenan = 6;
    private const int Nicat = 7;
    private const int Orxan = 8;
    private const int Tural = 9;
    private const int Resad = 10;
    private const int Samir = 11;
    private const int Ferid = 12;
    private const int Ilqar = 13;
    private const int Ceyhun = 14;
    private const int Murad = 15;
    private const int Ruslan = 16;
    private const int Gunel = 19;

    private const int YasamalArena = 200;
    private const int XetaiSport = 400;

    private static readonly (Guid, string) Yasamal = (Guid.Parse("5eed0000-0000-4000-8000-000000000001"), "Yasamal Arena");
    private static readonly (Guid, string) Nesimi = (Guid.Parse("5eed0000-0000-4000-8000-000000000002"), "Nəsimi Park");
    private static readonly (Guid, string) Xetai = (Guid.Parse("5eed0000-0000-4000-8000-000000000003"), "Xətai Sport");

    /// <param name="Author">Index of the seeded player.</param>
    /// <param name="Quotes">Which reply of the topic, from 1; 0 is the first message.</param>
    /// <param name="HiddenFor">Hidden an hour later after one complaint with this reason.</param>
    private sealed record ReplySpec(int Author, double HoursAgo, string Text, int Likes = 0, int? Quotes = null, ComplaintReason? HiddenFor = null);

    /// <param name="Author">Null for an official one, which is pinned.</param>
    private sealed record TopicSpec(
        int No, ForumSection Section, int? Author, double HoursAgo, string Title, string Text, int Likes, params ReplySpec[] Replies)
    {
        public (Guid Id, string Name)? Complex { get; init; }
    }

    private static readonly TopicSpec[] Topics =
    [
        new(100, ForumSection.Reviews, null, 30 * 24, "Rəy yazma qaydaları",
            "Yalnız oynadığınız meydança haqqında yazın. Rəylər real təcrübəyə əsaslanmalıdır. Təhqir və reklam gizlədilir.", 31),
        new(YasamalArena, ForumSection.Reviews, Samir, 2, "Yasamal Arena: yeni örtük?",
            "Dünən oynadıq — örtük tam yenidir, top yaxşı gedir. Kim artıq orada oynayıb?", 14,
            new(Elvin, 1, "Təsdiq edirəm. Soyunma otağı da təmir olunub, isti su var.", 6),
            new(Ceyhun, 0.9, "Sizin kimi oyunçulara hər örtük yaxşıdır, gedin evdə oturun!", HiddenFor: ComplaintReason.Insult),
            new(Kenan, 0.33, "Parkinq hələ də problemdir, 20:00-dan sonra yer yoxdur.", 2, Quotes: 1),
            new(Samir, 0.2, "Metro ilə gəlmək daha rahatdır, 5 dəqiqə piyada.", 1, Quotes: 3),
            new(Resad, 0.15, "Qapının arxasındakı tor da dəyişib?")) { Complex = Yasamal },
        new(300, ForumSection.Reviews, Kenan, 26, "Nəsimi Park-da işıq zəifdir",
            "Axşam 21:00-dan sonra 2-ci meydançanın sol tərəfi qaranlıq qalır.", 5,
            new(Elvin, 24, "Bizdə də belə oldu, topu görmək çətindir.", 2),
            new(Orxan, 20, "Növbətçiyə dedik, bir projektor sönülü idi, yandırdılar.", 3, Quotes: 0),
            new(Kenan, 18, "Sağ olun, növbəti dəfə mən də deyəcəyəm.", Quotes: 2)) { Complex = Nesimi },
        new(XetaiSport, ForumSection.Reviews, Murad, 50, "Xətai Sport: hakim yox idi",
            "Meydança sahibi heç nə etmədi, bütün oyun mübahisə oldu.", 3,
            new(Samir, 48, "Hakimi əvvəlcədən özünüz tapmalısınız, meydança bunu vermir.", 2),
            new(Ferid, 45, "Razılaşmaq üçün kapitanlar oyundan qabaq danışsın.", 1)) { Complex = Xetai },
        new(500, ForumSection.Reviews, Ferid, 74, "Nəsimi Park duşları işləyir?",
            "Keçən həftə duşlar bağlı idi. Son günlər kim olub?", 2,
            new ReplySpec(Nicat, 70, "Dünən işləyirdi, amma su bir az soyuq idi.", 1)) { Complex = Nesimi },
        new(600, ForumSection.Search, Tural, 5, "Şənbə axşamı qapıçı axtarırıq",
            "Yasamal, saat 20:00, 5x5. Səviyyə orta. Gəlmək istəyən buraya yazsın.", 4,
            new(Resad, 4.5, "Mən gələ bilərəm, qapıçıyam.", 3),
            new(Anar, 4, "Rəşad gəlməsə, məni də yazın."),
            new(Ruslan, 3.5, "Butsu və əlcək satıram, ucuz, şəxsiyə yazın!", HiddenFor: ComplaintReason.Advertising),
            new(Tural, 3, "Əla, Rəşad, səni gözləyirik.", 1, Quotes: 1)),
        new(700, ForumSection.Search, 0, 30, "Yasamal FC-yə müdafiəçi lazımdır",
            "Həftədə bir dəfə oynayırıq, əsasən bazar günləri. Sakit və etibarlı oyunçu axtarırıq.", 6,
            new ReplySpec(Vusal, 28, "Bazar günləri boşam, bir oyuna gəlib baxa bilərəm.", 2)),
        new(800, ForumSection.Tactics, Elvin, 40, "5x5-də hansı düzülüş daha yaxşıdır?",
            "Biz 2-2 oynayırıq, amma ortada boşluq qalır. 1-2-1 sınayan var?", 8,
            new(Nicat, 38, "1-2-1 yaxşıdır, amma cinahlar çox qaçmalıdır.", 4),
            new(Ceyhun, 37, "Səndən taktika soruşan yoxdur, axmaq.", Quotes: 1, HiddenFor: ComplaintReason.Insult),
            new(Ilqar, 30, "2-2-də hücumçulardan biri geri qayıtsa, boşluq bağlanır.", 5)),
        new(900, ForumSection.About, Gunel, 60, "Yeni oyunçunun reytinqi nə vaxt görünür?",
            "Profilimdə «Yeni» yazılıb. Neçə oyundan sonra rəqəm çıxır?", 3,
            new ReplySpec(Elvin, 58, "10 reytinqli oyundan sonra görünür.", 7)),
    ];

    /// <param name="Of">The topic a reply is added to. Null: a topic of its own.</param>
    private sealed record CaseSpec(int No, int? Of, int Author, double HoursAgo, string Text, ComplaintReason Reason, params int[] Complained)
    {
        public string? Title { get; init; }
    }

    private static readonly CaseSpec[] Cases =
    [
        new(1, XetaiSport, Ceyhun, 6, "Oynaya bilmirsinizsə, hakimdən danışmayın, bacarıqsızlar!", ComplaintReason.Insult, Murad, Samir, Ferid),
        new(2, null, Orxan, 8, "Yeni formalar, hər ölçü var, 15 manatdan. Çatdırılma pulsuz.", ComplaintReason.Advertising, Kenan)
        {
            Title = "Ucuz forma satılır",
        },
        new(3, YasamalArena, Vusal, 0.5, "Örtük köhnədir, heç nə dəyişməyib. Vaxt itirməyin.", ComplaintReason.FalseReview, Samir),
    ];

    /// <param name="playerIds">The seeded players, the first twenty are known by their index.</param>
    public static async Task RunAsync(
        CommunityDbContext db, IReadOnlyList<Guid> playerIds, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var isFirst = !await db.Topics.AnyAsync(t => t.Id == IdOf(YasamalArena), cancellationToken);
        if (isFirst)
        {
            foreach (var topic in Topics)
            {
                Add(db, topic, playerIds, now);
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        await AddCasesAsync(db, playerIds, now, cancellationToken);
        await BanAsync(db, playerIds[Ruslan], isFirst ? now.AddHours(-2.5) : now, now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await KeepPopularAsync(db, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static void Add(CommunityDbContext db, TopicSpec spec, IReadOnlyList<Guid> playerIds, DateTimeOffset now)
    {
        var id = IdOf(spec.No);
        var at = now.AddHours(-spec.HoursAgo);
        Guid? authorId = spec.Author is { } author ? playerIds[author] : null;
        db.Topics.Add(new Topic
        {
            Id = id,
            Section = spec.Section,
            Title = spec.Title,
            AuthorId = authorId,
            IsOfficial = authorId is null,
            ComplexId = spec.Complex?.Id,
            ComplexName = spec.Complex?.Name,
            CreatedAt = at,
            PinnedAt = authorId is null ? at : null,
        });
        db.Messages.Add(new Message { Id = id, TopicId = id, AuthorId = authorId, Text = spec.Text, CreatedAt = at });
        AddLikes(db, id, spec.Likes, spec.Author, playerIds, at);

        foreach (var (reply, index) in spec.Replies.Select((r, i) => (r, i + 1)))
        {
            var replyId = IdOf(spec.No + index);
            var written = now.AddHours(-reply.HoursAgo);
            var hiddenAt = reply.HiddenFor is null ? (DateTimeOffset?)null : written.AddMinutes(10);
            db.Messages.Add(new Message
            {
                Id = replyId,
                TopicId = id,
                AuthorId = playerIds[reply.Author],
                Text = reply.Text,
                QuotedId = reply.Quotes is { } quoted ? IdOf(spec.No + quoted) : null,
                CreatedAt = written,
                HiddenAt = hiddenAt,
            });
            AddLikes(db, replyId, reply.Likes, reply.Author, playerIds, written);
            if (reply.HiddenFor is { } reason)
            {
                var complaint = new Complaint { MessageId = replyId, PlayerId = playerIds[Kenan], Reason = reason, At = written.AddMinutes(5) };
                complaint.Decide(ComplaintDecision.Hidden, hiddenAt!.Value);
                db.Complaints.Add(complaint);
            }
        }
    }

    /// <summary>From the last players backwards, so that the first player can still like everything.</summary>
    private static void AddLikes(
        CommunityDbContext db, Guid messageId, int count, int? author, IReadOnlyList<Guid> playerIds, DateTimeOffset writtenAt) =>
        db.Likes.AddRange(Enumerable.Range(0, playerIds.Count).Reverse().Where(p => p != author).Take(count)
            .Select((p, i) => new Like { MessageId = messageId, PlayerId = playerIds[p], At = writtenAt.AddSeconds(i + 1) }));

    /// <summary>The three messages of A-14 with their five complaints, when nothing of the last round is open.</summary>
    private static async Task AddCasesAsync(
        CommunityDbContext db, IReadOnlyList<Guid> playerIds, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var rounds = 0;
        while (await db.Messages.AnyAsync(m => m.Id == IdOf(FirstRound + (100 * rounds) + Cases[0].No), cancellationToken))
        {
            rounds++;
        }

        var last = Cases.Select(c => IdOf(FirstRound + (100 * (rounds - 1)) + c.No)).ToList();
        if (rounds > 0 && await db.Complaints.AnyAsync(c => last.Contains(c.MessageId) && c.Decision == null, cancellationToken))
        {
            return;
        }

        foreach (var spec in Cases)
        {
            var id = IdOf(FirstRound + (100 * rounds) + spec.No);
            var at = now.AddHours(-spec.HoursAgo);
            if (spec.Of is null)
            {
                db.Topics.Add(new Topic
                {
                    Id = id, Section = ForumSection.About, Title = spec.Title!, AuthorId = playerIds[spec.Author], CreatedAt = at,
                });
            }

            db.Messages.Add(new Message
            {
                Id = id, TopicId = spec.Of is { } topic ? IdOf(topic) : id, AuthorId = playerIds[spec.Author], Text = spec.Text, CreatedAt = at,
            });
            db.Complaints.AddRange(spec.Complained.Select((p, i) => new Complaint
            {
                MessageId = id, PlayerId = playerIds[p], Reason = spec.Reason, At = at.AddMinutes(5 + i),
            }));
        }
    }

    private static async Task BanAsync(
        CommunityDbContext db, Guid playerId, DateTimeOffset from, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var ban = await db.WritingBans.SingleOrDefaultAsync(b => b.PlayerId == playerId, cancellationToken);
        if (ban?.Until > now)
        {
            return;
        }

        if (ban is null)
        {
            ban = new WritingBan { PlayerId = playerId };
            db.WritingBans.Add(ban);
        }

        ban.Extend(from);
    }

    /// <summary>Two weeks after the seed nothing would be popular: the likes of the seeded topics move to yesterday when they are a week old.</summary>
    private static async Task KeepPopularAsync(CommunityDbContext db, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var ids = Topics.Where(t => t.Author is not null).Select(t => IdOf(t.No)).ToList();
        var likes = db.Likes.Where(l => ids.Contains(l.MessageId));
        if (!await likes.AnyAsync(l => l.At > now.AddDays(-7), cancellationToken))
        {
            await likes.ExecuteUpdateAsync(set => set.SetProperty(l => l.At, now.AddDays(-1)), cancellationToken);
        }
    }

    private static Guid IdOf(int no) => Guid.Parse(IdPrefix + no.ToString("D12", CultureInfo.InvariantCulture));
}
