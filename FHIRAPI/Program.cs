// =====================================================================================================
// FHIR API  (http://localhost:5100)
//
// Turns the EHR's plain REST/JSON APIs into a FHIR R4 server (US Core 3.1.1 / Da Vinci CRD profiles).
// Only DTR forms (QuestionnaireResponse) are stored by this API - in the EHR's Oracle database, through the EHR data API
// (table PA_QUESTIONNAIRE_RESPONSE). Every other read goes live to the EHR. This API has no database connection of its own.
//
//   /fhir/r4/Patient/{id}, /fhir/r4/Patient?... (one route per resource type) read / search EHR data as FHIR
//   /fhir/r4/QuestionnaireResponse[/{id}]      save / read DTR forms
//   /fhir/r4/.well-known/smart-configuration   SMART App Launch discovery (points SMART DTR apps to the IdP)
//
// Authentication (switch: Authentication:Enabled; false = no token check, until the client registers the apps in Entra ID).
// When enabled: Azure Entra ID (Azure AD). Every FHIR endpoint needs "Authorization: Bearer <access token>" issued by
// the client's Entra ID tenant for this API (appsettings section "AzureAd"). The token is checked by Microsoft.Identity.Web
// (signature, issuer, audience, lifetime). Callers get the token themselves, e.g. the Payer Gateway with the client
// credentials flow (MSAL ConfidentialClientApplication). Public without a token: .well-known/smart-configuration
// (the SMART specification requires it), Swagger UI and "/".
// This API does not log anyone in and has no token endpoint of its own: Entra ID issues the tokens.
//
// FHIR R4 only (4.0.1): the version the Da Vinci guides, CMS-0057-F and the Payer Gateway use.
//
// Who calls it: payers (during CRD), payers' SMART DTR apps, and the Payer Gateway.
// This file only wires things together; each class has its own file and comments.
// =====================================================================================================

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.Identity.Web;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using FHIRAPI.Configuration;
using FHIRAPI.Helpers;
using FHIRAPI.Constants;
using FHIRAPI.Mapping;
using FHIRAPI.Middleware;
using FHIRAPI.Repositories.Database;
using FHIRAPI.Repositories.InMemory;
using FHIRAPI.Repositories.Interfaces;
using FHIRAPI.Services;

var builder = WebApplication.CreateBuilder(args);
var configuration = builder.Configuration;

// ---------------------------------------------------------------- 1. settings (appsettings.json sections)
builder.Services.Configure<EhrSettings>(configuration.GetSection(EhrSettings.SectionName));
builder.Services.Configure<FhirServerSettings>(configuration.GetSection(FhirServerSettings.SectionName));
// SMART discovery values served at /fhir/r4/.well-known/smart-configuration (client's IdP: Azure Entra ID)
builder.Services.Configure<SmartConfigurationSettings>(configuration.GetSection(SmartConfigurationSettings.SectionName));
var storageSettings = configuration.GetSection(StorageSettings.SectionName).Get<StorageSettings>() ?? new StorageSettings();
// security on / off (read once at startup)
var authenticationSettings = configuration.GetSection(AuthenticationSettings.SectionName).Get<AuthenticationSettings>() ?? new AuthenticationSettings();

// ---------------------------------------------------------------- 1b. authentication: Azure Entra ID bearer tokens
// Validates the "Authorization: Bearer ..." token of each call against the "AzureAd" section (Instance, TenantId,
// ClientId, Audience). AllowWebApiToBeAuthorizedByACL = true: tokens of applications (client credentials flow) are
// accepted without an app role; Entra ID only issues them to applications allowed for this API.
// Only when Authentication:Enabled is true; then every controller needs a valid token (MapControllers below),
// except .well-known/smart-configuration ([AllowAnonymous]).
if (authenticationSettings.Enabled)
{
    builder.Services
        .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddMicrosoftIdentityWebApi(configuration.GetSection("AzureAd"));
}
// No scope or role rules yet: a valid token is enough. TODO: per-endpoint scope rules (e.g. patient/Patient.rs) go here.
builder.Services.AddAuthorization();

