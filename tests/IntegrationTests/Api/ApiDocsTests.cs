using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using IntegrationTests.Bookings;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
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

    /// <summary>
    /// Feature files nest DTOs with the same names (VerifyCode.Request, HoldSlot.Request). By bare name they collapse
    /// into one schema and Swagger shows the wrong body: check every body and success response by its fields.
    /// </summary>
    [Theory]
    [InlineData("/api/v1/auth/otp", "requestBody", "phone")]
    [InlineData("/api/v1/auth/otp/verify", "requestBody", "phone,code,client")]
    [InlineData("/api/v1/auth/refresh", "requestBody", "refreshToken")]
    [InlineData("/api/v1/bookings/holds", "requestBody", "requestId,fieldId,startsAt,endsAt")]
    [InlineData("/api/v1/admin/users/{id}/block", "requestBody", "reason,days,matches")]
    [InlineData("/api/v1/admin/users/{id}/phone", "requestBody", "phone,reason")]
    [InlineData("/api/v1/admin/company-applications/{id}/reject", "requestBody", "reason,message")]
    [InlineData("/api/v1/company-applications/mine/submit", "200", "form,documents,decision,companyId")]
    [InlineData("/api/v1/field-applications/mine/submit", "200", "form,documents,photos,decision,complexId")]
    [InlineData("/api/v1/admin/users/{id}/roles/{role}/grant", "requestBody", "reason")]
    [InlineData("/api/v1/players/me", "requestBody", "name,position,district,experience")]
    [InlineData("/api/v1/friends/{id}/request", "200", "friendship")]
    [InlineData("/api/v1/teams", "requestBody", "requestId,name,district,format,joinPolicy")]
    [InlineData("/api/v1/teams", "201", "id,name,rating,place,record,memberCount,maxMembers,members,me")]
    [InlineData("/api/v1/teams/{id}/join", "200", "membership")]
    [InlineData("/api/v1/matches/{id}/join", "requestBody", "requestId")]
    [InlineData("/api/v1/matches/{id}/join", "200", "membership")]
    [InlineData("/api/v1/matches/{id}/invitations", "requestBody", "playerIds,teamId")]
    [InlineData("/api/v1/match-invites/{code}/join", "200", "matchId")]
    [InlineData("/api/v1/matches/{id}/leave", "200", "isLate")]
    [InlineData("/api/v1/matches/{id}/split/suggestion", "200", "sideA,sideB,difference")]
    [InlineData("/api/v1/auth/otp", "202", "expiresInSeconds,resendInSeconds")]
    [InlineData("/api/v1/auth/otp/verify", "200", "accessToken,accessTokenExpiresAt,refreshToken,refreshTokenExpiresAt,serverTime,user,isNewUser")]
    [InlineData("/api/v1/auth/refresh", "200", "accessToken,accessTokenExpiresAt,refreshToken,refreshTokenExpiresAt,serverTime,user,isNewUser")]
    [InlineData("/api/v1/bookings/holds", "201", "bookingId,status,fieldId,startsAt,endsAt,priceMinor,holdExpiresAt")]
    public async Task Each_body_and_response_should_have_its_own_fields(string path, string part, string fields)
    {
        await using var factory = new DevelopmentFactory(postgres);
        using var document = JsonDocument.Parse(await factory.CreateClient().GetStringAsync("/openapi/v1.json"));
        var root = document.RootElement;
        var operation = root.GetProperty("paths").GetProperty(path).GetProperty("post");

        var content = part == "requestBody"
            ? operation.GetProperty("requestBody").GetProperty("content")
            : operation.GetProperty("responses").GetProperty(part).GetProperty("content");
        var schema = Resolve(root, content.GetProperty("application/json").GetProperty("schema"));

        var actual = schema.GetProperty("properties").EnumerateObject().Select(p => p.Name).ToList();
        foreach (var field in fields.Split(','))
        {
            actual.ShouldContain(field, $"{path} {part}");
        }

        if (part == "requestBody")
        {
            actual.Count.ShouldBe(fields.Split(',').Length, $"{path} {part}: {string.Join(", ", actual)}");
        }
    }

    /// <summary>Older ones, still wrong in the document. Rename a type and take its line away; add none.</summary>
    private static readonly string[] KnownClashes = ["MembershipResponse", "MyPart", "ResultView", "DecisionDto", "RejectApplicationRequest"];

    /// <summary>Two types with one name become one schema, and the document shows the fields of one of them for both.</summary>
    [Fact]
    public async Task No_two_types_should_share_a_schema()
    {
        var names = new ConcurrentDictionary<string, ConcurrentDictionary<Type, bool>>();
        await using var development = new DevelopmentFactory(postgres);
        await using var factory = development.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.PostConfigure<OpenApiOptions>("v1", options =>
            {
                var create = options.CreateSchemaReferenceId;
                options.CreateSchemaReferenceId = type =>
                {
                    var id = create(type);
                    if (id is not null)
                    {
                        names.GetOrAdd(id, _ => new())[Nullable.GetUnderlyingType(type.Type) ?? type.Type] = true;
                    }

                    return id;
                };
            })));

        (await factory.CreateClient().GetAsync("/openapi/v1.json")).StatusCode.ShouldBe(HttpStatusCode.OK);

        names.Count.ShouldBeGreaterThan(200);
        names.Where(n => n.Value.Count > 1 && !KnownClashes.Contains(n.Key))
            .Select(n => $"{n.Key}: {string.Join(", ", n.Value.Keys)}").ShouldBeEmpty();
    }

    /// <summary>Two features return PagedList of their own Item: the generic schemas must not collapse into one.</summary>
    [Theory]
    [InlineData("/api/v1/admin/users", "id,number,phone,roles,status,blockedUntil,createdAt,player,matches,noShows")]
    [InlineData("/api/v1/admin/users/{id}/actions", "id,action,reason,admin,at,role,blockedUntil")]
    [InlineData("/api/v1/fields", "distanceMeters,hours,id,name,complex,format,surface,indoor,lengthMeters,widthMeters,priceFromMinor,priceToMinor,photoIds")]
    public async Task Each_page_should_have_the_items_of_its_own_feature(string path, string fields)
    {
        await using var factory = new DevelopmentFactory(postgres);
        using var document = JsonDocument.Parse(await factory.CreateClient().GetStringAsync("/openapi/v1.json"));
        var root = document.RootElement;

        var page = Resolve(root, root.GetProperty("paths").GetProperty(path).GetProperty("get").GetProperty("responses")
            .GetProperty("200").GetProperty("content").GetProperty("application/json").GetProperty("schema"));
        var item = Resolve(root, page.GetProperty("properties").GetProperty("items").GetProperty("items"));

        item.GetProperty("properties").EnumerateObject().Select(p => p.Name).ShouldBe(fields.Split(','));
    }

    [Fact]
    public async Task Auth_fields_should_carry_their_allowed_values_and_formats()
    {
        await using var factory = new DevelopmentFactory(postgres);
        using var document = JsonDocument.Parse(await factory.CreateClient().GetStringAsync("/openapi/v1.json"));
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");

        var verify = schemas.GetProperty("VerifyCodeRequest").GetProperty("properties");
        verify.GetProperty("client").GetProperty("enum").EnumerateArray().Select(v => v.GetString()).ShouldBe(["mobile", "web"]);
        verify.GetProperty("code").GetProperty("pattern").GetString().ShouldBe("^[0-9]{6}$");
        verify.GetProperty("phone").GetProperty("pattern").GetString().ShouldBe(@"^\+994[0-9]{9}$");
        schemas.GetProperty("RequestCodeRequest").GetProperty("properties").GetProperty("phone")
            .GetProperty("pattern").GetString().ShouldBe(@"^\+994[0-9]{9}$");
    }

    [Theory]
    [InlineData("/api/v1/auth/refresh")]
    [InlineData("/api/v1/auth/logout")]
    public async Task An_optional_token_body_should_be_shown_as_the_object_not_as_null(string path)
    {
        await using var factory = new DevelopmentFactory(postgres);
        using var document = JsonDocument.Parse(await factory.CreateClient().GetStringAsync("/openapi/v1.json"));
        var body = document.RootElement.GetProperty("paths").GetProperty(path).GetProperty("post").GetProperty("requestBody");

        // Swagger UI builds its example from the first oneOf branch: "null | object" showed null.
        var schema = body.GetProperty("content").GetProperty("application/json").GetProperty("schema");
        schema.TryGetProperty("oneOf", out _).ShouldBeFalse();
        schema.GetProperty("$ref").GetString().ShouldEndWith("TokenRequest");
        (body.TryGetProperty("required", out var required) && required.GetBoolean()).ShouldBeFalse();
    }

    /// <summary>Follows $ref, and the non-null branch of an optional body (oneOf null | ref).</summary>
    private static JsonElement Resolve(JsonElement root, JsonElement schema)
    {
        if (schema.TryGetProperty("oneOf", out var options))
        {
            schema = options.EnumerateArray().First(o => o.TryGetProperty("$ref", out _));
        }

        if (!schema.TryGetProperty("$ref", out var reference))
        {
            return schema;
        }

        var name = reference.GetString()!.Split('/').Last();
        return root.GetProperty("components").GetProperty("schemas").GetProperty(name);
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
