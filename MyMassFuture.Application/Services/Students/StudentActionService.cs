using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Claims;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Application.Services.Students;

/// <inheritdoc cref="IStudentActionService"/>
public sealed class StudentActionService : IStudentActionService
{
    public const string AuditResendConfirmation = "Staff.ResendConfirmation";
    public const string AuditViewAsStudent = "Staff.ViewAsStudent";

    private const string ReasonMessage = "Enter a reason of at least 10 characters.";

    private readonly IStudentRepository _students;
    private readonly IClaimRepository _claims;
    private readonly IEmailComposer _composer;
    private readonly INotificationSender _sender;
    private readonly ITokenService _tokens;
    private readonly AppLinkSettings _links;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IClock _clock;
    private readonly ILogger<StudentActionService> _logger;

    public StudentActionService(
        IStudentRepository students,
        IClaimRepository claims,
        IEmailComposer composer,
        INotificationSender sender,
        ITokenService tokens,
        IOptions<AppLinkSettings> links,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IAuditContext auditContext,
        IClock clock,
        ILogger<StudentActionService> logger)
    {
        _students = students;
        _claims = claims;
        _composer = composer;
        _sender = sender;
        _tokens = tokens;
        _links = links.Value;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _clock = clock;
        _logger = logger;
    }

    public async Task<ServiceResult<ConfirmationSentDto>> ResendConfirmationAsync(Guid studentId, ReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!ConsoleCaller.IsStaff(_currentUser) || await _students.Get360Async(studentId, cancellationToken) is null)
        {
            return ServiceResult<ConfirmationSentDto>.NotFound();
        }

        if (!ConsoleCaller.IsStaffOperator(_currentUser)) return ServiceResult<ConfirmationSentDto>.Forbidden();
        if (!ReasonRules.IsValid(request.Reason)) return ServiceResult<ConfirmationSentDto>.Invalid(ErrorCodes.ReasonRequired, ReasonMessage);

        var claim = await _claims.FindSubmittedAsync(studentId, cancellationToken);
        if (claim is null)
        {
            return ServiceResult<ConfirmationSentDto>.Invalid(ErrorCodes.NoSubmittedClaim, "This student has no submitted claim to confirm.");
        }

        var student = await _claims.FindStudentAsync(studentId, cancellationToken) ?? throw new InvalidOperationException("The student of a claim must exist.");
        if (string.IsNullOrWhiteSpace(ClaimConfirmationEmail.To(claim, student)))
        {
            return ServiceResult<ConfirmationSentDto>.Invalid(ErrorCodes.NoContactEmail, "The claim and the record have no email address to send to.");
        }

        var message = await ClaimConfirmationEmail.ComposeAsync(_composer, claim, student, _links.PortalUrl, cancellationToken);
        var sent = await _sender.SendEmailAsync(message, cancellationToken);
        if (!sent.Sent)
        {
            return ServiceResult<ConfirmationSentDto>.Conflict(ErrorCodes.EmailNotSent, "The email could not be sent. Try again later.");
        }

        // Audited once the email has gone: a send that fails leaves no "resent" row.
        var sentAt = _clock.UtcNow;
        _auditContext.Reason = request.Reason.Trim();
        _auditContext.AddAction(AuditResendConfirmation, nameof(Claim), claim.Id);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("The confirmation email for claim {ClaimNumber} was sent again by {Actor}.", claim.ClaimNumber, _currentUser.ActorId);
        return ServiceResult<ConfirmationSentDto>.Ok(new ConfirmationSentDto(sentAt));
    }

    public async Task<ServiceResult<PreviewTokenDto>> CreatePreviewTokenAsync(Guid studentId, CancellationToken cancellationToken)
    {
        if (!ConsoleCaller.IsStaff(_currentUser) || _currentUser.UserId is not { } staffUserId || _currentUser.UserName is not { Length: > 0 } staffUserName)
        {
            return ServiceResult<PreviewTokenDto>.NotFound();
        }

        var view = await _students.Get360Async(studentId, cancellationToken);
        if (view is null) return ServiceResult<PreviewTokenDto>.NotFound();
        if (view.UserId is null)
        {
            return ServiceResult<PreviewTokenDto>.Conflict(LinkErrorCodes.StudentNotLinked, "This record is not linked to an account.");
        }

        var issued = _tokens.CreatePreviewToken(staffUserId, staffUserName, _currentUser.Email, studentId);
        _auditContext.AddAction(AuditViewAsStudent, nameof(Student), studentId);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("{Actor} opened a read-only view of student {StudentId}.", _currentUser.ActorId, studentId);
        return ServiceResult<PreviewTokenDto>.Ok(new PreviewTokenDto(issued.Token, issued.ExpiresAt));
    }
}
