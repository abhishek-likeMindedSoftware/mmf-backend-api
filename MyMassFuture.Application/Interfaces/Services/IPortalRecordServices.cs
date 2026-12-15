using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Records;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>Home, the menu badges, the welcome steps and the option lists (portal "home" area).</summary>
public interface IPortalHomeService
{
    Task<ServiceResult<HomeDto>> HomeAsync(CancellationToken cancellationToken);
    Task<ServiceResult<NavCountsDto>> NavCountsAsync(CancellationToken cancellationToken);
    Task<ServiceResult<WelcomeDto>> WelcomeAsync(CancellationToken cancellationToken);
    Task<ServiceResult> SetOnboardingStepAsync(int step, CancellationToken cancellationToken);
    Task<ServiceResult> SkipOnboardingAsync(CancellationToken cancellationToken);
    Task<ServiceResult> CompleteOnboardingAsync(CancellationToken cancellationToken);
    Task<ServiceResult<LookupsDto>> LookupsAsync(CancellationToken cancellationToken);
}

/// <summary>The checklist. Tasks are made from the task templates and the student's own situation, never twice and never reopened once done.</summary>
public interface ITaskService
{
    Task<ServiceResult<IReadOnlyList<TaskDto>>> ListAsync(CancellationToken cancellationToken);
    Task<ServiceResult<TaskDto>> MarkDoneAsync(Guid taskId, CancellationToken cancellationToken);

    /// <summary>Brings the student's tasks up to date with their offers, claim and document requests. Saves.</summary>
    Task EnsureAsync(Guid studentId, CancellationToken cancellationToken);
}

public interface IDocumentService
{
    Task<ServiceResult<DocumentsDto>> ListAsync(CancellationToken cancellationToken);
    Task<ServiceResult<StudentDocumentDto>> UploadAsync(string fileName, long length, Stream content, Guid? requestId, CancellationToken cancellationToken);
    Task<ServiceResult> DeleteAsync(Guid documentId, CancellationToken cancellationToken);
    Task<ServiceResult<DocumentFileDto>> OpenAsync(Guid documentId, CancellationToken cancellationToken);
}

public interface IMessageService
{
    Task<ServiceResult<IReadOnlyList<ThreadSummaryDto>>> ListAsync(CancellationToken cancellationToken);
    Task<ServiceResult<ThreadDto>> GetAsync(Guid threadId, CancellationToken cancellationToken);
    Task<ServiceResult<ThreadDto>> CreateAsync(NewThreadRequest request, CancellationToken cancellationToken);
    Task<ServiceResult<ThreadDto>> PostAsync(Guid threadId, PostMessageRequest request, CancellationToken cancellationToken);
    Task<ServiceResult> MarkReadAsync(Guid threadId, CancellationToken cancellationToken);
}

/// <summary>The staff side of the same conversations: DHE staff see every one, a college only its own.</summary>
public interface IConsoleMessageService
{
    Task<ServiceResult<IReadOnlyList<ConsoleThreadRowDto>>> ListAsync(CancellationToken cancellationToken);
    Task<ServiceResult<ConsoleThreadDto>> GetAsync(Guid threadId, CancellationToken cancellationToken);
    Task<ServiceResult<ConsoleThreadDto>> ReplyAsync(Guid threadId, ReplyRequest request, CancellationToken cancellationToken);
    Task<ServiceResult<ConsoleThreadDto>> SetClosedAsync(Guid threadId, bool closed, CancellationToken cancellationToken);
}

/// <summary>Document requests from the staff side: ask a student for a document, then accept or return what they upload.</summary>
public interface IConsoleDocumentService
{
    Task<ServiceResult<IReadOnlyList<ConsoleDocumentRequestDto>>> ListAsync(CancellationToken cancellationToken);
    Task<ServiceResult<ConsoleDocumentRequestDto>> CreateAsync(CreateDocumentRequestRequest request, CancellationToken cancellationToken);
    Task<ServiceResult<ConsoleDocumentRequestDto>> AcceptAsync(Guid requestId, CancellationToken cancellationToken);
    Task<ServiceResult<ConsoleDocumentRequestDto>> ReturnAsync(Guid requestId, ReturnDocumentRequest request, CancellationToken cancellationToken);
    Task<ServiceResult<DocumentFileDto>> OpenAsync(Guid requestId, CancellationToken cancellationToken);
}

public interface INotificationService
{
    Task<ServiceResult<Paged<NotificationDto>>> ListAsync(int page, CancellationToken cancellationToken);
    Task<ServiceResult> MarkReadAsync(Guid id, CancellationToken cancellationToken);
    Task<ServiceResult> MarkAllReadAsync(CancellationToken cancellationToken);
    Task<ServiceResult<NotificationPreferencesDto>> PreferencesAsync(CancellationToken cancellationToken);
    Task<ServiceResult<NotificationPreferencesDto>> SavePreferencesAsync(NotificationPreferencesDto request, CancellationToken cancellationToken);
    Task<ServiceResult<ActivityDto>> ActivityAsync(string? filter, int page, CancellationToken cancellationToken);
}

/// <summary>My Profile: the facts we hold, the contact and address changes, corrections, and the study preferences.</summary>
public interface IProfileService
{
    Task<ServiceResult<ProfileDto>> GetAsync(CancellationToken cancellationToken);
    Task<ServiceResult<ProfileDto>> UpdateContactAsync(UpdateContactRequest request, CancellationToken cancellationToken);
    Task<ServiceResult<ProfileDto>> ChangeAddressAsync(AddressChangeRequest request, CancellationToken cancellationToken);
    Task<ServiceResult<ProfileDto>> RequestCorrectionAsync(CorrectionRequest request, CancellationToken cancellationToken);
    Task<ServiceResult<PreferencesDto>> PreferencesAsync(CancellationToken cancellationToken);
    Task<ServiceResult<PreferencesDto>> SavePreferencesAsync(PreferencesDto request, CancellationToken cancellationToken);
}

/// <summary>The published Student Profile form the console builds, filled in by the student.</summary>
public interface IProfileFormService
{
    Task<ServiceResult<ProfileFormDto>> GetAsync(string? lang, CancellationToken cancellationToken);
    Task<ServiceResult<ClaimFormEvaluationDto>> EvaluateAsync(ClaimFormValuesRequest request, CancellationToken cancellationToken);
    Task<ServiceResult<ClaimFormEvaluationDto>> SaveAsync(ClaimFormValuesRequest request, CancellationToken cancellationToken);
}
