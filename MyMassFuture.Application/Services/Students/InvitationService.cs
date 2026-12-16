using System.Net.Mail;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Auth;
using MyMassFuture.Application.Services.Auth;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.DTOs.Auth;
using MyMassFuture.Shared.DTOs.Students;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Students;

/// <inheritdoc cref="IInvitationService"/>
public sealed class InvitationService : IInvitationService
{
    public const int MaxPerSend = 100;
    public const int MaxImportRows = 5000;
    public const long MaxImportBytes = 5 * 1024 * 1024;
    public const int MaxDateOfBirthAttempts = 5;

    public const string AuditInvited = "Staff.InviteStudent";
    public const string AuditImported = "Staff.ImportContacts";
    public const string AuditAccepted = "Student.LinkedByInvitation";

    private const int EmailMax = 150;
    private const int PhoneMax = 20;
    private const int UserNameBaseMax = 40;

    private readonly IInvitationRepository _invitations;
    private readonly IClaimRepository _settings;
    private readonly IAccountRepository _accounts;
    private readonly AccountSessionFactory _sessions;
    private readonly IPasswordHasher<AppUser> _passwordHasher;
    private readonly IEmailComposer _composer;
    private readonly INotificationSender _sender;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IClock _clock;
    private readonly AppLinkSettings _links;
    private readonly ILogger<InvitationService> _logger;

    public InvitationService(
        IInvitationRepository invitations, IClaimRepository settings, IAccountRepository accounts, AccountSessionFactory sessions,
        IPasswordHasher<AppUser> passwordHasher, IEmailComposer composer, INotificationSender sender, IUnitOfWork unitOfWork,
        ICurrentUser currentUser, IAuditContext auditContext, IClock clock, IOptions<AppLinkSettings> links, ILogger<InvitationService> logger)
    {
        _invitations = invitations;
        _settings = settings;
        _accounts = accounts;
        _sessions = sessions;
        _passwordHasher = passwordHasher;
        _composer = composer;
        _sender = sender;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _clock = clock;
        _links = links.Value;
        _logger = logger;
    }

    public async Task<ServiceResult<ImportContactsResultDto>> ImportContactsAsync(
        string fileName, long length, Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        if (!ConsoleCaller.IsStaffOperator(_currentUser)) return ServiceResult<ImportContactsResultDto>.Forbidden();
        if (!fileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) && !fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            return FileProblem("Choose an .xlsx or .csv file.");
        }

        if (length is <= 0 or > MaxImportBytes) return FileProblem("The file is empty or larger than 5 MB.");

        List<ContactRow> rows;
        try
        {
            rows = ContactSheet.Read(fileName, content);
        }
        catch (FormatException ex)
        {
            return FileProblem(ex.Message);
        }

        if (rows.Count == 0) return FileProblem("The file has no rows under the column headings.");
        if (rows.Count > MaxImportRows) return FileProblem($"Import at most {MaxImportRows} rows at a time.");

        var students = (await _invitations.FindStudentsBySasidAsync(rows.Select(r => r.Sasid).Distinct().ToList(), cancellationToken))
            .ToDictionary(s => s.Sasid);
        var emails = rows.Where(r => r.Email.Length > 0).Select(r => AccountRules.NormalizeEmail(r.Email)).Distinct().ToList();
        var owners = (await _invitations.FindStudentEmailsAsync(emails, cancellationToken)).ToLookup(o => o.Email, o => o.StudentId);

        var skipped = new List<SkippedItemDto>();
        var seenStudents = new HashSet<Guid>();
        var seenEmails = new HashSet<string>(StringComparer.Ordinal);
        var updated = 0;
        foreach (var row in rows)
        {
            void Skip(string reason) => skipped.Add(new SkippedItemDto($"Row {row.Number}", reason));

            var email = row.Email.Length > 0 ? AccountRules.NormalizeEmail(row.Email) : null;
            var phone = AccountRules.NormalizePhone(row.Phone);
            if (!students.TryGetValue(row.Sasid, out var student)) { Skip("No student has this SASID."); continue; }
            if (!seenStudents.Add(student.Id)) { Skip("This SASID is in the file more than once."); continue; }
            if (student.UserId is not null) { Skip("Already linked. The student keeps their own contact details."); continue; }
            if (email is null && phone is null) { Skip("No email or phone to import."); continue; }
            if (email is not null && !IsEmail(email)) { Skip("The email address is not valid."); continue; }
            if (phone is { Length: > PhoneMax }) { Skip($"The phone number is longer than {PhoneMax} characters."); continue; }
            if (email is not null && (owners[email].Any(id => id != student.Id) || !seenEmails.Add(email)))
            {
                Skip("Another student has this email address. Each student needs their own.");
                continue;
            }

            student.Email = email ?? student.Email;
            student.MobilePhone = phone ?? student.MobilePhone;
            _auditContext.AddAction(AuditImported, nameof(Student), student.Id);
            updated++;
        }

