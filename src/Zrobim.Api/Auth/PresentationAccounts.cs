namespace Zrobim.Api.Auth;

internal static class PresentationAccounts
{
    public const string Domain = "@presentation.zrobim.example";
    public const string ClientPrefix = "client-";
    public const string MasterPrefix = "master-";

    public static bool Enabled(IConfiguration configuration) =>
        configuration.GetValue<bool>("DemoPayment:Enabled") &&
        (configuration.GetValue<bool?>("Presentation:Enabled") ??
         configuration.GetValue<bool>("DemoCatalog:SeedOnStartup"));

    public static bool TryGetPair(string? email, out string pair)
    {
        pair = "";
        if (email is null || !email.EndsWith(Domain, StringComparison.Ordinal))
            return false;
        var prefix = email.StartsWith(ClientPrefix, StringComparison.Ordinal) ? ClientPrefix : MasterPrefix;
        if (!email.StartsWith(prefix, StringComparison.Ordinal) || email.Length != prefix.Length + 32 + Domain.Length)
            return false;
        pair = email.Substring(prefix.Length, 32);
        return Guid.TryParseExact(pair, "N", out _);
    }

    public static string MasterEmail(string pair) => MasterPrefix + pair + Domain;
    public static string ClientEmail(string pair) => ClientPrefix + pair + Domain;
}
