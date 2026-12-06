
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

// Controllers and the existing OpenAPI setup.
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

// Existing CivicSense repositories.
builder.Services.AddDataAccessServices();

// Permission repository is registered separately
// in the original project.
builder.Services.AddScoped<
    IPermissionRepository, PermissionRepository>();

builder.Services.AddScoped<
    IPermissionService, PermissionService>();

// Reuse Facade business services.
builder.Services.AddScoped<
    IIssueService, IssueService>();

builder.Services.AddScoped<
    ICategoryService, CategoryService>();

builder.Services.AddScoped<
    IAIAnalysisService, AIAnalysisService>();

// =====================================
// INTERNAL API AUTHENTICATION
// =====================================

builder.Services
    .AddAuthentication(CivicServiceAuthHandler.Scheme)
    .AddScheme<AuthenticationSchemeOptions,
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
// LOCAL OLLAMA AI PROVIDER
// =====================================

// Ollama runs on this Windows computer.
// No external API key or paid API is needed.
builder.Services.AddHttpClient<
    IAiTriageProvider,
    OllamaTriageProvider>(client =>
    {
        client.BaseAddress =
            new Uri("http://127.0.0.1:11434/");

        // Local models can be slower on a CPU,
        // especially on the first request.
        client.Timeout =
            TimeSpan.FromMinutes(4);
    });

// =====================================
// RATE LIMITING
// =====================================

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode =
        StatusCodes.Status429TooManyRequests;

    options.AddPolicy("ai-triage", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.User.FindFirstValue(
                ClaimTypes.NameIdentifier) ?? "anonymous",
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
