using Microsoft.EntityFrameworkCore;
using SmartERP.Common.Abstractions;
using SmartERP.Common.Models;
using SmartERP.Identity.Application.Abstractions;
using SmartERP.Identity.Application.Dtos;
using SmartERP.Identity.Application.Mapping;
using SmartERP.Identity.Domain.Entities;

namespace SmartERP.Identity.Application.Services;

/// <summary>Read side of the Users &amp; Roles admin screen.</summary>
public interface IUserQueryService
{
    Task<PagedResult<UserDto>> GetPagedAsync(UserQueryParameters parameters, CancellationToken ct = default);

    Task<UserDto> GetByIdAsync(Guid id, CancellationToken ct = default);
}

/// <inheritdoc />
public sealed class UserQueryService : IUserQueryService
{
    /// <summary>
    /// Sortable columns, keyed by the camelCase name the client sends.
    /// </summary>
    /// <remarks>
    /// An allow-list, not a reflection lookup. <c>?sortBy=passwordHash</c> would otherwise order the
    /// grid by password hash - which, over enough pages, leaks the hashes. Anything not in this map
    /// falls back to the default order rather than throwing, because a stale bookmark should not 500.
    /// </remarks>
    private static readonly Dictionary<string, Func<IQueryable<User>, bool, IQueryable<User>>> Sorters =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["userName"] = (q, desc) => desc ? q.OrderByDescending(u => u.UserName) : q.OrderBy(u => u.UserName),
            ["email"] = (q, desc) => desc ? q.OrderByDescending(u => u.Email) : q.OrderBy(u => u.Email),
            ["fullName"] = (q, desc) => desc ? q.OrderByDescending(u => u.FullName) : q.OrderBy(u => u.FullName),
            ["isActive"] = (q, desc) => desc ? q.OrderByDescending(u => u.IsActive) : q.OrderBy(u => u.IsActive),
            ["lastLoginAtUtc"] = (q, desc) => desc ? q.OrderByDescending(u => u.LastLoginAtUtc) : q.OrderBy(u => u.LastLoginAtUtc),
            ["createdAtUtc"] = (q, desc) => desc ? q.OrderByDescending(u => u.CreatedAtUtc) : q.OrderBy(u => u.CreatedAtUtc)
        };

    private readonly IUserRepository _users;
    private readonly IDateTimeProvider _clock;

    public UserQueryService(IUserRepository users, IDateTimeProvider clock)
    {
        _users = users;
        _clock = clock;
    }

    public async Task<PagedResult<UserDto>> GetPagedAsync(UserQueryParameters p, CancellationToken ct = default)
    {
        var query = _users.Query();

        if (p.IsActive.HasValue)
        {
            query = query.Where(u => u.IsActive == p.IsActive.Value);
        }

        if (!string.IsNullOrWhiteSpace(p.Role))
        {
            query = query.Where(u => u.UserRoles.Any(ur => ur.Role.Name == p.Role));
        }

        if (p.NormalisedSearch is { } search)
        {
            // EF translates this to LIKE '%search%'. It cannot use an index, which is fine at the
            // scale of a user table and would not be for invoice lines - there, full-text search.
            var pattern = $"%{search}%";
            query = query.Where(u =>
                EF.Functions.Like(u.UserName, pattern) ||
                EF.Functions.Like(u.Email, pattern) ||
                EF.Functions.Like(u.FullName, pattern));
        }

        // Count before paging, on the filtered query, in its own round trip.
        var total = await query.CountAsync(ct);

        if (total == 0)
        {
            return PagedResult<UserDto>.Empty(p.PageNumber, p.PageSize);
        }

        query = Sorters.TryGetValue(p.SortBy ?? string.Empty, out var sorter)
            ? sorter(query, p.IsDescending)
            // A deterministic tiebreaker. Without one, SQL Server may return the same row on two
            // different pages and omit another entirely - OFFSET/FETCH over an unstable sort is
            // not a stable pagination.
            : query.OrderBy(u => u.UserName);

        var users = await query
            .Skip(p.Skip)
            .Take(p.PageSize)
            .Include(u => u.UserRoles)
            .ThenInclude(ur => ur.Role)
            .ToListAsync(ct);

        var now = _clock.UtcNow;
        var items = users.Select(u => UserMapper.ToDto(u, now)).ToArray();

        return new PagedResult<UserDto>(items, total, p.PageNumber, p.PageSize);
    }

    public async Task<UserDto> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var user = await _users.FindByIdAsync(id, ct)
                   ?? throw new Common.Exceptions.NotFoundException(nameof(User), id);

        return UserMapper.ToDto(user, _clock.UtcNow);
    }
}
