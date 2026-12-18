using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Core.Entities;

namespace MyMassFuture.Application.Services.Students;

/// <summary>
/// Keeps a linked student account (<see cref="AppUser"/>) named as the student record is: the legal first and last name, and a
/// display name that uses the preferred name when there is one ("Jo Pierre"), as the portal greets the student. Called by every
/// change to a student's names (an approved correction, a preferred name edit in the portal or the console, the student import)
/// before the caller saves, so the account changes in the same transaction and audit.
/// </summary>
public static class StudentAccountName
{
    /// <summary>Copies the names onto <paramref name="user"/>; nothing happens when the student has no account.</summary>
    public static void Apply(Student student, AppUser? user)
    {
        ArgumentNullException.ThrowIfNull(student);
        if (user is null) return;

        user.FirstName = student.FirstName;
        user.LastName = student.LastName;
        user.DisplayName = AccountRules.DisplayName(
            string.IsNullOrWhiteSpace(student.PreferredName) ? student.FirstName : student.PreferredName, student.LastName);
    }

    /// <summary>The same, finding the tracked account when <see cref="Student.User"/> is not loaded.</summary>
    public static async Task SyncAsync(Student student, IAccountRepository accounts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(student);
        ArgumentNullException.ThrowIfNull(accounts);
        if (student.UserId is not { } userId) return;
        Apply(student, student.User ?? await accounts.FindUserByIdAsync(userId, cancellationToken));
    }
}
