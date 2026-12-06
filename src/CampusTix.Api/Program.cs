using System.Text.Json.Serialization;
using Azure.Identity;
using CampusTix.Api.Data;
using CampusTix.Api.Models;
using CampusTix.Api.Services;
using Microsoft.AspNetCore.Identity;
using CampusTix.Shared;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

// ---- Secrets: Azure Key Vault in the cloud (read with the App Service's managed identity),
//      user-secrets / environment variables locally. Secret "Jwt--Key" becomes config "Jwt:Key".
if (builder.Configuration["KeyVault:Uri"] is { Length: > 0 } vaultUri)
    builder.Configuration.AddAzureKeyVault(new Uri(vaultUri), new DefaultAzureCredential());

// ---- Monitoring: Application Insights, only when a connection string is configured.
if (!string.IsNullOrEmpty(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
    builder.Services.AddApplicationInsightsTelemetry();

// ---- Database
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"),
        sql => sql.EnableRetryOnFailure(maxRetryCount: 5)));

// ---- Domain services
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IClock, CampusClock>();
// Generic repository (one registration covers IRepository<Event>, IRepository<Hall>, ...)
builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
builder.Services.AddScoped<IBookingService, BookingService>();
builder.Services.AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.Section))
    .Validate(o => o.Key.Length >= 32, "Jwt:Key must be at least 32 characters (set it with user-secrets or Key Vault).")
    .ValidateOnStart();
builder.Services.AddSingleton<ITokenService, JwtTokenGenerator>();

// ---- ASP.NET Identity: users, hashed passwords, roles (Member / Admin), lockout.
//      AddIdentityCore = no cookies; this API only issues and validates JWTs.
builder.Services.AddIdentityCore<ApplicationUser>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.Password.RequiredLength = 8;
        o.Password.RequireNonAlphanumeric = false;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppDbContext>();

// ---- Authentication: validate the JWT issued by /api/auth/token
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((options, jwt) =>
    {
        options.MapInboundClaims = false; // keep "sub", "role", ... as-is
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwt.Value.Issuer,
            ValidAudience = jwt.Value.Audience,
            IssuerSigningKey = jwt.Value.SigningKey(),
            NameClaimType = TixClaims.Name,
            RoleClaimType = TixClaims.Role,
            ClockSkew = TimeSpan.FromSeconds(30),
        };
    });

// Secure by default: any endpoint without [AllowAnonymous] needs a valid token.
builder.Services.AddAuthorization(o =>
    o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<BookingExceptionHandler>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "CampusTix API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Paste the accessToken from POST /api/auth/token (email + password).",
    });
    c.AddSecurityRequirement(doc => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", doc)] = [],
    });
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.UseSwagger();
app.UseSwaggerUI(c => c.DocumentTitle = "CampusTix API");

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/", () => Results.Redirect("/swagger")).AllowAnonymous().ExcludeFromDescription();
app.MapGet("/health", async (AppDbContext db) =>
        await db.Database.CanConnectAsync() ? Results.Ok(new { status = "healthy" }) : Results.StatusCode(503))
    .AllowAnonymous();

if (app.Configuration.GetValue("Database:MigrateOnStartup", true))
    await InitializeDatabaseAsync(app);

app.Run();

// Apply migrations and seed roles, users and demo data. Retries because in Docker / Azure the database may
// still be starting up when the API boots.
static async Task InitializeDatabaseAsync(WebApplication app)
{
    for (var attempt = 1; ; attempt++)
    {
        try
        {
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            if (db.Database.IsSqlServer()) await db.Database.MigrateAsync();
            else await db.Database.EnsureCreatedAsync();
            await DbSeeder.SeedAsync(scope.ServiceProvider, app.Configuration, app.Logger);
            return;
        }
        catch (Exception ex) when (attempt < 10)
        {
            app.Logger.LogWarning(ex, "Database not ready (attempt {Attempt}); retrying in 5s", attempt);
            await Task.Delay(TimeSpan.FromSeconds(5));
        }
    }
}

public partial class Program;
