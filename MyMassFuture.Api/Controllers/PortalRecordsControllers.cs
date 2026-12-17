using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.DTOs.Records;

namespace MyMassFuture.Api.Controllers;

/// <summary>Home, the menu badges, the welcome steps and the option lists (portal "home" area).</summary>
[Route("api/portal")]
[Authorize(Policy = PolicyConstants.LinkedStudent)]
public sealed class PortalHomeController : ApiControllerBase
{
    private readonly IPortalHomeService _home;

    public PortalHomeController(IPortalHomeService home)
    {
        _home = home;
    }

    [HttpGet("home")]
    public async Task<ActionResult<ApiResponse<HomeDto>>> Home(CancellationToken cancellationToken) => FromResult(await _home.HomeAsync(cancellationToken));

    [HttpGet("nav-counts")]
    public async Task<ActionResult<ApiResponse<NavCountsDto>>> NavCounts(CancellationToken cancellationToken) => FromResult(await _home.NavCountsAsync(cancellationToken));

    [HttpGet("welcome")]
    public async Task<ActionResult<ApiResponse<WelcomeDto>>> Welcome(CancellationToken cancellationToken) => FromResult(await _home.WelcomeAsync(cancellationToken));

    [HttpPut("onboarding")]
    public async Task<ActionResult<ApiResponse<object>>> Step([FromBody] SetOnboardingStepRequest request, CancellationToken cancellationToken) =>
        FromResult(await _home.SetOnboardingStepAsync(request.Step, cancellationToken));

    [HttpPost("onboarding/skip")]
    public async Task<ActionResult<ApiResponse<object>>> Skip(CancellationToken cancellationToken) => FromResult(await _home.SkipOnboardingAsync(cancellationToken));

    [HttpPost("onboarding/complete")]
    public async Task<ActionResult<ApiResponse<object>>> Complete(CancellationToken cancellationToken) => FromResult(await _home.CompleteOnboardingAsync(cancellationToken));

    [HttpGet("lookups")]
    public async Task<ActionResult<ApiResponse<LookupsDto>>> Lookups(CancellationToken cancellationToken) => FromResult(await _home.LookupsAsync(cancellationToken));
}

/// <summary>The checklist.</summary>
[Route("api/portal/tasks")]
[Authorize(Policy = PolicyConstants.LinkedStudent)]
public sealed class TasksController : ApiControllerBase
{
    private readonly ITaskService _tasks;

    public TasksController(ITaskService tasks)
    {
        _tasks = tasks;
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<TaskDto>>>> List(CancellationToken cancellationToken) => FromResult(await _tasks.ListAsync(cancellationToken));

    [HttpPost("{id:guid}/done")]
    public async Task<ActionResult<ApiResponse<TaskDto>>> Done(Guid id, CancellationToken cancellationToken) => FromResult(await _tasks.MarkDoneAsync(id, cancellationToken));

    /// <summary>Called when the student arrives from the link in the confirmation email.</summary>
    [HttpPost("welcome-email/done")]
    public async Task<ActionResult<ApiResponse<TaskDto>>> WelcomeEmailOpened(CancellationToken cancellationToken) => FromResult(await _tasks.MarkWelcomeEmailOpenedAsync(cancellationToken));
}

/// <summary>Documents: what DHE sent, what was requested and what the student uploaded.</summary>
[Route("api/portal/documents")]
[Authorize(Policy = PolicyConstants.LinkedStudent)]
public sealed class DocumentsController : ApiControllerBase
{
    private const long RequestLimit = 12 * 1024 * 1024;

    private readonly IDocumentService _documents;

    public DocumentsController(IDocumentService documents)
    {
        _documents = documents;
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<DocumentsDto>>> List(CancellationToken cancellationToken) => FromResult(await _documents.ListAsync(cancellationToken));

    [HttpPost]
    [RequestSizeLimit(RequestLimit)]
    public async Task<ActionResult<ApiResponse<StudentDocumentDto>>> Upload(IFormFile? file, [FromForm] Guid? requestId, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return FromResult(ServiceResult<StudentDocumentDto>.ValidationFailed(new Dictionary<string, string[]> { ["file"] = ["Choose a file to upload."] }));
        }

        await using var stream = file.OpenReadStream();
        return FromResult(await _documents.UploadAsync(file.FileName, file.Length, stream, requestId, cancellationToken), System.Net.HttpStatusCode.Created);
    }

    [HttpDelete("{id:guid}")]
    public async Task<ActionResult<ApiResponse<object>>> Remove(Guid id, CancellationToken cancellationToken) => FromResult(await _documents.DeleteAsync(id, cancellationToken));

