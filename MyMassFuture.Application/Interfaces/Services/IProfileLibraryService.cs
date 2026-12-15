using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Profiles;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>The section library and question bank (DHE_CONSOLE_PLAN.md section 8.3).</summary>
public interface IProfileLibraryService
{
    Task<ServiceResult<GridResult<ProfileSectionAdminDto>>> GetSectionsAsync(CancellationToken cancellationToken);

    Task<ServiceResult<ProfileSectionAdminDto>> CreateSectionAsync(SaveProfileSectionRequest request, CancellationToken cancellationToken);

    Task<ServiceResult<ProfileSectionAdminDto>> UpdateSectionAsync(Guid id, SaveProfileSectionRequest request, CancellationToken cancellationToken);

    Task<ServiceResult<GridResult<ProfileQuestionAdminDto>>> GetQuestionsAsync(CancellationToken cancellationToken);

    Task<ServiceResult<ProfileQuestionAdminDto>> GetQuestionAsync(Guid id, CancellationToken cancellationToken);

    Task<ServiceResult<ProfileQuestionAdminDto>> CreateQuestionAsync(SaveProfileQuestionRequest request, CancellationToken cancellationToken);

    Task<ServiceResult<ProfileQuestionAdminDto>> UpdateQuestionAsync(Guid id, SaveProfileQuestionRequest request, CancellationToken cancellationToken);
}
