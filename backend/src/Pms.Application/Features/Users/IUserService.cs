namespace Pms.Application.Features.Users;

public interface IUserService
{
    Task<IReadOnlyList<UserListItemDto>> GetAllAsync(CancellationToken ct = default);
    Task<UserListItemDto> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<UserListItemDto> CreateAsync(CreateUserRequest request, CancellationToken ct = default);
    Task<UserListItemDto> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}