    [HttpGet("{id:guid}/file")]
    public async Task<IActionResult> Open(Guid id, CancellationToken cancellationToken)
    {
        var result = await _documents.OpenAsync(id, cancellationToken);
        return result.Success ? File(result.Data!.Content, result.Data.ContentType, result.Data.FileName) : FromResult(result).Result!;
    }

    /// <summary>A short-lived SAS URL to view the file in a frame, or with <c>download=true</c> to save it.</summary>
    [HttpGet("{id:guid}/file-link")]
    public async Task<ActionResult<ApiResponse<FileLinkDto>>> Link(Guid id, [FromQuery] bool download, CancellationToken cancellationToken) =>
        FromResult(await _documents.LinkAsync(id, download, cancellationToken));
}

/// <summary>Letters the student generates from the published document templates.</summary>
[Route("api/portal/letters")]
[Authorize(Policy = PolicyConstants.LinkedStudent)]
public sealed class LettersController : ApiControllerBase
{
    private readonly IStudentLetterService _letters;

    public LettersController(IStudentLetterService letters)
    {
        _letters = letters;
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<LetterDto>>>> List(CancellationToken cancellationToken) => FromResult(await _letters.ListAsync(cancellationToken));

    [HttpPost]
    public async Task<ActionResult<ApiResponse<StudentDocumentDto>>> Generate([FromBody] GenerateLetterRequest request, CancellationToken cancellationToken) =>
        FromResult(await _letters.GenerateAsync(request, cancellationToken), System.Net.HttpStatusCode.Created);
}

/// <summary>The student's conversations with DHE and the colleges.</summary>
[Route("api/portal/threads")]
[Authorize(Policy = PolicyConstants.LinkedStudent)]
public sealed class ThreadsController : ApiControllerBase
{
    private readonly IMessageService _messages;

    public ThreadsController(IMessageService messages)
    {
        _messages = messages;
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ThreadSummaryDto>>>> List(CancellationToken cancellationToken) => FromResult(await _messages.ListAsync(cancellationToken));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ApiResponse<ThreadDto>>> Get(Guid id, CancellationToken cancellationToken) => FromResult(await _messages.GetAsync(id, cancellationToken));

    [HttpPost]
    public async Task<ActionResult<ApiResponse<ThreadDto>>> Create([FromBody] NewThreadRequest request, CancellationToken cancellationToken) =>
        FromResult(await _messages.CreateAsync(request, cancellationToken), System.Net.HttpStatusCode.Created);

    [HttpPost("{id:guid}/messages")]
    public async Task<ActionResult<ApiResponse<ThreadDto>>> Post(Guid id, [FromBody] PostMessageRequest request, CancellationToken cancellationToken) =>
        FromResult(await _messages.PostAsync(id, request, cancellationToken));

    [HttpPost("{id:guid}/read")]
    public async Task<ActionResult<ApiResponse<object>>> Read(Guid id, CancellationToken cancellationToken) => FromResult(await _messages.MarkReadAsync(id, cancellationToken));
}

/// <summary>Notifications, their settings, and the activity list.</summary>
[Route("api/portal")]
[Authorize(Policy = PolicyConstants.LinkedStudent)]
public sealed class NotificationsController : ApiControllerBase
{
    private readonly INotificationService _notifications;

    public NotificationsController(INotificationService notifications)
    {
        _notifications = notifications;
    }

    [HttpGet("notifications")]
    public async Task<ActionResult<ApiResponse<Paged<NotificationDto>>>> List([FromQuery] int page, CancellationToken cancellationToken) =>
        FromResult(await _notifications.ListAsync(page, cancellationToken));

    [HttpPost("notifications/{id:guid}/read")]
    public async Task<ActionResult<ApiResponse<object>>> Read(Guid id, CancellationToken cancellationToken) => FromResult(await _notifications.MarkReadAsync(id, cancellationToken));

    [HttpPost("notifications/read-all")]
    public async Task<ActionResult<ApiResponse<object>>> ReadAll(CancellationToken cancellationToken) => FromResult(await _notifications.MarkAllReadAsync(cancellationToken));

    [HttpGet("notification-preferences")]
    public async Task<ActionResult<ApiResponse<NotificationPreferencesDto>>> Preferences(CancellationToken cancellationToken) => FromResult(await _notifications.PreferencesAsync(cancellationToken));

    [HttpPut("notification-preferences")]
    public async Task<ActionResult<ApiResponse<NotificationPreferencesDto>>> SavePreferences([FromBody] NotificationPreferencesDto request, CancellationToken cancellationToken) =>
        FromResult(await _notifications.SavePreferencesAsync(request, cancellationToken));

