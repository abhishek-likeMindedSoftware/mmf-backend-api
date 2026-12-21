using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.RegularExpressions;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Reference;

namespace MyMassFuture.Application.Services.Reference;

/// <inheritdoc cref="IProgramSettingsService"/>
/// <remarks>
/// The settings row is read and written through <see cref="IReferenceDataRepository"/>, as the Reference Data sets are.
/// Every change is one save: the DbContext writes an audit row per changed setting, each with the staff reason.
/// </remarks>
public sealed partial class ProgramSettingsService : IProgramSettingsService
{
    private const string ReasonMessage = "Enter a reason of at least 10 characters.";
    private const string SystemActor = "System";
    private const char ListSeparator = ',';

    /// <summary>Matches <c>ProgramSetting.ReminderDaysBeforeDeadline</c> string(30).</summary>
    private const int ReminderDaysColumnLength = 30;

    /// <summary>Matches <c>ProgramSetting.AllowedUploadTypes</c> string(100).</summary>
    private const int UploadTypesColumnLength = 100;

    /// <summary>
    /// Every setting that can be marked as a working assumption: the entity property names (stored in
    /// <c>AssumptionFields</c>), in the order the console shows them.
    /// </summary>
    private static readonly string[] SettingNames =
    [
        nameof(ProgramSetting.MaxActiveClaims), nameof(ProgramSetting.AllowChangeSelection), nameof(ProgramSetting.AllowWithdrawal),
        nameof(ProgramSetting.AllowClaimAfterWithdrawal), nameof(ProgramSetting.RemindersEnabled), nameof(ProgramSetting.ReminderDaysBeforeDeadline),
        nameof(ProgramSetting.FindRecordMaxAttempts), nameof(ProgramSetting.IdentityQuestionsPerSet), nameof(ProgramSetting.IdentityMaxFailedSets),
        nameof(ProgramSetting.GuardianConsentRequiredUnder18), nameof(ProgramSetting.InviteExpiryDays), nameof(ProgramSetting.DeliveryMaxAttempts),
        nameof(ProgramSetting.UploadMaxMegabytes), nameof(ProgramSetting.AllowedUploadTypes), nameof(ProgramSetting.SupportPhone),
        nameof(ProgramSetting.SupportEmail),
    ];

    private static readonly EmailAddressAttribute EmailCheck = new();

    private readonly IReferenceDataRepository _data;
    private readonly IGridQueryExecutor _query;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;

    public ProgramSettingsService(
        IReferenceDataRepository data,
        IGridQueryExecutor query,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IAuditContext auditContext)
    {
        _data = data;
        _query = query;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _auditContext = auditContext;
    }

    public async Task<ServiceResult<ProgramSettingsDto>> GetAsync(CancellationToken cancellationToken)
    {
        if (!ConsoleCaller.IsAdministrator(_currentUser))
        {
            return ServiceResult<ProgramSettingsDto>.Forbidden();
        }

        return ServiceResult<ProgramSettingsDto>.Ok(await ReadAsync(cancellationToken));
    }

    public async Task<ServiceResult<ProgramSettingsDto>> UpdateAsync(UpdateSettingsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!ConsoleCaller.IsAdministrator(_currentUser))
        {
            return ServiceResult<ProgramSettingsDto>.Forbidden();
        }

        if (!ReasonRules.IsValid(request.Reason))
        {
            return ServiceResult<ProgramSettingsDto>.Invalid(ErrorCodes.ReasonRequired, ReasonMessage);
        }

        var values = request.Settings;
        if (values is null)
        {
            return ServiceResult<ProgramSettingsDto>.ValidationFailed(new Dictionary<string, string[]> { ["settings"] = ["Send the settings to save."] });
        }

        var current = await CurrentRowAsync(cancellationToken);
        var errors = Check(values, out var clean);
        if (!errors.ContainsKey(Key(nameof(ProgramSetting.IdentityQuestionsPerSet)))
            && clean.IdentityQuestionsPerSet > (current?.IdentityQuestionsPerSet ?? new ProgramSetting().IdentityQuestionsPerSet))
        {
            // 03-business-rules.md section 1.3: a set draws its questions from the active pool, so the pool must hold enough.
            var active = await _query.CountAsync(_data.Query<IdentityQuestion>().Where(q => q.IsActive), cancellationToken);
            if (clean.IdentityQuestionsPerSet > active)
            {
                errors[Key(nameof(ProgramSetting.IdentityQuestionsPerSet))] =
                    [$"Only {active} identity questions are active. Turn on more questions in Identity Questions first."];
            }
        }

