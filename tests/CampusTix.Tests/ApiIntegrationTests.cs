using System.Net;
using System.Net.Http.Json;
using CampusTix.Api.Data;
using CampusTix.Shared;
using CampusTix.Shared.Dtos;
using CampusTix.Tests.Infrastructure;
using CampusTix.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace CampusTix.Tests;

/// <summary>End-to-end through the real API pipeline: Identity sign-in, JWT validation, roles, seed data, 409s.</summary>
public class ApiIntegrationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Health_IsAnonymous()
    {
        var response = await factory.CreateClient().GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // ------------------------------------------------------------------ authentication

    [Fact]
    public async Task SignIn_WithCorrectPassword_ReturnsJwtWithRoles()
    {
        var (_, token) = await factory.SignInAsync(SeedUsers.Admins[0].Email);

        Assert.False(string.IsNullOrEmpty(token.AccessToken));
        Assert.Equal(SeedUsers.Admins[0].Id, token.UserId);
        Assert.Contains(Roles.Admin, token.Roles);
    }

    [Fact]
    public async Task SignIn_WithWrongPassword_Returns401()
    {
        var response = await ApiFactory.LoginAsync(factory.CreateClient(), SeedUsers.Members[0].Email, "not-the-password");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Register_CreatesAMemberAccount()
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest
        {
            DisplayName = "New Student", Email = $"new-{Guid.NewGuid():N}@test.local", Password = "Str0ngEnough",
        });

        response.EnsureSuccessStatusCode();
        var token = await response.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.Equal([Roles.Member], token!.Roles);
    }

    // ------------------------------------------------------------------ authorization

    [Fact]
    public async Task ProtectedEndpoint_WithoutToken_Returns401()
    {
        var response = await factory.CreateClient().GetAsync("/api/bookings/mine");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ProtectedEndpoint_WithTamperedToken_Returns401()
    {
        var (client, token) = await factory.SignInAsync(SeedUsers.Members[0].Email);
        // Flip the last character of the signature.
        var tampered = token.AccessToken[..^1] + (token.AccessToken[^1] == 'A' ? 'B' : 'A');
        client.DefaultRequestHeaders.Authorization = new("Bearer", tampered);

        var response = await client.GetAsync("/api/bookings/mine");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AdminEndpoint_WithMemberToken_Returns403()
    {
        var member = await factory.MemberAsync();
        var response = await member.GetAsync("/api/admin/bookings/pending");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // ------------------------------------------------------------------ seed data

    [Fact]
    public async Task SeedData_HasAtLeast20Resources()
    {
        var member = await factory.MemberAsync();
        var resources = await member.GetFromJsonAsync<List<ResourceSummaryDto>>("/api/resources", CampusTixApiClient.Json);
        Assert.True(resources!.Count >= 20, $"Expected at least 20 resources, got {resources.Count}.");
    }

    [Fact]
    public async Task AdminPendingList_ContainsOnlyPendingRentals()
    {
        var admin = await factory.AdminAsync();

        var pending = await admin.GetFromJsonAsync<List<BookingDto>>("/api/admin/bookings/pending", CampusTixApiClient.Json);

        Assert.NotEmpty(pending!);
        Assert.All(pending!, b =>
        {
            Assert.Equal(BookingStatus.Pending, b.Status);
            Assert.Equal(BookingType.HallRental, b.Type);
        });
    }

    // ------------------------------------------------------------------ booking rules through HTTP

    [Fact]
    public async Task BookingMoreTicketsThanLeft_Returns409WithReason()
    {
        var member = await factory.MemberAsync();
        var resources = await member.GetFromJsonAsync<List<ResourceSummaryDto>>("/api/resources?kind=Event", CampusTixApiClient.Json);
        var jazz = resources!.Single(r => r.Name == "Jazz Night"); // seeded 38 of 40

        var response = await member.PostAsJsonAsync("/api/bookings/tickets",
            new TicketBookingRequest { EventId = jazz.Id, Quantity = jazz.SeatsLeft!.Value + 1 });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Contains("left", problem!.Detail);
    }

    [Fact]
    public async Task MyBookings_OnlyReturnsTheCallersBookings()
    {
        var (sam, token) = await factory.SignInAsync(SeedUsers.Members[0].Email);

        var mine = await sam.GetFromJsonAsync<List<BookingDto>>("/api/bookings/mine", CampusTixApiClient.Json);

        Assert.NotEmpty(mine!);
        Assert.All(mine!, b => Assert.Equal(token.UserId, b.UserId));
    }

    [Fact]
    public async Task InvalidRequestBody_Returns400()
    {
        var member = await factory.MemberAsync();
        var response = await member.PostAsJsonAsync("/api/bookings/tickets", new TicketBookingRequest { EventId = 1, Quantity = 50 });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
