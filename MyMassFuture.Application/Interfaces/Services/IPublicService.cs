using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Public;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>Signed-out pages and page text (no sign-in needed).</summary>
public interface IPublicService
{
    Task<ServiceResult<LandingDto>> GetLandingAsync(string? language, CancellationToken cancellationToken);

    Task<ServiceResult<SupportDto>> GetSupportAsync(CancellationToken cancellationToken);

    /// <summary>The published block in the language asked for, else in English, else 404. A draft or retired block is never served.</summary>
    Task<ServiceResult<ContentBlockDto>> GetContentAsync(string key, string? language, CancellationToken cancellationToken);
}
