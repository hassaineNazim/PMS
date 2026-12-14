using FluentValidation;
using Pms.Domain.Enums;

namespace Pms.Application.Features.Users;

public record UserListItemDto(
    Guid Id,
    string Email,
    string FullName,
    UserRole Role,
    bool IsActive,
    DateTimeOffset? LastLoginAt,
    DateTimeOffset CreatedAt);

public record CreateUserRequest(
    string Email,
    string FullName,
    string Password,
    UserRole Role);

public record UpdateUserRequest(
    string FullName,
    UserRole Role,
    bool IsActive,
    string? NewPassword);

public class CreateUserValidator : AbstractValidator<CreateUserRequest>
{
    public CreateUserValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(200);
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(6).MaximumLength(100);
    }
}

public class UpdateUserValidator : AbstractValidator<UpdateUserRequest>
{
    public UpdateUserValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.NewPassword).MinimumLength(6).MaximumLength(100).When(x => !string.IsNullOrWhiteSpace(x.NewPassword));
    }
}
