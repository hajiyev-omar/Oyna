using System.Net;
using System.Net.Http.Json;
using Identity.Security;
using IntegrationTests.Api;
using IntegrationTests.Bookings;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;

namespace IntegrationTests.Identity;

/// <summary>Identity:TestCode from appsettings.Development.json: a fixed code, only for test numbers, only in Development.</summary>
[Collection(PostgresCollection.Name)]
public sealed class TestCodeTests(PostgresFixture postgres)
{
    private const string TestCode = "123456";

    [Fact]
    public async Task Test_number_should_sign_in_with_the_fixed_code_in_Development()
    {
        await using var factory = new DevelopmentFactory(postgres);
        var client = factory.CreateClient();
        var phone = TestSecrets.NewPhone();

        (await client.PostAsJsonAsync("/api/v1/auth/otp", new { phone })).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var response = await client.PostAsJsonAsync(
            "/api/v1/auth/otp/verify", new { phone, code = TestCode, client = "mobile" });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Other_numbers_should_still_get_random_codes_in_Development()
    {
        var sms = new CapturedSms();
        await using var development = new DevelopmentFactory(postgres);
        await using var factory = development.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<ISmsSender>(sms)));
        var client = factory.CreateClient();

        // Outside +99450000xxxx, still fake. Two numbers: both random codes being 123456 is a 1 in 10^12 chance.
        string[] phones = ["+994500010001", "+994500010002"];
        foreach (var phone in phones)
        {
            (await client.PostAsJsonAsync("/api/v1/auth/otp", new { phone })).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        }

        phones.Select(sms.CodeFor).ShouldNotBe([TestCode, TestCode]);
    }

    [Fact]
    public async Task Start_should_fail_with_a_test_code_outside_Development()
    {
        await using var factory = new ApiFactory(
            postgres, new Dictionary<string, string?> { ["Identity:TestCode"] = TestCode });

        Should.Throw<OptionsValidationException>(() => factory.CreateClient())
            .Message.ShouldContain("Identity:TestCode");
    }
}
