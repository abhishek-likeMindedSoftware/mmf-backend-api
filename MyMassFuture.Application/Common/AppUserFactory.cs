using Microsoft.AspNetCore.Identity;
using MyMassFuture.Core.Entities;

namespace MyMassFuture.Application.Common;

/// <summary>The account's name, username, email and phone, already normalized (<see cref="AccountRules"/>).</summary>
public sealed record AccountProfile(string Email, string UserName, string FirstName, string LastName, string? PhoneNumber)
{
    /// <summary>Trims and lower-cases what the user typed.</summary>
    public static AccountProfile From(string email, string userName, string firstName, string lastName, string? phoneNumber) => new(
        AccountRules.NormalizeEmail(email),
        AccountRules.NormalizeUserName(userName),
        firstName.Trim(),
        lastName.Trim(),
        AccountRules.NormalizePhone(phoneNumber));
}

/// <summary>New <see cref="AppUser"/> rows, the same for self-registration and console user management.</summary>
public static class AppUserFactory
{
    /// <summary>An active account with the hashed password and the roles; the caller adds it to the repository.</summary>
    public static AppUser Create(
        AccountProfile profile,
        string password,
        IEnumerable<AppRole> roles,
        IPasswordHasher<AppUser> passwordHasher,
        DateTime? emailVerifiedAt)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(passwordHasher);

        var user = new AppUser
        {
            Id = Guid.NewGuid(),
            UserName = profile.UserName,
            Email = profile.Email,
            FirstName = profile.FirstName,
            LastName = profile.LastName,
            DisplayName = AccountRules.DisplayName(profile.FirstName, profile.LastName),
            PhoneNumber = profile.PhoneNumber,
            EmailVerifiedAt = emailVerifiedAt,
            IsActive = true,
        };
        user.PasswordHash = passwordHasher.HashPassword(user, password);
        foreach (var role in roles)
        {
            user.UserRoles.Add(new AppUserRole { User = user, Role = role, RoleId = role.Id });
        }

        return user;
    }
}
