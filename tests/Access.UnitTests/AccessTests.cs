using System.Security.Cryptography;
using System.Text;
using Access.Domain;
using Access.Features.Scanner;
using Microsoft.Extensions.Options;
using OtpNet;
using Shouldly;

namespace Access.UnitTests;

public sealed class AccessTests
{
    private const short Key = 1;
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 16, 0, 0, TimeSpan.Zero);
    private static readonly Guid TicketId = Guid.NewGuid();
    private static readonly string KeyOne = NewKey();

    private readonly TicketCodes _codes = CodesWith((1, KeyOne));

    // ---- codes ----

    /// <summary>What the phone does: the secret of the API in any TOTP library, checked with the vectors of RFC 6238 (8 digits, SHA-1).</summary>
    [Theory]
    [InlineData(59, "94287082")]
    [InlineData(1111111109, "07081804")]
    [InlineData(20000000000, "65353130")]
    public void The_library_should_count_as_the_standard_says(long unixSeconds, string code) =>
        new Totp(Encoding.ASCII.GetBytes("12345678901234567890"), 30, OtpHashMode.Sha1, 8)
            .ComputeTotp(DateTimeOffset.FromUnixTimeSeconds(unixSeconds).UtcDateTime).ShouldBe(code);

    [Fact]
    public void The_phone_should_get_the_same_code_from_the_secret()
    {
        var phone = new Totp(Base32Encoding.ToBytes(_codes.SecretOf(TicketId, Key)), 15, OtpHashMode.Sha1, 8);

        for (var i = 0; i < 20; i++)
        {
            var at = Now.AddSeconds(7 * i);
            _codes.IsRight(TicketId, Key, phone.ComputeTotp(at.UtcDateTime), at).ShouldBeTrue();
        }
    }

    /// <summary>The periods start at :00, :15, :30 and :45.</summary>
    [Theory]
    [InlineData(-16, false)]
    [InlineData(-15, true)]
    [InlineData(0, true)]
    [InlineData(29, true)]
    [InlineData(30, false)]
    [InlineData(3600, false)]
    public void A_code_should_live_one_period_longer_and_no_more(int secondsLater, bool isRight)
    {
        var code = _codes.CodeAt(TicketId, Key, Now);

        _codes.IsRight(TicketId, Key, code, Now.AddSeconds(secondsLater)).ShouldBe(isRight);
    }

    [Fact]
    public void Another_ticket_or_another_key_should_have_other_codes()
    {
        var code = _codes.CodeAt(TicketId, Key, Now);
        var both = CodesWith((1, KeyOne), (2, NewKey()));

        _codes.IsRight(Guid.NewGuid(), Key, code, Now).ShouldBeFalse();
        both.CurrentKeyId.ShouldBe((short)2);
        both.IsRight(TicketId, 1, code, Now).ShouldBeTrue("the old key is still there");
        both.IsRight(TicketId, 2, code, Now).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => _codes.SecretOf(TicketId, 2));
    }

    [Fact]
    public void Only_our_text_and_8_digits_should_be_read()
    {
        TicketCodes.Read($"OYNA1.{TicketId}.12345678").ShouldBe((TicketId, "12345678"));
        TicketCodes.Read("1234 5678").ShouldBe((null, "12345678"));
        foreach (var text in new[]
                 {
                     "", "1234567", "123456789", "1234567a", "١٢٣٤٥٦٧٨", "https://oyna.az", $"OYNA2.{TicketId}.12345678",
                     $"OYNA1.{TicketId}.1234", $"OYNA1.{TicketId}", "OYNA1.x.12345678", $"OYNA1.{TicketId}.12345678.1",
                 })
        {
            TicketCodes.Read(text).ShouldBeNull(text);
        }
    }

    [Fact]
    public void Weak_or_missing_keys_should_stop_the_start_and_never_be_printed()
    {
        var weak = Convert.ToBase64String(RandomNumberGenerator.GetBytes(31));

        Validate().Failed.ShouldBeTrue();
        Validate((1, KeyOne)).Succeeded.ShouldBeTrue();
        Validate((0, KeyOne)).Failed.ShouldBeTrue();
        Validate((40000, KeyOne)).Failed.ShouldBeTrue();
        Validate((1, "not base64")).Failed.ShouldBeTrue();
        var failure = Validate((1, KeyOne), (2, weak));
        failure.Failed.ShouldBeTrue();
        failure.FailureMessage.ShouldContain("Access:TicketKeys:2");
        failure.FailureMessage.ShouldNotContain(weak);
    }

    // ---- the working day ----

    [Theory]
    [InlineData("2026-12-26T05:59:59+04:00", "2026-12-25")]
    [InlineData("2026-12-26T06:00:00+04:00", "2026-12-26")]
    [InlineData("2026-12-26T23:00:00+04:00", "2026-12-26")]
    [InlineData("2026-12-27T01:00:00+04:00", "2026-12-26")]
    public void The_day_should_last_from_6_to_6_in_Baku(string at, string date)
    {
        var day = WorkingDay.Of(DateTimeOffset.Parse(at).ToUniversalTime());

        day.Date.ShouldBe(DateOnly.Parse(date));
        day.From.ShouldBe(DateTimeOffset.Parse($"{date}T06:00:00+04:00"));
        (day.To - day.From).ShouldBe(TimeSpan.FromDays(1));
    }

    /// <summary>A match from 20:00 to 21:00 in Baku on the 26th, open from 19:30.</summary>
    [Theory]
    [InlineData("2026-12-26T19:29:59+04:00", "Access.TooEarly")]
    [InlineData("2026-12-26T19:30:00+04:00", null)]
    [InlineData("2026-12-26T20:59:59+04:00", null)]
    [InlineData("2026-12-26T21:00:00+04:00", "Access.MatchOver")]
    [InlineData("2026-12-27T05:59:00+04:00", "Access.MatchOver")]
    [InlineData("2026-12-27T06:00:00+04:00", "Access.WrongDay")]
    [InlineData("2026-12-26T05:00:00+04:00", "Access.WrongDay")]
    [InlineData("2026-12-25T20:00:00+04:00", "Access.WrongDay")]
    public void The_time_should_have_its_own_refusals(string now, string? code) =>
        Gate.CheckTime(Now, Now.AddMinutes(-30), Now.AddHours(1), DateTimeOffset.Parse(now))?.Code.ShouldBe(code);

    [Fact]
    public void An_open_match_should_stay_today_when_the_day_changes_in_the_middle()
    {
        var start = DateTimeOffset.Parse("2026-12-26T05:30:00+04:00");

        Gate.CheckTime(start, start.AddMinutes(-30), start.AddHours(1), start.AddMinutes(40)).ShouldBeNull();
        WorkingDay.IsToday(start, start.AddMinutes(-30), start.AddHours(1), start.AddMinutes(40)).ShouldBeTrue();
        WorkingDay.IsToday(start, start.AddMinutes(-30), start.AddHours(1), start.AddHours(1)).ShouldBeFalse();
    }

    // ---- helpers ----

    private static string NewKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static AccessOptions OptionsWith(params (int Id, string Key)[] keys) =>
        new() { TicketKeys = keys.ToDictionary(k => k.Id, k => k.Key) };

    private static TicketCodes CodesWith(params (int, string)[] keys) => new(Options.Create(OptionsWith(keys)));

    private static ValidateOptionsResult Validate(params (int, string)[] keys) =>
        new AccessOptionsValidator().Validate(null, OptionsWith(keys));
}