        if (errors.Count > 0)
        {
            return ServiceResult<ProgramSettingsDto>.ValidationFailed(errors);
        }

        var entity = current is null ? null : await _data.FindAsync<ProgramSetting>(current.Id, cancellationToken);
        if (entity is null)
        {
            entity = new ProgramSetting();
            _data.Add(entity);
        }

        Apply(entity, clean);
        _auditContext.Reason = request.Reason.Trim();
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ServiceResult<ProgramSettingsDto>.Ok(await ReadAsync(cancellationToken), "Program settings saved.");
    }

    /// <summary>The settings row (the first, should a second ever exist), untracked; null before the first save.</summary>
    private async Task<ProgramSetting?> CurrentRowAsync(CancellationToken cancellationToken)
    {
        var rows = await _query.ToListAsync(_data.Query<ProgramSetting>().OrderBy(s => s.CreatedAt).Take(1), cancellationToken);
        return rows.Count > 0 ? rows[0] : null;
    }

    private async Task<ProgramSettingsDto> ReadAsync(CancellationToken cancellationToken)
    {
        var row = await CurrentRowAsync(cancellationToken);
        var dto = ToDto(row ?? new ProgramSetting());
        if (row is null)
        {
            return dto;
        }

        dto.UpdatedAt = row.UpdatedAt ?? row.CreatedAt;
        var userId = row.UpdatedAt is null ? row.CreatedById : row.UpdatedById;
        dto.UpdatedBy = SystemActor;
        if (userId is { } id)
        {
            var names = await _query.ToListAsync(_data.Query<AppUser>().Where(u => u.Id == id).Select(u => u.DisplayName).Take(1), cancellationToken);
            if (names.Count > 0 && !string.IsNullOrWhiteSpace(names[0]))
            {
                dto.UpdatedBy = names[0];
            }
        }

        return dto;
    }

    private static ProgramSettingsDto ToDto(ProgramSetting s) => new()
    {
        MaxActiveClaims = s.MaxActiveClaims,
        AllowChangeSelection = s.AllowChangeSelection,
        AllowWithdrawal = s.AllowWithdrawal,
        AllowClaimAfterWithdrawal = s.AllowClaimAfterWithdrawal,
        RemindersEnabled = s.RemindersEnabled,
        GuardianConsentRequiredUnder18 = s.GuardianConsentRequiredUnder18,
        ReminderDaysBeforeDeadline = Split(s.ReminderDaysBeforeDeadline)
            .Select(d => int.TryParse(d, NumberStyles.None, CultureInfo.InvariantCulture, out var day) ? day : -1)
            .Where(d => d >= 0)
            .ToArray(),
        FindRecordMaxAttempts = s.FindRecordMaxAttempts,
        IdentityQuestionsPerSet = s.IdentityQuestionsPerSet,
        IdentityMaxFailedSets = s.IdentityMaxFailedSets,
        InviteExpiryDays = s.InviteExpiryDays,
        DeliveryMaxAttempts = s.DeliveryMaxAttempts,
        UploadMaxMegabytes = s.UploadMaxMegabytes,
        AllowedUploadTypes = Split(s.AllowedUploadTypes).Select(t => t.ToLowerInvariant()).ToArray(),
        SupportPhone = s.SupportPhone,
        SupportEmail = s.SupportEmail,
        AssumptionFields = Split(s.AssumptionFields)
            .Where(name => SettingNames.Contains(name, StringComparer.Ordinal))
            .Select(Key)
            .ToArray(),
    };

    private static void Apply(ProgramSetting entity, ProgramSettingsValues clean)
    {
        entity.MaxActiveClaims = clean.MaxActiveClaims;
        entity.AllowChangeSelection = clean.AllowChangeSelection;
        entity.AllowWithdrawal = clean.AllowWithdrawal;
        entity.AllowClaimAfterWithdrawal = clean.AllowClaimAfterWithdrawal;
        entity.RemindersEnabled = clean.RemindersEnabled;
        entity.GuardianConsentRequiredUnder18 = clean.GuardianConsentRequiredUnder18;
        entity.ReminderDaysBeforeDeadline = string.Join(ListSeparator, clean.ReminderDaysBeforeDeadline);
        entity.FindRecordMaxAttempts = clean.FindRecordMaxAttempts;
        entity.IdentityQuestionsPerSet = clean.IdentityQuestionsPerSet;
        entity.IdentityMaxFailedSets = clean.IdentityMaxFailedSets;
        entity.InviteExpiryDays = clean.InviteExpiryDays;
        entity.DeliveryMaxAttempts = clean.DeliveryMaxAttempts;
        entity.UploadMaxMegabytes = clean.UploadMaxMegabytes;
        entity.AllowedUploadTypes = string.Join(ListSeparator, clean.AllowedUploadTypes);
        entity.SupportPhone = clean.SupportPhone;
        entity.SupportEmail = clean.SupportEmail;
        entity.AssumptionFields = string.Join(ListSeparator, clean.AssumptionFields);
    }

    /// <summary>
    /// Checks every value by type and range and returns the errors keyed by the camelCase setting name. <paramref name="clean"/>
    /// holds the values as they are saved: lists without repeats and in their saved order, text trimmed, and the assumption
    /// list as entity property names.
    /// </summary>
    private static Dictionary<string, string[]> Check(ProgramSettingsValues values, out ProgramSettingsValues clean)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);

        void CheckRange(string name, int value, int min, int max, string unit)
        {
            if (value < min || value > max)
            {
                errors[Key(name)] = [min == max ? $"This must be {min} {unit}." : $"Enter {min} to {max} {unit}."];
            }
        }

        // Null is "Many" (no limit); a number is "Only one" (1) or a custom limit.
        if (values.MaxActiveClaims is { } maxActiveClaims)
        {
            CheckRange(nameof(ProgramSetting.MaxActiveClaims), maxActiveClaims, ProgramSettingLimits.MaxActiveClaimsMin, ProgramSettingLimits.MaxActiveClaimsMax, "claims");
        }

        CheckRange(nameof(ProgramSetting.FindRecordMaxAttempts), values.FindRecordMaxAttempts, ProgramSettingLimits.FindRecordMaxAttemptsMin, ProgramSettingLimits.FindRecordMaxAttemptsMax, "searches");
        CheckRange(nameof(ProgramSetting.IdentityQuestionsPerSet), values.IdentityQuestionsPerSet, ProgramSettingLimits.IdentityQuestionsPerSetMin, ProgramSettingLimits.IdentityQuestionsPerSetMax, "questions");
        CheckRange(nameof(ProgramSetting.IdentityMaxFailedSets), values.IdentityMaxFailedSets, ProgramSettingLimits.IdentityMaxFailedSetsMin, ProgramSettingLimits.IdentityMaxFailedSetsMax, "sets");
        CheckRange(nameof(ProgramSetting.InviteExpiryDays), values.InviteExpiryDays, ProgramSettingLimits.InviteExpiryDaysMin, ProgramSettingLimits.InviteExpiryDaysMax, "days");
        CheckRange(nameof(ProgramSetting.DeliveryMaxAttempts), values.DeliveryMaxAttempts, ProgramSettingLimits.DeliveryMaxAttemptsMin, ProgramSettingLimits.DeliveryMaxAttemptsMax, "attempts");
        CheckRange(nameof(ProgramSetting.UploadMaxMegabytes), values.UploadMaxMegabytes, ProgramSettingLimits.UploadMaxMegabytesMin, ProgramSettingLimits.UploadMaxMegabytesMax, "MB");

        // Reminder days: whole days from 0 (the deadline day) to a year before, no repeats, saved largest first.
        var days = (values.ReminderDaysBeforeDeadline ?? []).Distinct().OrderByDescending(d => d).ToArray();
        var reminderKey = Key(nameof(ProgramSetting.ReminderDaysBeforeDeadline));
        if (days.Length == 0)
        {
            errors[reminderKey] = ["Enter at least one day, such as 0 for the deadline day."];
        }
        else if (days.Any(d => d < 0 || d > ProgramSettingLimits.ReminderDayMax))
        {
            errors[reminderKey] = [$"Each day must be 0 to {ProgramSettingLimits.ReminderDayMax}."];
        }
        else if (days.Length > ProgramSettingLimits.ReminderDaysMaxCount || string.Join(ListSeparator, days).Length > ReminderDaysColumnLength)
        {
            errors[reminderKey] = [$"Enter at most {ProgramSettingLimits.ReminderDaysMaxCount} days."];
        }

        // Upload types: from the supported list only (the upload check knows their file signatures), saved in its order.
        var typesKey = Key(nameof(ProgramSetting.AllowedUploadTypes));
        var requested = (values.AllowedUploadTypes ?? [])
            .Select(t => (t ?? string.Empty).Trim().TrimStart('.').ToLowerInvariant())
            .Where(t => t.Length > 0)
            .ToHashSet(StringComparer.Ordinal);
        var types = ProgramSettingLimits.SupportedUploadTypes.Where(requested.Contains).ToArray();
        if (requested.Count == 0)
        {
            errors[typesKey] = ["Choose at least one file type."];
        }
        else if (types.Length != requested.Count)
        {
            errors[typesKey] = [$"Choose file types from the list: {string.Join(", ", ProgramSettingLimits.SupportedUploadTypes)}."];
        }
        else if (string.Join(ListSeparator, types).Length > UploadTypesColumnLength)
        {
            errors[typesKey] = ["Choose fewer file types."];
        }

        var phone = (values.SupportPhone ?? string.Empty).Trim();
        var phoneKey = Key(nameof(ProgramSetting.SupportPhone));
        if (phone.Length == 0)
        {
            errors[phoneKey] = ["Enter the support phone number."];
        }
        else if (phone.Length > ProgramSettingLimits.SupportPhoneMax || !SupportPhoneRegex().IsMatch(phone))
        {
            errors[phoneKey] = ["Enter a phone number like (617) 555-0100."];
        }

        var email = (values.SupportEmail ?? string.Empty).Trim();
        var emailKey = Key(nameof(ProgramSetting.SupportEmail));
        if (email.Length == 0)
        {
            errors[emailKey] = ["Enter the support email address."];
        }
        else if (email.Length > ProgramSettingLimits.SupportEmailMax || !EmailCheck.IsValid(email))
        {
            errors[emailKey] = ["Enter an email like name@example.org."];
        }

        // Assumptions: camelCase setting names here, entity property names in the row.
        var marked = (values.AssumptionFields ?? []).Select(f => (f ?? string.Empty).Trim()).ToHashSet(StringComparer.Ordinal);
        var assumptions = SettingNames.Where(name => marked.Contains(Key(name))).ToArray();
        if (assumptions.Length != marked.Count)
        {
            errors[Key(nameof(ProgramSetting.AssumptionFields))] = ["Mark only settings on this page as assumptions."];
        }

        clean = new ProgramSettingsValues
        {
            MaxActiveClaims = values.MaxActiveClaims,
            AllowChangeSelection = values.AllowChangeSelection,
            AllowWithdrawal = values.AllowWithdrawal,
            AllowClaimAfterWithdrawal = values.AllowClaimAfterWithdrawal,
            RemindersEnabled = values.RemindersEnabled,
            GuardianConsentRequiredUnder18 = values.GuardianConsentRequiredUnder18,
            ReminderDaysBeforeDeadline = days,
            FindRecordMaxAttempts = values.FindRecordMaxAttempts,
            IdentityQuestionsPerSet = values.IdentityQuestionsPerSet,
            IdentityMaxFailedSets = values.IdentityMaxFailedSets,
            InviteExpiryDays = values.InviteExpiryDays,
            DeliveryMaxAttempts = values.DeliveryMaxAttempts,
            UploadMaxMegabytes = values.UploadMaxMegabytes,
            AllowedUploadTypes = types,
            SupportPhone = phone,
            SupportEmail = email,
            AssumptionFields = assumptions,
        };
        return errors;
    }

    /// <summary>The camelCase name the API uses for an entity property (<c>MaxActiveClaims</c> is <c>maxActiveClaims</c>).</summary>
    private static string Key(string propertyName) => char.ToLowerInvariant(propertyName[0]) + propertyName[1..];

    private static IEnumerable<string> Split(string list) =>
        list.Split(ListSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    [GeneratedRegex(ProgramSettingLimits.SupportPhonePattern, RegexOptions.CultureInvariant)]
    private static partial Regex SupportPhoneRegex();
}
