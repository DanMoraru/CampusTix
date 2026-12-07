using System.Net.Http.Json;
using CampusTix.Api.Controllers;
using CampusTix.Api.Data;
using CampusTix.Shared.Dtos;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CampusTix.Tests.Infrastructure;

/// <summary>
/// Boots the real API in memory (same Program.cs, Identity, JWT validation, controllers, seeder)
/// but swaps SQL Server for an in-memory SQLite database.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<AuthController>
{
    public const string JwtKey = "test-signing-key-that-is-at-least-32-characters-long";
    public const string SeedPassword = "Test-Seed-Passw0rd";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public ApiFactory() => _connection.Open();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Jwt:Key", JwtKey);
        builder.UseSetting("Seed:DefaultPassword", SeedPassword);
        builder.UseSetting("ConnectionStrings:DefaultConnection", "unused");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll(typeof(IDbContextOptionsConfiguration<AppDbContext>));
            services.AddDbContext<AppDbContext>(o => o.UseSqlite(_connection));
        });
    }

    public static async Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password) =>
        await client.PostAsJsonAsync("/api/auth/token", new LoginRequest { Email = email, Password = password });

    /// <summary>A client signed in as one of the seeded accounts.</summary>
    public async Task<(HttpClient client, TokenResponse token)> SignInAsync(string email)
    {
        var client = CreateClient();
        var response = await LoginAsync(client, email, SeedPassword);
        response.EnsureSuccessStatusCode();
        var token = (await response.Content.ReadFromJsonAsync<TokenResponse>())!;
        client.DefaultRequestHeaders.Authorization = new("Bearer", token.AccessToken);
        return (client, token);
    }

    public async Task<HttpClient> AdminAsync() => (await SignInAsync(SeedUsers.Admins[0].Email)).client;
    public async Task<HttpClient> MemberAsync(int index = 0) => (await SignInAsync(SeedUsers.Members[index].Email)).client;

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _connection.Dispose();
    }
}