        if (updated > 0) await _unitOfWork.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Contacts imported: {Updated} students updated, {Skipped} rows skipped.", updated, skipped.Count);
        return ServiceResult<ImportContactsResultDto>.Ok(new ImportContactsResultDto(updated, skipped));
    }

    public async Task<ServiceResult<SendInvitationsResultDto>> SendAsync(SendInvitationsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!ConsoleCaller.IsStaffOperator(_currentUser)) return ServiceResult<SendInvitationsResultDto>.Forbidden();
        var ids = request.StudentIds?.Distinct().ToList() ?? [];
        if (ids.Count is 0 or > MaxPerSend)
        {
            return ServiceResult<SendInvitationsResultDto>.ValidationFailed(
                new Dictionary<string, string[]> { ["studentIds"] = [$"Choose between 1 and {MaxPerSend} students."] });
        }

        var students = await _invitations.FindStudentsAsync(ids, cancellationToken);
        if (students.Count == 0) return ServiceResult<SendInvitationsResultDto>.NotFound();

        var emails = students.Where(s => !string.IsNullOrWhiteSpace(s.Email)).Select(s => AccountRules.NormalizeEmail(s.Email!)).Distinct().ToList();
        var accounts = (await _invitations.FindAccountEmailsAsync(emails, cancellationToken)).ToHashSet(StringComparer.Ordinal);
        var owners = (await _invitations.FindStudentEmailsAsync(emails, cancellationToken)).ToLookup(o => o.Email, o => o.StudentId);
        var open = (await _invitations.FindOpenAsync(ids, cancellationToken)).ToLookup(i => i.StudentId);
        var settings = await _settings.GetSettingsAsync(cancellationToken);
        var now = _clock.UtcNow;

        var skipped = new List<SkippedItemDto>();
        var queued = new List<(string Name, EmailMessage Message)>();
        foreach (var student in students)
        {
            var name = $"{student.FirstName} {student.LastName}";
            var email = string.IsNullOrWhiteSpace(student.Email) ? null : AccountRules.NormalizeEmail(student.Email);
            var reason =
                student.UserId is not null ? "Already linked."
                : student.LinkStatus == LinkStatus.Locked ? "The record is locked. Unlock it first."
                : !student.IsActive ? "The record is not active."
                : email is null ? "No email address. Import or add one first."
                : accounts.Contains(email) ? "An account already uses this email. Ask them to sign in and find their record."
                : owners[email].Any(id => id != student.Id) ? "Another student has the same email address."
                : null;
            if (reason is not null)
            {
                skipped.Add(new SkippedItemDto(name, reason));
                continue;
            }

            foreach (var earlier in open[student.Id]) earlier.RevokedAt = now;
            var token = SecureToken.Create();
            _invitations.Add(new StudentInvitation
            {
                StudentId = student.Id, Email = email!, TokenHash = SecureToken.Hash(token), ExpiresAt = now.AddDays(settings.InviteExpiryDays),
            });

            // Composed before saving, so a missing template fails without leaving links nobody was sent.
            var fields = new Dictionary<string, string>
            {
                [EmailMergeFields.PreferredName] = student.PreferredName ?? student.FirstName,
                [EmailMergeFields.PortalLink] = $"{_links.PortalUrl.TrimEnd('/')}/invite?token={Uri.EscapeDataString(token)}",
            };
            var message = await _composer.ComposeAsync(EmailTemplateCodes.LinkInvitation, student.PreferredLanguage, email!, fields, cancellationToken);
            queued.Add((name, message with { StudentId = student.Id }));
            _auditContext.AddAction(AuditInvited, nameof(Student), student.Id);
        }

        if (queued.Count > 0) await _unitOfWork.SaveChangesAsync(cancellationToken);

        var sent = 0;
        foreach (var (name, message) in queued)
        {
            var result = await _sender.SendEmailAsync(message, cancellationToken);
            if (result.Sent) sent++;
            else skipped.Add(new SkippedItemDto(name, "The email could not be sent. Try again."));
        }

        return ServiceResult<SendInvitationsResultDto>.Ok(new SendInvitationsResultDto(sent, skipped));
    }

    public async Task<ServiceResult<InvitationPreviewDto>> PreviewAsync(InvitationTokenRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var invitation = await FindUsableAsync(request.Token, cancellationToken);
        if (invitation is null) return Expired<InvitationPreviewDto>();
        var student = invitation.Student;
        return ServiceResult<InvitationPreviewDto>.Ok(
            new InvitationPreviewDto(student.PreferredName ?? student.FirstName, Mask(invitation.Email), invitation.ExpiresAt));
    }

    public async Task<ServiceResult<AuthSession<MeDto>>> AcceptAsync(AcceptInvitationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var invitation = await FindUsableAsync(request.Token, cancellationToken);
        if (invitation is null) return Expired<AuthSession<MeDto>>();

        var student = invitation.Student;
        if (student.UserId is not null || student.LinkStatus != LinkStatus.NotLinked || !student.IsActive)
        {
            return ServiceResult<AuthSession<MeDto>>.Conflict(LinkErrorCodes.NoCandidate, "This record cannot be linked online. Contact DHE for help.");
        }

        if (request.DateOfBirth != student.DateOfBirth)
        {
            invitation.FailedAttempts++;
            if (invitation.FailedAttempts >= MaxDateOfBirthAttempts) invitation.RevokedAt = _clock.UtcNow;
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return ServiceResult<AuthSession<MeDto>>.Invalid(LinkErrorCodes.DateOfBirthMismatch, "That date of birth does not match our record.");
        }

        var email = AccountRules.NormalizeEmail(invitation.Email);
        if (await _accounts.EmailExistsAsync(email, cancellationToken))
        {
            return ServiceResult<AuthSession<MeDto>>.Conflict(AuthErrorCodes.EmailTaken, "An account already uses this email. Sign in instead.");
        }

        var userName = await NewUserNameAsync(email, cancellationToken);
        if (!AccountRules.IsStrongPassword(request.Password, email, userName))
        {
            return ServiceResult<AuthSession<MeDto>>.Invalid(AuthErrorCodes.WeakPassword, AuthMessages.WeakPassword);
        }

        var role = await _accounts.FindRoleAsync(RoleConstants.Student, cancellationToken)
            ?? throw new InvalidOperationException($"Role '{RoleConstants.Student}' is not seeded.");
        var now = _clock.UtcNow;

        // The link reached this address, so the email counts as verified.
        var profile = AccountProfile.From(email, userName, student.FirstName, student.LastName, student.MobilePhone);
        var user = AppUserFactory.Create(profile, request.Password, [role], _passwordHasher, now);
        user.LastLoginAt = now;
        _accounts.AddUser(user);

        student.UserId = user.Id;
        student.LinkStatus = LinkStatus.LinkedByVerification;
        student.LinkedAt = now;
        invitation.AcceptedAt = now;

        var scope = new AccountScope(student.Id, null);
        _sessions.ActAs(user, [RoleConstants.Student], scope);
        var tokens = await _sessions.IssueAsync(user, AppNames.Portal, Guid.NewGuid(), scope, cancellationToken);
        _auditContext.AddAction(AuditAccepted, nameof(Student), student.Id);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var session = await _sessions.CompleteAsync<MeDto>(user, AppNames.Portal, tokens, cancellationToken)
            ?? throw new InvalidOperationException($"Account {user.Id} could not be read back after linking.");
        return ServiceResult<AuthSession<MeDto>>.Ok(session, "Your record is linked.");
    }

    private async Task<StudentInvitation?> FindUsableAsync(string token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var invitation = await _invitations.FindByTokenHashAsync(SecureToken.Hash(token), cancellationToken);
        return invitation is { AcceptedAt: null, RevokedAt: null } && invitation.ExpiresAt > _clock.UtcNow ? invitation : null;
    }

    /// <summary>Students sign in with their email; the username only has to be valid and free.</summary>
    private async Task<string> NewUserNameAsync(string email, CancellationToken cancellationToken)
    {
        var local = new string(email.Split('@')[0].Where(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_').ToArray())
            .TrimStart('.', '-', '_');
        if (local.Length == 0) local = "student";
        if (local.Length > UserNameBaseMax) local = local[..UserNameBaseMax];

        string candidate;
        do
        {
            candidate = $"{local}.{RandomNumberGenerator.GetInt32(1000, 10000)}";
        }
        while (await _accounts.UserNameExistsAsync(candidate, cancellationToken));
        return candidate;
    }

    private static ServiceResult<T> Expired<T>() =>
        ServiceResult<T>.Invalid(AuthErrorCodes.TokenInvalid, "This link has expired or was already used. Ask DHE to send a new one.");

    private static ServiceResult<ImportContactsResultDto> FileProblem(string message) =>
        ServiceResult<ImportContactsResultDto>.ValidationFailed(new Dictionary<string, string[]> { ["file"] = [message] }, message);

    private static bool IsEmail(string value) =>
        value.Length <= EmailMax && MailAddress.TryCreate(value, out var address) && address.Address == value
        && address.Host.Contains('.', StringComparison.Ordinal);

    private static string Mask(string email)
    {
        var at = email.IndexOf('@', StringComparison.Ordinal);
        return at <= 0 ? "***" : $"{email[0]}***{email[at..]}";
    }
}
