namespace Pms.Infrastructure.Security;

public class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "pms-api";
    public string Audience { get; set; } = "pms-clients";

    /// <summary>Well-known development key. Refused outside the Development environment.</summary>
    public const string DevelopmentPlaceholder = "CHANGE_ME_super_secret_key_at_least_32_chars_long!!";

    public const int MinimumSecretLength = 32;

    /// <summary>HMAC signing key. MUST be overridden in production via configuration.</summary>
    public string Secret { get; set; } = DevelopmentPlaceholder;

    public int ExpiryMinutes { get; set; } = 480; // 8h shift

    /// <summary>
    /// Returns why the signing key is unsafe for a non-development deployment, or
    /// null when it is acceptable. Anyone knowing the key can forge admin tokens.
    /// </summary>
    public string? GetProductionSecretProblem()
    {
        if (string.IsNullOrWhiteSpace(Secret))
            return "Jwt:Secret is empty.";
        if (Secret.Contains("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
            return "Jwt:Secret still contains the public placeholder value.";
        if (Secret.Length < MinimumSecretLength)
            return $"Jwt:Secret must be at least {MinimumSecretLength} characters.";
        return null;
    }
}