// ---------------------------------------------------------------- 2. EHR REST client
builder.Services.AddTransient<CorrelationIdHandler>();
builder.Services.AddHttpClient<IEhrClient, EhrClient>((services, http) =>
    {
        var ehr = services.GetRequiredService<IOptions<EhrSettings>>().Value;
        http.BaseAddress = new Uri(ehr.BaseUrl.TrimEnd('/') + "/");
        http.Timeout = TimeSpan.FromSeconds(ehr.TimeoutSeconds);
    })
    .AddHttpMessageHandler<CorrelationIdHandler>();

// ---------------------------------------------------------------- 3. EHR -> FHIR mapping (stateless, one instance)
builder.Services.AddSingleton<CodeSystemMapper>();
builder.Services.AddSingleton<AdministrativeMapper>();
builder.Services.AddSingleton<OrderMapper>();
builder.Services.AddSingleton<ClinicalMapper>();

// ---------------------------------------------------------------- 4. FHIR services (one instance per request)
builder.Services.AddScoped<FhirReadService>();
builder.Services.AddScoped<FhirSearchService>();
builder.Services.AddScoped<QuestionnaireResponseService>();

// ---------------------------------------------------------------- 5. QuestionnaireResponse storage: EHR database (data API) or memory
// Folders: Repositories\Interfaces (what the services use), Repositories\Database (EHR data API),
// Repositories\InMemory (local testing; data is lost when the API stops).
if (storageSettings.UseEhrApi)
    builder.Services.AddSingleton<IQuestionnaireResponseRepository, EhrApiQuestionnaireResponseRepository>();
else
    builder.Services.AddSingleton<IQuestionnaireResponseRepository, InMemoryQuestionnaireResponseRepository>();

// ---------------------------------------------------------------- 6. MVC, errors, CORS, Swagger
builder.Services.AddControllers(options =>
{
    // Accept "Content-Type: application/fhir+json" bodies (QuestionnaireResponse POST/PUT)
    var jsonInput = options.InputFormatters.OfType<SystemTextJsonInputFormatter>().First();
    jsonInput.SupportedMediaTypes.Add(FhirMediaTypes.FhirJson);
});
builder.Services.AddExceptionHandler<FhirExceptionHandler>();   // errors -> OperationOutcome
builder.Services.AddProblemDetails();
// The DTR app runs in a browser on another origin, so CORS must allow it. Restrict origins in production.
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "FHIR API",
        Version = "v1",
        Description = "FHIR R4 view of the EHR. Sections show who calls each endpoint: payers during CRD, payer DTR apps, and the Payer Gateway. "
            + (authenticationSettings.Enabled
                ? "Authentication: Azure Entra ID bearer token (click Authorize and paste an access token for this API, without the word Bearer). "
                  + ".well-known/smart-configuration needs no token."
                : "Authentication is switched off (Authentication:Enabled = false): no token is needed.")
    });
    // "Authorize" button in Swagger UI (only when security is on): sends the pasted token as "Authorization: Bearer <token>"
    if (authenticationSettings.Enabled)
    {
        SwaggerBearerSetup.AddBearerToken(options);
    }
    var xmlFile = Path.Combine(AppContext.BaseDirectory, "FHIRAPI.xml");
    if (File.Exists(xmlFile)) options.IncludeXmlComments(xmlFile);
    // a property that can never be null (C# "string", not "string?") is not shown as "nullable"
    options.SupportNonNullableReferenceTypes();
});

var app = builder.Build();

// ---------------------------------------------------------------- request pipeline (order matters)
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();
app.UseSwagger();
app.UseSwaggerUI(SwaggerUiSetup.Configure);
app.UseCors();
if (authenticationSettings.Enabled)
{
    app.UseAuthentication();   // reads and checks the bearer token
    app.UseAuthorization();    // 401 when the token is missing or not valid
    // every controller needs a token, except the ones marked [AllowAnonymous] (.well-known/smart-configuration)
    app.MapControllers().RequireAuthorization();
    app.Logger.LogInformation("Authentication is ON: Azure Entra ID bearer token required.");
}
else
{
    app.MapControllers();
    app.Logger.LogWarning("Authentication is OFF (Authentication:Enabled = false): no token is checked. Turn it on once the Entra ID apps are registered.");
}
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();

app.Run();
