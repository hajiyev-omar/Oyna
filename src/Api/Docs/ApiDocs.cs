using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Api.Docs;

/// <summary>
/// Development only: the built-in OpenAPI document at <see cref="DocumentUrl"/> and Swagger UI at <c>/swagger</c>.
/// Nothing is registered or mapped in any other environment. The auth contract for clients stays docs/api/auth.yaml.
/// </summary>
internal static class ApiDocs
{
    public const string DocumentUrl = "/openapi/v1.json";
    private const string Bearer = "Bearer";

    public static IServiceCollection AddApiDocs(this IServiceCollection services) =>
        services.AddOpenApi(options =>
        {
            // Feature files nest their DTOs (VerifyCode.Request, HoldSlot.Request): by bare type name they would all
            // become one schema "Request". Prefix nested types with their feature: "VerifyCodeRequest".
            // Generic pages take the feature of their item: "PagedListOfListUsersItem".
            options.CreateSchemaReferenceId = type =>
            {
                if (OpenApiOptions.CreateDefaultSchemaReferenceId(type) is not { } id)
                {
                    return null;
                }

                if (type.Type.DeclaringType is { } feature)
                {
                    return feature.Name + id;
                }

                return type.Type is { IsGenericType: true } generic
                       && generic.GetGenericArguments() is [{ DeclaringType: { } itemFeature } item]
                    ? id.Replace(item.Name, itemFeature.Name + item.Name, StringComparison.Ordinal)
                    : id;
            };

            // The generator maps [RegularExpression] to "pattern" but ignores [AllowedValues]; show those as an enum,
            // so Swagger offers "web" / "mobile" instead of "string". Validation stays in the feature's Validator.
            options.AddSchemaTransformer((schema, context, _) =>
            {
                var allowed = context.JsonPropertyInfo?.AttributeProvider?
                    .GetCustomAttributes(typeof(AllowedValuesAttribute), inherit: true)
                    .OfType<AllowedValuesAttribute>()
                    .FirstOrDefault();
                if (allowed is not null)
                {
                    schema.Enum = allowed.Values.Select(v => (JsonNode)JsonValue.Create(v?.ToString() ?? string.Empty)).ToList();
                }

                return Task.CompletedTask;
            });

            // The scheme behind Swagger UI's "Authorize" button: paste the accessToken from /api/v1/auth/otp/verify.
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                document.Components.SecuritySchemes[Bearer] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    Description = "Access token from POST /api/v1/auth/otp/verify (15 min). The SMS code is in the Api log.",
                };
                return Task.CompletedTask;
            });

            // An optional body (refresh and logout: web sends none) comes out as "oneOf: null | object", and Swagger UI
            // builds its example from the first branch, i.e. null. Show the object; "required: false" keeps it optional.
            options.AddOperationTransformer((operation, _, _) =>
            {
                foreach (var media in operation.RequestBody?.Content?.Values ?? [])
                {
                    if (media.Schema?.OneOf is { Count: 2 } branches
                        && branches.SingleOrDefault(b => b is OpenApiSchemaReference) is { } reference
                        && branches.Any(b => b.Type == JsonSchemaType.Null))
                    {
                        media.Schema = reference;
                    }
                }

                return Task.CompletedTask;
            });

            // Lock only the endpoints that need a token, so the auth endpoints stay callable without one.
            options.AddOperationTransformer((operation, context, _) =>
            {
                var metadata = context.Description.ActionDescriptor.EndpointMetadata;
                if (metadata.OfType<IAuthorizeData>().Any() && !metadata.OfType<IAllowAnonymous>().Any())
                {
                    operation.Security ??= [];
                    operation.Security.Add(new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference(Bearer, context.Document)] = [],
                    });
                }

                return Task.CompletedTask;
            });
        });

    public static WebApplication UseApiDocs(this WebApplication app)
    {
        app.MapOpenApi();
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint(DocumentUrl, "Oyna API v1");
            options.RoutePrefix = "swagger";
            options.DocumentTitle = "Oyna API (Development)";
        });
        return app;
    }
}
