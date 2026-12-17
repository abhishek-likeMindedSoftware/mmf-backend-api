using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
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

    /// <summary>The student opened the link in the claim confirmation email: ticks "Watch for your welcome email". Safe to call again.</summary>
    Task<ServiceResult<TaskDto>> MarkWelcomeEmailOpenedAsync(CancellationToken cancellationToken);

    /// <summary>Brings the student's tasks up to date with their offers, claim and document requests. Saves.</summary>
    Task EnsureAsync(Guid studentId, CancellationToken cancellationToken);
}

public interface IDocumentService
{
    Task<ServiceResult<DocumentsDto>> ListAsync(CancellationToken cancellationToken);
    Task<ServiceResult<StudentDocumentDto>> UploadAsync(string fileName, long length, Stream content, Guid? requestId, CancellationToken cancellationToken);
    Task<ServiceResult> DeleteAsync(Guid documentId, CancellationToken cancellationToken);
    Task<ServiceResult<DocumentFileDto>> OpenAsync(Guid documentId, CancellationToken cancellationToken);
    Task<ServiceResult<FileLinkDto>> LinkAsync(Guid documentId, bool download, CancellationToken cancellationToken);
}

/// <summary>Letters filled from the published DOCX templates and kept in the student's Documents.</summary>
public interface IStudentLetterService
{
    Task<ServiceResult<IReadOnlyList<LetterDto>>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Creates the PDF, saves it to file storage and returns the new document; an older copy of it is removed.</summary>
    Task<ServiceResult<StudentDocumentDto>> GenerateAsync(GenerateLetterRequest request, CancellationToken cancellationToken);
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
/// <summary>
/// Document requests from the staff side (DHE_CONSOLE_PLAN.md section 8.3): DHE staff see every request, a college only its own
/// (scoped from the token; another college's request is not found). Program Administrators, Operations Analysts and
/// Institution Users ask, accept and send back; Read-only staff only look.
/// </summary>
public interface IConsoleDocumentService
{
    Task<ServiceResult<GridResult<ConsoleDocumentRequestDto>>> GetPageAsync(GridQuery query, CancellationToken cancellationToken);
    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync(GridValuesQuery query, CancellationToken cancellationToken);
    Task<ServiceResult<GridFile>> ExportAsync(GridExportQuery query, CancellationToken cancellationToken);
    Task<ServiceResult<ConsoleDocumentRequestDetailDto>> GetAsync(Guid requestId, CancellationToken cancellationToken);
    /// <summary>
    /// The students a request can be sent to, for the New request picker: a college's students who claimed a spot there, every student for
    /// DHE staff who can ask. At most 50, narrowed by <paramref name="search"/>. Read-only staff cannot ask, so they get 403.
    /// </summary>
    Task<ServiceResult<IReadOnlyList<DocumentRequestStudentDto>>> GetStudentOptionsAsync(string? search, CancellationToken cancellationToken);
    Task<ServiceResult<ConsoleDocumentRequestDetailDto>> CreateAsync(CreateDocumentRequestRequest request, CancellationToken cancellationToken);
    Task<ServiceResult<ConsoleDocumentRequestDetailDto>> AcceptAsync(Guid requestId, CancellationToken cancellationToken);
    Task<ServiceResult<ConsoleDocumentRequestDetailDto>> ReturnAsync(Guid requestId, ReturnDocumentRequest request, CancellationToken cancellationToken);

    /// <summary>The newest upload for a request.</summary>
    Task<ServiceResult<DocumentFileDto>> OpenAsync(Guid requestId, CancellationToken cancellationToken);

    /// <summary>One student document by its id (audited as <c>Document.Opened</c>).</summary>
    Task<ServiceResult<DocumentFileDto>> OpenDocumentAsync(Guid documentId, CancellationToken cancellationToken);
    Task<ServiceResult<FileLinkDto>> LinkDocumentAsync(Guid documentId, bool download, CancellationToken cancellationToken);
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
