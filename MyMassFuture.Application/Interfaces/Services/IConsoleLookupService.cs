using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Console;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>Console pick lists (<c>GET /api/console/lookups</c>) and the student picker.</summary>
public interface IConsoleLookupService
{
    Task<ServiceResult<ConsoleLookupsDto>> GetLookupsAsync(CancellationToken cancellationToken);

    /// <summary>Up to 10 students by name or SASID ending; an empty list for a query under 2 characters.</summary>
    Task<ServiceResult<IReadOnlyList<StudentRef>>> SearchStudentsAsync(string? query, CancellationToken cancellationToken);
}
