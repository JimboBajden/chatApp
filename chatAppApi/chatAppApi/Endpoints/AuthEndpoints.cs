using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using chatAppApi.Data;
using chatAppApi.Models;

namespace chatAppApi.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        app.MapPost("/register", async (
            AuthRequest request,
            UserRepository users,
            IPasswordHasher<User> passwordHasher) =>
        {
            var username = request.Username.Trim();
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(request.Password))
            {
                return Results.BadRequest("Username and password are required.");
            }

            var hashedPassword = passwordHasher.HashPassword(new User { Username = username }, request.Password);
            var created = await users.CreateUserAsync(username, hashedPassword);
            return created ? Results.Ok() : Results.Conflict("Username already taken.");
        });

        app.MapPost("/login", async (
            AuthRequest request,
            UserRepository users,
            ProfileRepository profiles,
            IPasswordHasher<User> passwordHasher,
            HttpContext httpContext) =>
        {
            var username = request.Username.Trim();
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(request.Password))
            {
                return Results.BadRequest("Username and password are required.");
            }

            var user = await users.FindByUsernameAsync(username);
            if (user is null) return Results.Unauthorized();

            var verification = passwordHasher.VerifyHashedPassword(user, user.Password, request.Password);
            if (verification == PasswordVerificationResult.Failed) return Results.Unauthorized();

            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name, user.Username)
            };
            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            await httpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity));

            var profile = await profiles.GetProfileAsync(user.Id);
            return Results.Ok(profile);
        });

        app.MapPost("/logout", async (HttpContext httpContext) =>
        {
            await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Ok();
        });

        app.MapGet("/me", async (ClaimsPrincipal user, ProfileRepository profiles) =>
        {
            var profile = await profiles.GetProfileAsync(user.GetUserId());
            return profile is null ? Results.Unauthorized() : Results.Ok(profile);
        }).RequireAuthorization();
    }

    public static int GetUserId(this ClaimsPrincipal user) =>
        int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