    [HttpGet("activity")]
    public async Task<ActionResult<ApiResponse<ActivityDto>>> Activity([FromQuery] string? filter, [FromQuery] int page, CancellationToken cancellationToken) =>
        FromResult(await _notifications.ActivityAsync(filter, page, cancellationToken));
}

/// <summary>My Profile: the facts, the changes a student can make, and the profile form DHE builds.</summary>
[Route("api/portal")]
[Authorize(Policy = PolicyConstants.LinkedStudent)]
public sealed class ProfileController : ApiControllerBase
{
    private readonly IProfileService _profile;
    private readonly IProfileFormService _form;

    public ProfileController(IProfileService profile, IProfileFormService form)
    {
        _profile = profile;
        _form = form;
    }

    [HttpGet("profile")]
    public async Task<ActionResult<ApiResponse<ProfileDto>>> Get(CancellationToken cancellationToken) => FromResult(await _profile.GetAsync(cancellationToken));

    [HttpPut("profile/contact")]
    public async Task<ActionResult<ApiResponse<ProfileDto>>> Contact([FromBody] UpdateContactRequest request, CancellationToken cancellationToken) =>
        FromResult(await _profile.UpdateContactAsync(request, cancellationToken));

    [HttpPost("profile/address")]
    public async Task<ActionResult<ApiResponse<ProfileDto>>> Address([FromBody] AddressChangeRequest request, CancellationToken cancellationToken) =>
        FromResult(await _profile.ChangeAddressAsync(request, cancellationToken), System.Net.HttpStatusCode.Created);

    [HttpPost("profile/corrections")]
    public async Task<ActionResult<ApiResponse<ProfileDto>>> Correction([FromBody] CorrectionRequest request, CancellationToken cancellationToken) =>
        FromResult(await _profile.RequestCorrectionAsync(request, cancellationToken), System.Net.HttpStatusCode.Created);

    [HttpGet("preferences")]
    public async Task<ActionResult<ApiResponse<PreferencesDto>>> Preferences(CancellationToken cancellationToken) => FromResult(await _profile.PreferencesAsync(cancellationToken));

    [HttpPut("preferences")]
    public async Task<ActionResult<ApiResponse<PreferencesDto>>> SavePreferences([FromBody] PreferencesDto request, CancellationToken cancellationToken) =>
        FromResult(await _profile.SavePreferencesAsync(request, cancellationToken));

    /// <summary>The published Student Profile form with the student's answers.</summary>
    [HttpGet("profile/form")]
    public async Task<ActionResult<ApiResponse<ProfileFormDto>>> Form([FromQuery] string? lang, CancellationToken cancellationToken) => FromResult(await _form.GetAsync(lang, cancellationToken));

    /// <summary>What shows, what is required and which answers are wrong for the answers typed so far. Saves nothing.</summary>
    [HttpPost("profile/form/evaluate")]
    public async Task<ActionResult<ApiResponse<ClaimFormEvaluationDto>>> Evaluate([FromBody] ClaimFormValuesRequest request, CancellationToken cancellationToken) =>
        FromResult(await _form.EvaluateAsync(request, cancellationToken));

    [HttpPut("profile/form")]
    public async Task<ActionResult<ApiResponse<ClaimFormEvaluationDto>>> SaveForm([FromBody] ClaimFormValuesRequest request, CancellationToken cancellationToken) =>
        FromResult(await _form.SaveAsync(request, cancellationToken));
}

/// <summary>The staff inbox: every conversation for DHE staff, only their own college's for a college user.</summary>
[Route("api/console/threads")]
[Authorize(Policy = PolicyConstants.DeliveryReader)]
public sealed class ConsoleThreadsController : ApiControllerBase
{
    private readonly IConsoleMessageService _messages;

