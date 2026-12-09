using Pms.Domain.Enums;

namespace Pms.Application.Features.Auth;

public record LoginRequest(string Email, string Password, string? TenantSlug);

public record AuthResponse(
    string Token,
    DateTimeOffset ExpiresAt,
    UserDto User);

/// <param name="Permissions">Effective permissions of the user's role in the establishment.</param>
public record UserDto(
    Guid Id,
    Guid TenantId,
    string Email,
    string FullName,
    UserRole Role,
    IReadOnlyList<string>? Permissions = null,
    string? TenantName = null,
    DateOnly? BusinessDate = null);
