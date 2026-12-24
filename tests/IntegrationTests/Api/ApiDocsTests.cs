using System.Net;
using System.Text.Json;
using IntegrationTests.Bookings;
using Shouldly;

namespace IntegrationTests.Api;

/// <summary>Swagger UI and the OpenAPI document exist in Development and nowhere else.</summary>
[Collection(PostgresCollection.Name)]
public sealed class ApiDocsTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Development_should_serve_Swagger_UI_and_a_document_with_the_Bearer_scheme()
    {
        await using var factory = new DevelopmentFactory(postgres);
        var client = factory.CreateClient();

        (await client.GetAsync("/swagger/index.html")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await client.GetAsync("/openapi/v1.json");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;

        var scheme = root.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer");
        scheme.GetProperty("type").GetString().ShouldBe("http");
        scheme.GetProperty("scheme").GetString().ShouldBe("bearer");

        var paths = root.GetProperty("paths");
        paths.GetProperty("/api/v1/auth/me").GetProperty("get").TryGetProperty("security", out _).ShouldBeTrue();
        paths.GetProperty("/api/v1/auth/otp").GetProperty("post").TryGetProperty("security", out _).ShouldBeFalse();
        paths.GetProperty("/api/v1/bookings/holds").GetProperty("post").TryGetProperty("security", out _).ShouldBeTrue();
    }

    [Theory]
    [InlineData("/swagger/index.html")]
    [InlineData("/openapi/v1.json")]
    public async Task Other_environments_should_not_serve_the_docs(string url)
    {
        await using var factory = new ApiFactory(postgres);   // environment Testing

        var response = await factory.CreateClient().GetAsync(url);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
