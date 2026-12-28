
using CivicSense.DataAccess;
using CivicSense.DataAccess.Implementation;
using CivicSense.DataAccess.Interface;
using CivicSense.Entities;
using CivicSense.Facade.Implementation;
using CivicSense.Facade.Interface;
using CivicSense.Web.UI;
using CivicSense.Web.UI.Security;
using CivicSense.Web.UI.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// ==========================================
// MVC + SECURITY FILTERS
// ==========================================

builder.Services.AddScoped<PermissionMatrixFilter>();

builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(
        new AutoValidateAntiforgeryTokenAttribute());

    options.Filters.AddService<PermissionMatrixFilter>();
});

builder.Services.AddProblemDetails();

builder.Services.AddExceptionHandler<
    GlobalExceptionHandler>();

// ==========================================
// DATABASE
// ==========================================

var connectionString = builder.Configuration
    .GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException(
        "DefaultConnection is missing.");

builder.Services.AddDbContext<ApplicationDbContext>(
    options => options.UseSqlServer(connectionString));

builder.Services.AddDataAccessServices();

builder.Services.AddScoped<
    IIssueWorkflowQueryRepository,
    IssueWorkflowQueryRepository>();

builder.Services.AddScoped<
    IssueWorkflowQueryRepository>();

// ==========================================
// BUSINESS SERVICES
// ==========================================

builder.Services.AddScoped<
    ICategoryService, CategoryService>();

builder.Services.AddScoped<
    ICommunityFeedService, CommunityFeedService>();

builder.Services.AddScoped<
    ICommunityEngagementService,
    CommunityEngagementService>();

builder.Services.AddScoped<
    IIssueService, IssueService>();

builder.Services.AddScoped<
    IIssueWorkflowService, IssueWorkflowService>();

builder.Services.AddScoped<
    IIssueVerificationService, IssueVerificationService>();

builder.Services.AddScoped<
    IWorkQueueService, WorkQueueService>();

builder.Services.AddScoped<
    IWorkRecordService, WorkRecordService>();

builder.Services.AddScoped<
    IIssueCommentService, IssueCommentService>();

builder.Services.AddScoped<
    IIssueConfirmationService, IssueConfirmationService>();

builder.Services.AddScoped<
    IFeedbackService, FeedbackService>();

builder.Services.AddScoped<
    INotificationService, NotificationService>();

builder.Services.AddScoped<
    IAIAnalysisService, AIAnalysisService>();

builder.Services.AddScoped<
    IServiceProviderService, ServiceProviderService>();

builder.Services.AddScoped<
    IServiceRequestService, ServiceRequestService>();

builder.Services.AddScoped<
    IPaymentService, PaymentService>();

builder.Services.AddScoped<
    IAccountService, AccountService>();

builder.Services.AddScoped<
    IPermissionRepository, PermissionRepository>();

builder.Services.AddScoped<
    IPermissionService, PermissionService>();

builder.Services.AddScoped<
    IAccessAdminRepository, AccessAdminRepository>();

builder.Services.AddScoped<
    IAccessAdminService, AccessAdminService>();

builder.Services.AddScoped<
    IIssueModerationService, IssueModerationService>();

// ==========================================
// AUTHENTICATION
// ==========================================

builder.Services.AddScoped<
    IAuthorizationHandler,
    PermissionAuthorizationHandler>();

builder.Services.AddScoped<CustomCookieEvents>();

builder.Services
    .AddAuthentication(
        CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "CivicSense.Auth";

        options.Cookie.HttpOnly = true;

        options.Cookie.SecurePolicy =
            CookieSecurePolicy.Always;

        options.Cookie.SameSite =
            SameSiteMode.Lax;

        options.LoginPath = "/Account/Login";

        options.AccessDeniedPath =
            "/Account/AccessDenied";

        options.ExpireTimeSpan =
            TimeSpan.FromMinutes(30);

        options.SlidingExpiration = true;

        options.EventsType =
            typeof(CustomCookieEvents);
    });

