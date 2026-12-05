using Azure.Identity;
using CampusTix.Shared;
using CampusTix.Web.Data;
using CampusTix.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// ---- Secrets: Key Vault in Azure, user-secrets locally (same pattern as the API).
if (builder.Configuration["KeyVault:Uri"] is { Length: > 0 } vaultUri)
    builder.Configuration.AddAzureKeyVault(new Uri(vaultUri), new DefaultAzureCredential());

if (!string.IsNullOrEmpty(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
    builder.Services.AddApplicationInsightsTelemetry();

// ---- ASP.NET Identity (the MVC app's only direct database access)
builder.Services.AddDbContext<IdentityContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("IdentityConnection"),
        sql =>
        {
            sql.EnableRetryOnFailure(5);
            // Shares the database with the API, so keep a separate migrations history table.
            sql.MigrationsHistoryTable("__EFMigrationsHistory_Identity");
        }));

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.Password.RequiredLength = 8;
        o.Password.RequireNonAlphanumeric = false;
        o.Lockout.MaxFailedAccessAttempts = 5;
    })
    .AddEntityFrameworkStores<IdentityContext>()
    .AddDefaultTokenProviders()
    .AddClaimsPrincipalFactory<AppClaimsFactory>();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/Account/Login";
    o.AccessDeniedPath = "/Account/AccessDenied";
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.SlidingExpiration = true;
});

// ---- Session holds the API's JWT for the signed-in user.
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(o =>
{
    o.IdleTimeout = TimeSpan.FromHours(8);
    o.Cookie.HttpOnly = true;
    o.Cookie.IsEssential = true;
});

// ---- API client: Identity login -> JWT from the API -> Bearer header on every call.
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<CampusTime>();
builder.Services.Configure<ApiOptions>(builder.Configuration.GetSection(ApiOptions.Section));
builder.Services.AddScoped<ApiTokenProvider>();
builder.Services.AddTransient<ApiTokenHandler>();

void ConfigureApiBase(IServiceProvider sp, HttpClient c)
{
    var baseUrl = sp.GetRequiredService<IOptions<ApiOptions>>().Value.BaseUrl;
    c.BaseAddress = new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/");
    c.Timeout = TimeSpan.FromSeconds(30);
}
builder.Services.AddHttpClient(ApiTokenProvider.AuthClientName, ConfigureApiBase);
builder.Services.AddHttpClient<ICampusTixApiClient, CampusTixApiClient>(ConfigureApiBase)
    .AddHttpMessageHandler<ApiTokenHandler>();

builder.Services.AddControllersWithViews(o => o.Filters.Add<ApiExceptionFilter>());

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/Home/Status/{0}");

if (app.Configuration.GetValue("HttpsRedirection", false))
    app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute("areas", "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}");
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));

if (app.Configuration.GetValue("Database:MigrateOnStartup", true))
{
    for (var attempt = 1; ; attempt++)
    {
        try
        {
            using var scope = app.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IdentityContext>().Database.MigrateAsync();
            await IdentitySeeder.SeedAsync(scope.ServiceProvider, app.Configuration, app.Logger);
            break;
        }
        catch (Exception ex) when (attempt < 10)
        {
            app.Logger.LogWarning(ex, "Identity database not ready (attempt {Attempt}); retrying in 5s", attempt);
            await Task.Delay(TimeSpan.FromSeconds(5));
        }
    }
}

app.Run();

public partial class Program;
