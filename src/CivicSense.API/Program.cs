
using System.Security.Claims;
using System.Threading.RateLimiting;
using CivicSense.API.Security;
using CivicSense.API.Services;
using CivicSense.DataAccess;
using CivicSense.DataAccess.Implementation;
using CivicSense.DataAccess.Interface;
using CivicSense.Entities;
using CivicSense.Facade.Implementation;
using CivicSense.Facade.Interface;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// =====================================
// CONTROLLERS AND OPENAPI
// =====================================

builder.Services.AddControllers();
builder.Services.AddOpenApi();

// =====================================
// DATABASE
// =====================================

string connectionString =
    builder.Configuration.GetConnectionString(
        "DefaultConnection")
    ?? throw new InvalidOperationException(
        "The API database connection is missing.");

builder.Services.AddDbContext<ApplicationDbContext>(
    options => options.UseSqlServer(
        connectionString));

// =====================================
// EXISTING CIVICSENSE SERVICES
// =====================================

builder.Services.AddDataAccessServices();

builder.Services.AddScoped<
    IPermissionRepository,
    PermissionRepository>();

builder.Services.AddScoped<
    IPermissionService,
    PermissionService>();

builder.Services.AddScoped<
    IIssueService,
    IssueService>();

builder.Services.AddScoped<
    ICategoryService,
    CategoryService>();

builder.Services.AddScoped<
    IAIAnalysisService,
    AIAnalysisService>();

// =====================================
// INTERNAL API AUTHENTICATION
// =====================================

builder.Services
    .AddAuthentication(
        CivicServiceAuthHandler.Scheme)
    .AddScheme<
        AuthenticationSchemeOptions,
        CivicServiceAuthHandler>(
        CivicServiceAuthHandler.Scheme,
        _ => { });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AiModeration", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.RequireRole("Admin");

        policy.RequireClaim(
            "permission",
            PermissionCodes.ModerateIssues);
    });
});

// =====================================
// GEMINI AI TRIAGE PROVIDER
// =====================================

// Uses Gemini:Triage:ApiKey from API user secrets.
// The Web UI photo analysis uses its OWN settings.
//
// Ollama is no longer needed for Admin triage.
// The existing IAiTriageProvider contract is kept.

builder.Services.AddHttpClient<
    IAiTriageProvider,
    GeminiTriageProvider>(client =>
    {
        client.BaseAddress = new Uri(
            "https://generativelanguage.googleapis.com/");

        client.Timeout = TimeSpan.FromSeconds(60);

        client.DefaultRequestHeaders.Accept.ParseAdd(
            "application/json");
    });

// =====================================
// EXISTING API RATE LIMITING
// =====================================

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode =
        StatusCodes.Status429TooManyRequests;

    options.AddPolicy(
        "ai-triage",
        context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirstValue(
                    ClaimTypes.NameIdentifier)
                    ?? "anonymous",

                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 5,
                    Window = TimeSpan.FromMinutes(10),
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));
});

// =====================================
// HTTP PIPELINE
// =====================================

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else
{
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseRouting();

app.UseAuthentication();

app.UseRateLimiter();

app.UseAuthorization();

app.MapControllers();

app.Run();
