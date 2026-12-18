using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.OfferFiles;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Api.Controllers;

/// <summary>The console Students grid and Student 360 (DHE_CONSOLE_PLAN.md sections 8.1, 8.3 and 8.4). DHE staff only.</summary>
[Route("api/console/students")]
[Authorize(Policy = PolicyConstants.Staff)]
public sealed class StudentsController : ApiControllerBase
{
    private readonly IStudentGridService _students;
    private readonly IStudentRecordService _records;
    private readonly IStudent360Service _tabs;
    private readonly ICorrectionService _corrections;
    private readonly IStudentActionService _actions;
    private readonly IInvitationService _invitations;
    private readonly IStudentImportService _import;
    private readonly IStudentManageService _manage;
    private readonly IImpersonationService _impersonation;

    public StudentsController(
        IStudentManageService manage, IStudentImportService import, IStudentGridService students, IStudentRecordService records, IStudent360Service tabs, ICorrectionService corrections, IStudentActionService actions,
        IInvitationService invitations, IImpersonationService impersonation)
    {
        _impersonation = impersonation;
        _manage = manage;
        _import = import;
        _invitations = invitations;
        _actions = actions;
        _students = students;
        _records = records;
        _tabs = tabs;
        _corrections = corrections;
    }

    [HttpGet]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<GridResult<StudentRowDto>>>> List([FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _students.GetPageAsync(query, cancellationToken));

    /// <summary>Adds one student record. Program Administrators only; audited with a reason.</summary>
    [HttpPost]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<Student360Dto>>> Create([FromBody] CreateStudentRequest request, CancellationToken cancellationToken) =>
        FromResult(await _manage.CreateAsync(request, cancellationToken), HttpStatusCode.Created);

    /// <summary>The distinct values of one column, for its filter checklist.</summary>
    [HttpGet("values")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> Values([FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _students.GetValuesAsync(query, cancellationToken));

    /// <summary>Every matching student as CSV or XLSX (at most 50,000 rows; audited).</summary>
    [HttpGet("export")]
    [Authorize(Policy = PolicyConstants.Staff)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> Export([FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _students.ExportAsync(query, cancellationToken));

    /// <summary>Email and phone by SASID from an .xlsx or .csv file, for students who are not linked yet.</summary>
    [HttpPost("contacts/import")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<ActionResult<ApiResponse<ImportContactsResultDto>>> ImportContacts(IFormFile? file, CancellationToken cancellationToken)
    {
        return await FromUpload(file, (name, length, content) => _invitations.ImportContactsAsync(name, length, content, cancellationToken));
    }

    /// <summary>Adds and updates student records by SASID from an .xlsx or .csv file.</summary>
    [HttpPost("import")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<ActionResult<ApiResponse<SpreadsheetImportResultDto>>> Import(IFormFile? file, CancellationToken cancellationToken) =>
        await FromUpload(file, (name, length, content) => _import.ImportAsync(name, length, content, cancellationToken));

    /// <summary>An empty .xlsx with the column headings the import reads.</summary>
    [HttpGet("import-template")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public ActionResult ImportTemplate() => FromFile(_import.GetTemplate());

    /// <summary>Emails each chosen student a single-use link that creates their account and links their record.</summary>
    [HttpPost("link-invitations")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<SendInvitationsResultDto>>> SendInvitations(
        [FromBody] SendInvitationsRequest request, CancellationToken cancellationToken) =>
        FromResult(await _invitations.SendAsync(request, cancellationToken));

    [HttpGet("{id:guid}")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<Student360Dto>>> Get(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _records.GetAsync(id, cancellationToken));

    /// <summary>Deletes a student and their offers (a soft delete). Program Administrators only; audited with a reason.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<object>>> Delete(Guid id, [FromBody] ReasonRequest request, CancellationToken cancellationToken) =>
        FromResult(await _manage.DeleteAsync(id, request, cancellationToken));

    [HttpGet("{id:guid}/linking")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<StudentLinkingTabDto>>> Linking(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _records.GetLinkingAsync(id, cancellationToken));

    [HttpGet("{id:guid}/profile")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<StudentProfileTabDto>>> Profile(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _tabs.GetProfileAsync(id, cancellationToken));

    /// <summary>The student's offers as a grid (the Offers grid's fields).</summary>
    [HttpGet("{id:guid}/offers")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<GridResult<ConsoleOfferRowDto>>>> Offers(Guid id, [FromQuery] GridQuery query, CancellationToken cancellationToken) =>
        FromResult(await _tabs.GetOffersAsync(id, query, cancellationToken));

    [HttpGet("{id:guid}/offers/values")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ColumnValueDto>>>> OfferValues(
        Guid id, [FromQuery] GridValuesQuery query, CancellationToken cancellationToken) =>
        FromResult(await _tabs.GetOfferValuesAsync(id, query, cancellationToken));

    [HttpGet("{id:guid}/offers/export")]
    [Authorize(Policy = PolicyConstants.Staff)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult> ExportOffers(Guid id, [FromQuery] GridExportQuery query, CancellationToken cancellationToken) =>
        FromFile(await _tabs.ExportOffersAsync(id, query, cancellationToken));

    [HttpGet("{id:guid}/claims")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ConsoleClaimRowDto>>>> Claims(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _tabs.GetClaimsAsync(id, cancellationToken));

    [HttpGet("{id:guid}/guardians")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ConsoleGuardianAccessDto>>>> Guardians(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _tabs.GetGuardiansAsync(id, cancellationToken));

    [HttpGet("{id:guid}/tasks-documents")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<StudentTasksDocumentsTabDto>>> TasksDocuments(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _tabs.GetTasksDocumentsAsync(id, cancellationToken));

    [HttpGet("{id:guid}/messages")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ConsoleThreadDto>>>> Messages(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _tabs.GetMessagesAsync(id, cancellationToken));

    /// <summary>The student's profile correction requests, newest first.</summary>
    [HttpGet("{id:guid}/corrections")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<CorrectionDto>>>> Corrections(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _corrections.GetForStudentAsync(id, cancellationToken));

    /// <summary>The student's audit entries, newest first, 50 a page.</summary>
    [HttpGet("{id:guid}/history")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<Paged<AuditEntryDto>>>> History(Guid id, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
        FromResult(await _tabs.GetHistoryAsync(id, page, cancellationToken));

    /// <summary>The emails sent about the student (the send log), newest first, 25 a page.</summary>
    [HttpGet("{id:guid}/notification-log")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<Paged<NotificationLogEntryDto>>>> NotificationLog(
        Guid id, [FromQuery] int page = 1, CancellationToken cancellationToken = default) =>
        FromResult(await _tabs.GetNotificationLogAsync(id, page, cancellationToken));

    /// <summary>One logged email of the student with its body (single-use tokens hidden).</summary>
    [HttpGet("{id:guid}/notification-log/{logId:guid}")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<NotificationLogDetailDto>>> NotificationLogEntry(
        Guid id, Guid logId, CancellationToken cancellationToken) =>
        FromResult(await _tabs.GetNotificationLogEntryAsync(id, logId, cancellationToken));

    [HttpPut("{id:guid}/contact")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<StudentProfileTabDto>>> UpdateContact(
        Guid id, [FromBody] UpdateStudentContactRequest request, CancellationToken cancellationToken) =>
        FromResult(await _tabs.UpdateContactAsync(id, request, cancellationToken));

    /// <summary>Edit record: the student's names, date of birth, high school, graduation year, middle school and address (audited, with a reason).</summary>
    [HttpPut("{id:guid}/record")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<StudentProfileTabDto>>> UpdateRecord(
        Guid id, [FromBody] UpdateStudentRecordRequest request, CancellationToken cancellationToken) =>
        FromResult(await _tabs.UpdateRecordAsync(id, request, cancellationToken));

    [HttpPost("{id:guid}/unlock")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<Student360Dto>>> Unlock(Guid id, [FromBody] ReasonRequest request, CancellationToken cancellationToken) =>
        FromResult(await _records.UnlockAsync(id, request, cancellationToken));

    [HttpPost("{id:guid}/link")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<Student360Dto>>> Link(Guid id, [FromBody] LinkStudentRequest request, CancellationToken cancellationToken) =>
        FromResult(await _records.LinkAsync(id, request, cancellationToken));

    [HttpPost("{id:guid}/unlink")]
    [Authorize(Policy = PolicyConstants.ProgramAdministrator)]
    public async Task<ActionResult<ApiResponse<Student360Dto>>> Unlink(Guid id, [FromBody] ReasonRequest request, CancellationToken cancellationToken) =>
        FromResult(await _records.UnlinkAsync(id, request, cancellationToken));

    /// <summary>Sends the claim confirmation email again (audited, with a reason).</summary>
    [HttpPost("{id:guid}/resend-confirmation")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<ConfirmationSentDto>>> ResendConfirmation(
        Guid id, [FromBody] ReasonRequest request, CancellationToken cancellationToken) =>
        FromResult(await _actions.ResendConfirmationAsync(id, request, cancellationToken));

    /// <summary>A five-minute, read-only portal token for "View as student" (audited).</summary>
    [HttpPost("{id:guid}/preview-token")]
    [Authorize(Policy = PolicyConstants.Staff)]
    public async Task<ActionResult<ApiResponse<PreviewTokenDto>>> PreviewToken(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _actions.CreatePreviewTokenAsync(id, cancellationToken));

    /// <summary>
    /// "Impersonate": the portal address to open in a new tab, signed in as the student (audited). Program
    /// Administrators and Operations Analysts; linked students only.
    /// </summary>
    [HttpPost("{id:guid}/impersonation")]
    [Authorize(Policy = PolicyConstants.StaffOperator)]
    public async Task<ActionResult<ApiResponse<ImpersonationStartDto>>> Impersonate(Guid id, CancellationToken cancellationToken) =>
        FromResult(await _impersonation.StartAsync(id, cancellationToken));
}
