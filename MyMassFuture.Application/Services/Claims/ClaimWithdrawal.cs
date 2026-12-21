using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Claims;

/// <summary>
/// The withdraw rules shared by the student (portal) and DHE on the student's behalf (console), 03-business-rules.md section 4.4.
/// The caller adds the Activity line and the notice in its own words, queues the withdrawal record and saves.
/// </summary>
internal static class ClaimWithdrawal
{
    /// <summary>The longest withdraw reason code (<c>Claim.WithdrawReasonCode</c> column).</summary>
    public const int ReasonCodeMax = 40;

    /// <summary>The last moment a claim can be withdrawn: the change-selection deadline, or the claim deadline when the term has none.</summary>
    public static DateTime DeadlineOf(Term term) => term.ChangeSelectionDeadlineAt ?? term.ClaimDeadlineAt;

    /// <summary>Why <paramref name="claim"/> cannot be withdrawn now, or null when it can. Only a submitted claim (Submitted, Delivered or Acknowledged) qualifies.</summary>
    public static ServiceResult? Refusal(Claim claim, DateTime nowUtc)
    {
        if (!ClaimTracker.IsActive(claim)) return ServiceResult.Invalid(ErrorCodes.ClaimNotWithdrawable, "This claim cannot be withdrawn.");
        return nowUtc > DeadlineOf(claim.Term)
            ? ServiceResult.Invalid(ErrorCodes.ClaimChangeDeadlinePassed, "The deadline to change the selection has passed.")
            : null;
    }

    /// <summary>
    /// What the student can do with a submitted claim right now, so the portal shows only the actions that will work (the withdraw
    /// and change calls check the same rules again). Null for a draft or a withdrawn claim. Needs the claim's term loaded.
    /// </summary>
    public static ClaimChangeOptionsDto? Options(Claim claim, ProgramSetting settings, DateTime nowUtc)
    {
        if (!ClaimTracker.IsActive(claim)) return null;
        var deadline = DeadlineOf(claim.Term);
        var open = nowUtc <= deadline;
        var canWithdraw = open && settings.AllowWithdrawal;
        var canChange = open && settings.AllowChangeSelection;
        var reason = !open ? ErrorCodes.ClaimChangeDeadlinePassed : canWithdraw || canChange ? null : ErrorCodes.ClaimChangeNotAllowed;
        return new ClaimChangeOptionsDto(canWithdraw, canChange, settings.AllowClaimAfterWithdrawal, deadline, reason);
    }

    /// <summary>Withdraws the claim and frees its offer (Available while the window is open, otherwise Expired). Needs the claim's offer and term loaded.</summary>
    public static void Apply(Claim claim, string reasonCode, string withdrawnBy, DateTime nowUtc)
    {
        claim.Status = ClaimStatus.Withdrawn;
        claim.WithdrawnAt = nowUtc;
        claim.WithdrawReasonCode = reasonCode;
        claim.WithdrawnBy = withdrawnBy;
        claim.LastSavedAt = nowUtc;
        claim.Offer.Status = ClaimRules.WindowOpen(claim.Term, nowUtc) ? OfferStatus.Available : OfferStatus.Expired;
    }
}
