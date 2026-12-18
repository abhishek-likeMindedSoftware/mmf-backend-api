using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.OfferFiles;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>
/// The Student 360 tabs in the console (DHE_CONSOLE_PLAN.md section 8.3 "Students and Student 360") and Edit contact.
/// DHE staff only: anyone else gets 404. The header and linking actions are in <see cref="IStudentRecordService"/>.
/// </summary>
public interface IStudent360Service
{
    /// <summary>The student's resolved profile template, read-only, with the full SASID and the contact fields.</summary>
    Task<ServiceResult<StudentProfileTabDto>> GetProfileAsync(Guid studentId, CancellationToken cancellationToken);

    Task<ServiceResult<GridResult<ConsoleOfferRowDto>>> GetOffersAsync(Guid studentId, GridQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetOfferValuesAsync(Guid studentId, GridValuesQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<GridFile>> ExportOffersAsync(Guid studentId, GridExportQuery query, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ConsoleClaimRowDto>>> GetClaimsAsync(Guid studentId, CancellationToken cancellationToken);

    Task<ServiceResult<IReadOnlyList<ConsoleGuardianAccessDto>>> GetGuardiansAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>The student's checklist, documents and document requests.</summary>
    Task<ServiceResult<StudentTasksDocumentsTabDto>> GetTasksDocumentsAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>The student's conversations with DHE and colleges, newest first, with their messages (opening the tab does not mark them read).</summary>
    Task<ServiceResult<IReadOnlyList<ConsoleThreadDto>>> GetMessagesAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>One page of the student's audit entries, newest first (pages start at 1).</summary>
    Task<ServiceResult<Paged<AuditEntryDto>>> GetHistoryAsync(Guid studentId, int page, CancellationToken cancellationToken);

    /// <summary>One page of the emails sent about the student (subject, address, template, status, error), newest first (pages start at 1).</summary>
    Task<ServiceResult<Paged<NotificationLogEntryDto>>> GetNotificationLogAsync(Guid studentId, int page, CancellationToken cancellationToken);

    /// <summary>One logged email of the student with its body (tokens hidden). 404 when it is not about this student.</summary>
    Task<ServiceResult<NotificationLogDetailDto>> GetNotificationLogEntryAsync(Guid studentId, Guid logId, CancellationToken cancellationToken);

    /// <summary>
    /// Program Administrators and Operations Analysts: replaces the contact fields with a reason, audits the changes and
    /// recalculates the profile completeness (03-business-rules.md section 2).
    /// </summary>
    Task<ServiceResult<StudentProfileTabDto>> UpdateContactAsync(Guid studentId, UpdateStudentContactRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Edit record: replaces the names, date of birth, high school, graduation year, middle school and home address (not the
    /// SASID). Staff who change records only (Read-only gets 403); audited with a reason. A different high school must be active.
    /// </summary>
    Task<ServiceResult<StudentProfileTabDto>> UpdateRecordAsync(Guid studentId, UpdateStudentRecordRequest request, CancellationToken cancellationToken);
}