    public ConsoleThreadsController(IConsoleMessageService messages)
    {
        _messages = messages;
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ConsoleThreadRowDto>>>> List(CancellationToken cancellationToken) => FromResult(await _messages.ListAsync(cancellationToken));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ApiResponse<ConsoleThreadDto>>> Get(Guid id, CancellationToken cancellationToken) => FromResult(await _messages.GetAsync(id, cancellationToken));

    [HttpPost("{id:guid}/messages")]
    public async Task<ActionResult<ApiResponse<ConsoleThreadDto>>> Reply(Guid id, [FromBody] ReplyRequest request, CancellationToken cancellationToken) =>
        FromResult(await _messages.ReplyAsync(id, request, cancellationToken));

    [HttpPost("{id:guid}/close")]
    public async Task<ActionResult<ApiResponse<ConsoleThreadDto>>> Close(Guid id, CancellationToken cancellationToken) => FromResult(await _messages.SetClosedAsync(id, true, cancellationToken));

    [HttpPost("{id:guid}/reopen")]
    public async Task<ActionResult<ApiResponse<ConsoleThreadDto>>> Reopen(Guid id, CancellationToken cancellationToken) => FromResult(await _messages.SetClosedAsync(id, false, cancellationToken));
}

/// <summary>
/// Document requests from the staff side (DHE_CONSOLE_PLAN.md section 8.3): DHE staff see every one, a college only its own.
/// Read-only staff look; the service refuses them Create, Accept and Return.
/// </summary>
[Route("api/console/document-requests")]
[Authorize(Policy = PolicyConstants.DeliveryReader)]
public sealed class ConsoleDocumentRequestsController : ApiControllerBase
{
    private readonly IConsoleDocumentService _documents;

    public ConsoleDocumentRequestsController(IConsoleDocumentService documents)
    {
        _documents = documents;
    }

    [HttpGet]
    public async Task<ActionResult<ApiResponse<GridResult<ConsoleDocumentRequestDto>>>> List([FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _documents.GetPageAsync(query, cancellationToken));

    /// <summary>The distinct values of one column, for its filter checklist.</summary>
    [HttpGet("values")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> Values([FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _documents.GetValuesAsync(query, cancellationToken));

    /// <summary>Every matching request as CSV or XLSX (at most 50,000 rows; audited).</summary>
    [HttpGet("export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> Export([FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _documents.ExportAsync(query, cancellationToken));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ApiResponse<ConsoleDocumentRequestDetailDto>>> Get(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _documents.GetAsync(id, cancellationToken));

    /// <summary>The students a request can be sent to (the New request picker): a college's claimed students, or every student for DHE staff.</summary>
    [HttpGet("students")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<DocumentRequestStudentDto>>>> Students([FromQuery] string? search, CancellationToken cancellationToken) =>
        FromResult(await _documents.GetStudentOptionsAsync(search, cancellationToken));

    [HttpPost]
    public async Task<ActionResult<ApiResponse<ConsoleDocumentRequestDetailDto>>> Create([FromBody] CreateDocumentRequestRequest request, CancellationToken cancellationToken) =>
        FromResult(await _documents.CreateAsync(request, cancellationToken), System.Net.HttpStatusCode.Created);

    [HttpPost("{id:guid}/accept")]
    public async Task<ActionResult<ApiResponse<ConsoleDocumentRequestDetailDto>>> Accept(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _documents.AcceptAsync(id, cancellationToken));

    [HttpPost("{id:guid}/return")]
    public async Task<ActionResult<ApiResponse<ConsoleDocumentRequestDetailDto>>> Return(Guid id, [FromBody] ReturnDocumentRequest request, CancellationToken cancellationToken) =>
        FromResult(await _documents.ReturnAsync(id, request, cancellationToken));

    /// <summary>The newest upload for the request.</summary>
    [HttpGet("{id:guid}/file")]
    public async Task<IActionResult> Open(Guid id, CancellationToken cancellationToken)
    {
        var result = await _documents.OpenAsync(id, cancellationToken);
        return result.Success ? File(result.Data!.Content, result.Data.ContentType, result.Data.FileName) : FromResult(result).Result!;
    }
}

/// <summary>A student's file by its id, for staff: any file for DHE, a college only the files sent for its own requests (audited).</summary>
[Route("api/console/documents")]
[Authorize(Policy = PolicyConstants.DeliveryReader)]
public sealed class ConsoleDocumentsController : ApiControllerBase
{
    private readonly IConsoleDocumentService _documents;

    public ConsoleDocumentsController(IConsoleDocumentService documents)
    {
        _documents = documents;
    }

    [HttpGet("{id:guid}/file")]
    public async Task<IActionResult> Open(Guid id, CancellationToken cancellationToken)
    {
        var result = await _documents.OpenDocumentAsync(id, cancellationToken);
        return result.Success ? File(result.Data!.Content, result.Data.ContentType, result.Data.FileName) : FromResult(result).Result!;
    }

    /// <summary>A short-lived SAS URL to view the file in a frame, or with <c>download=true</c> to save it (audited).</summary>
    [HttpGet("{id:guid}/file-link")]
    public async Task<ActionResult<ApiResponse<FileLinkDto>>> Link(Guid id, [FromQuery] bool download, CancellationToken cancellationToken) =>
        FromResult(await _documents.LinkDocumentAsync(id, download, cancellationToken));
}
