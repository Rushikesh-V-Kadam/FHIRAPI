using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace FHIRAPI.Helpers;

/// <summary>
/// Adds the "Authorize" button to Swagger UI. The tester pastes an Azure Entra ID access token for this API (only the
/// token, without the word "Bearer"); Swagger UI then sends "Authorization: Bearer &lt;token&gt;" with every call.
/// Swagger UI itself is public; only the API calls need the token.
/// </summary>
public static class SwaggerBearerSetup
{
    /// <summary>Name of the security scheme in the Swagger document.</summary>
    public const string SchemeName = "Bearer";

    /// <summary>Called by AddSwaggerGen in Program.cs.</summary>
    public static void AddBearerToken(SwaggerGenOptions options)
    {
        OpenApiSecurityScheme scheme = new OpenApiSecurityScheme();
        scheme.Type = SecuritySchemeType.Http;
        scheme.Scheme = "bearer";
        scheme.BearerFormat = "JWT";
        scheme.In = ParameterLocation.Header;
        scheme.Description = "Azure Entra ID access token for the FHIR API. Paste only the token (without \"Bearer \").";
        options.AddSecurityDefinition(SchemeName, scheme);
        options.AddSecurityRequirement(CreateRequirement);
    }

    /// <summary>Every operation lists the bearer token (endpoints with [AllowAnonymous] simply ignore it).</summary>
    private static OpenApiSecurityRequirement CreateRequirement(OpenApiDocument document)
    {
        OpenApiSecurityRequirement requirement = new OpenApiSecurityRequirement();
        requirement.Add(new OpenApiSecuritySchemeReference(SchemeName, document), new List<string>());
        return requirement;
    }
}