// ==========================================
// AUTHORIZATION POLICIES
// ==========================================

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(
        PermissionCodes.ManageCategories,
        policy =>
        {
            policy.RequireAuthenticatedUser();

            policy.AddRequirements(
                new PermissionRequirement(
                    PermissionCodes.ManageCategories));
        });

    options.AddPolicy(
        PermissionCodes.ManageAccess,
        policy =>
        {
            policy.RequireAuthenticatedUser();
            policy.RequireRole("Admin");

            policy.AddRequirements(
                new PermissionRequirement(
                    PermissionCodes.ManageAccess));
        });

    options.AddPolicy(
        PermissionCodes.ModerateIssues,
        policy =>
        {
            policy.RequireAuthenticatedUser();
            policy.RequireRole("Admin");

            policy.AddRequirements(
                new PermissionRequirement(
                    PermissionCodes.ModerateIssues));
        });

    // Default: authenticated account required.
    options.FallbackPolicy =
        new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .Build();
});

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
});

// ==========================================
// AI API CLIENT
// ==========================================

string aiApiBaseUrl =
    builder.Configuration["AiApi:BaseUrl"]
    ?? "https://localhost:7064/";

builder.Services.AddHttpClient<AiTriageApiClient>(
    client =>
    {
        client.BaseAddress =
            new Uri(aiApiBaseUrl);

        client.Timeout =
            TimeSpan.FromMinutes(5);
    });

// ==========================================
// SSLCOMMERZ ONLINE PAYMENT
// ==========================================

var sslCommerz = builder.Configuration
    .GetSection("SslCommerz")
    .Get<CivicSense.Facade.DTOs.SslCommerzSettings>()
    ?? new CivicSense.Facade.DTOs.SslCommerzSettings();

builder.Services.AddSingleton(sslCommerz);

builder.Services.AddHttpClient<
    ISslCommerzClient, SslCommerzClient>(client =>
{
    client.BaseAddress = sslCommerz.Address;
    client.Timeout = TimeSpan.FromSeconds(30);
});

builder.Services.AddScoped<
    IOnlinePaymentService, OnlinePaymentService>();

// ==========================================
// BUILD
// ==========================================


// CIVICSENSE_BATCH_H_DI
builder.Services.AddScoped<
    CivicSense.Web.UI.Security.AdminWorkflowNotifier>();

builder.Services.AddScoped<
    CivicSense.Web.UI.Security.AdminWorkflowNotificationFilter>();

builder.Services.Configure<
    Microsoft.AspNetCore.Mvc.MvcOptions>(options =>
{
    options.Filters.AddService<
        CivicSense.Web.UI.Security.AdminWorkflowNotificationFilter>();
});

// CIVICSENSE GEMINI PHOTO RATE LIMITING

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;

    options.AddPolicy("civic-photo-suggestion", context =>
        System.Threading.RateLimiting.RateLimitPartition
            .GetFixedWindowLimiter(
                context.User.FindFirst(
                    System.Security.Claims.ClaimTypes.NameIdentifier
                )?.Value
                ?? context.Connection.RemoteIpAddress?.ToString()
                ?? "anonymous",

                _ => new System.Threading.RateLimiting
                    .FixedWindowRateLimiterOptions
                {
                    PermitLimit = 10,
                    Window = TimeSpan.FromMinutes(10),
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));
});

var app = builder.Build();

app.UseExceptionHandler();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

// ==========================================
// PERMISSION CATALOGUE SEED
// ==========================================

// Tables must already exist through your
// existing EF Core migrations.
//
// Seed missing permissions without replacing
// user overrides or permission groups.

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider
        .GetRequiredService<ApplicationDbContext>();

    await CivicPermissionCatalog.SeedAsync(db);
}

// ==========================================
// ROUTING
// ==========================================

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
