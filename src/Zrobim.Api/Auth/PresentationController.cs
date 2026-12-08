using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Zrobim.Api.Catalog;
using Zrobim.Api.Data;
using Zrobim.Api.Masters;
using Zrobim.Api.Schedule;
using Zrobim.Api.Users;

namespace Zrobim.Api.Auth;

[ApiController]
[Route("api/presentation")]
public class PresentationController(ZrobimDbContext db, JwtTokenService tokens, IConfiguration configuration)
    : ControllerBase
{
    [HttpPost("login")]
    [EnableRateLimiting(AuthServiceCollectionExtensions.RateLimitPolicy)]
    public async Task<ActionResult<AuthResponse>> Login(PresentationLogin request, CancellationToken ct)
    {
        if (!PresentationAccounts.Enabled(configuration))
            return NotFound();
        if (!(string.Equals(request.Login.Trim(), "админ", StringComparison.OrdinalIgnoreCase) ||
              string.Equals(request.Login.Trim(), "admin", StringComparison.OrdinalIgnoreCase)) ||
            request.Password is not ("админ" or "admin"))
            return Problem(statusCode: 401, title: "Неверный логин или пароль.");

        var pair = Guid.NewGuid().ToString("N");
        var client = new User
        {
            Email = PresentationAccounts.ClientEmail(pair), PasswordHash = "Ag==",
            Role = UserRole.Client, FirstName = "Алекс", LastName = "Демо"
        };
        var user = new User
        {
            Email = PresentationAccounts.MasterEmail(pair), PasswordHash = "Ag==",
            Role = UserRole.Master, FirstName = "Анна", LastName = "Демо"
        };
        var master = new Master { User = user, City = "Минск", VerificationStatus = VerificationStatus.Approved };

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        const string categoryName = "Уборка и клининг";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO categories (name) VALUES ({categoryName}) ON CONFLICT (name) DO NOTHING
            """, ct);
        var categoryId = await db.Categories.Where(c => c.Name == categoryName).Select(c => c.Id).SingleAsync(ct);
        db.Users.Add(client);
        db.Services.Add(new Service
        {
            Master = master, CategoryId = categoryId, Name = "Поддерживающая уборка",
            Description = "Уборка комнаты, кухни и санузла.", Price = 45,
            DurationMinutes = 60, LocationType = LocationType.MasterPlace
        });
        db.WorkingHours.AddRange(Enumerable.Range(1, 6).Select(day => new WorkingHours
        {
            Master = master, DayOfWeek = day, StartTime = new(9, 0), EndTime = new(18, 0)
        }));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return SignIn(client, null);
    }

    [HttpPost("switch")]
    [Authorize(Roles = Roles.Client + "," + Roles.Master)]
    public async Task<ActionResult<AuthResponse>> Switch(PresentationRole request, CancellationToken ct)
    {
        if (!TryGetPair(out var pair))
            return NotFound();
        if (request.Role is not (UserRole.Client or UserRole.Master))
            return BadRequest();

        var email = request.Role == UserRole.Client
            ? PresentationAccounts.ClientEmail(pair) : PresentationAccounts.MasterEmail(pair);
        var account = await db.Users.Where(u => u.Email == email && u.Role == request.Role && u.IsActive)
            .Select(u => new
            {
                User = u,
                MasterId = db.Masters.Where(m => m.UserId == u.Id).Select(m => (Guid?)m.Id).FirstOrDefault()
            }).SingleOrDefaultAsync(ct);
        return account is null ? NotFound() : SignIn(account.User, account.MasterId);
    }

    [HttpGet("service")]
    [Authorize(Roles = Roles.Client)]
    public async Task<ActionResult<CatalogSearchResult>> GetService(CancellationToken ct)
    {
        if (!TryGetPair(out var pair))
            return NotFound();

        var email = PresentationAccounts.MasterEmail(pair);
        var service = await db.Services.BookableBy(User.FindFirstValue(JwtRegisteredClaimNames.Email))
            .Where(s => s.Master.User.Email == email)
            .OrderBy(s => s.CreatedAt).ThenBy(s => s.Id)
            .Select(s => new CatalogSearchResult(s.Category.Name,
                new CatalogMaster(s.MasterId, s.Master.User.FirstName, s.Master.User.LastName,
                    s.Master.City, s.Master.Description, 0, 0, null, 4.9m),
                new CatalogService(s.Id, s.Name, s.Description, s.Price, "BYN", s.DurationMinutes, s.LocationType)))
            .FirstOrDefaultAsync(ct);
        return service is null
            ? Problem(statusCode: 404, title: "Включите услугу в кабинете мастера для тестовой записи.")
            : service;
    }

    private bool TryGetPair(out string pair)
    {
        var isPresentation = PresentationAccounts.TryGetPair(User.FindFirstValue(JwtRegisteredClaimNames.Email), out pair);
        return isPresentation && PresentationAccounts.Enabled(configuration);
    }

    private AuthResponse SignIn(User user, Guid? masterId)
    {
        var token = tokens.CreateToken(user);
        return new AuthResponse(token.Token, token.ExpiresAt, UserResponse.From(user, masterId));
    }
}

public sealed record PresentationLogin([Required, MaxLength(255)] string Login, [Required, MaxLength(128)] string Password);
public sealed record PresentationRole([Required] UserRole? Role);
