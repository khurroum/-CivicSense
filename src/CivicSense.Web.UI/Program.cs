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
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(
        new AutoValidateAntiforgeryTokenAttribute());
});

builder.Services.AddProblemDetails();

builder.Services.AddExceptionHandler<
    GlobalExceptionHandler>();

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

builder.Services.AddScoped<
    ICategoryService, CategoryService>();


// =====================================
// STAGE 16: PUBLIC COMMUNITY FEED
// =====================================

builder.Services.AddScoped<
    ICommunityFeedService,
    CommunityFeedService>();

// =====================================
// STAGE 17: COMMUNITY ENGAGEMENT
// =====================================

builder.Services.AddScoped<
    ICommunityEngagementService,
    CommunityEngagementService>();


builder.Services.AddScoped<
    IIssueService, IssueService>();

builder.Services.AddScoped<
    IIssueWorkflowService, IssueWorkflowService>();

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

// NEW: Submission moderation service.
builder.Services.AddScoped<
    IIssueModerationService, IssueModerationService>();

builder.Services.AddScoped<
    IAuthorizationHandler, PermissionAuthorizationHandler>();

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

    options.FallbackPolicy =
        new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .Build();
});

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
});


// =====================================
// STAGE 15: CIVICSENSE API CLIENT
// =====================================

string aiApiBaseUrl =
    builder.Configuration["AiApi:BaseUrl"]
    ?? "https://localhost:7064/";


builder.Services.AddHttpClient<AiTriageApiClient>(
    client =>
    {
        client.BaseAddress =
            new Uri(aiApiBaseUrl);

        // Slightly longer than the API's
        // four-minute local inference timeout.
        client.Timeout =
            TimeSpan.FromMinutes(5);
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


app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();


