namespace Zrobim.Api.Catalog;

internal static class DemoRating
{
    private static readonly IReadOnlyDictionary<Guid, (string Email, decimal Rating)> Profiles =
        Enumerable.Range(2, 47)
            .Select(n => (Id: Guid.Parse($"d0710000-0000-4000-8000-{n:D12}"),
                Email: $"showcase-{n}@zrobim.example", Rating: 4.5m + n % 6 / 10m))
            .Append((Id: Guid.Parse("c8140b79-0b31-4888-a849-57b68d6f8a31"),
                Email: "catalog-master@zrobim.example", Rating: 4.9m))
            .ToDictionary(p => p.Id, p => (p.Email, p.Rating));

    public static decimal? ForProfile(Guid userId, string email) =>
        Profiles.TryGetValue(userId, out var profile) && profile.Email == email ? profile.Rating : null;
}
